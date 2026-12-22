// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using Content.Goobstation.Shared._GraveShift.StationGoals;
using Content.Server.Administration.Logs;
using Content.Server.Cargo.Systems;
using Content.Server.Chat.Systems;
using Content.Server.Fax;
using Content.Server.GameTicking;
using Content.Server.StationEvents;
using Content.Shared._Lavaland.Procedural.Components;
using Content.Shared.Cargo.Components;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Station.Components;
using Content.Shared.Station.Systems;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server._GraveShift.StationGoals;

/// <summary>
/// Picks, assigns, evaluates and rewards the round's station goal.
/// The goal is issued by the <see cref="StationGoalRuleComponent"/> game rule (a station event that can run
/// at most once per round) or by an admin through <see cref="SendGoal"/>.
/// </summary>
public sealed partial class StationGoalSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private EventManagerSystem _events = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private CargoSystem _cargo = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private FaxSystem _fax = default!;

    /// <summary>
    /// The game rule (station event) that issues the goal.
    /// </summary>
    private static readonly EntProtoId Rule = "StationGoalDirective";

    private bool _enabled;
    private bool _guarantee;
    private float _guaranteeMin;
    private float _guaranteeMax;
    private float _difficulty = 1f;
    private int _rewardCredits;

    /// <summary>
    /// Non-abstract entity prototypes with a <see cref="StationGoalComponent"/>, sorted by id.
    /// Null until first asked for and after a prototype reload.
    /// </summary>
    private List<EntityPrototype>? _goalPrototypes;

    /// <summary>
    /// The goal issued most recently (this round or an earlier one). A random pick skips it when it can.
    /// </summary>
    private string? _lastGoal;

    /// <summary>
    /// How many fax machines the last <see cref="Deliver"/> call queued the directive at.
    /// </summary>
    public int LastDeliveryCount { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);

        InitializeDelivery();

        Subs.CVar(_cfg, StationGoalCVars.Enabled, value => _enabled = value, true);
        Subs.CVar(_cfg, StationGoalCVars.Guarantee, value => _guarantee = value, true);
        Subs.CVar(_cfg, StationGoalCVars.GuaranteeMinMinutes, value => _guaranteeMin = value, true);
        Subs.CVar(_cfg, StationGoalCVars.GuaranteeMaxMinutes, value => _guaranteeMax = value, true);
        Subs.CVar(_cfg, StationGoalCVars.Difficulty, value => _difficulty = value, true);
        Subs.CVar(_cfg, StationGoalCVars.RewardCredits, value => _rewardCredits = value, true);
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent args)
    {
        ResetGuarantee();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<EntityPrototype>())
            _goalPrototypes = null;
    }

    #region Prototypes and crew

    /// <summary>
    /// Every non-abstract entity prototype that is a station goal.
    /// </summary>
    public IEnumerable<EntityPrototype> EnumerateGoalPrototypes()
    {
        if (_goalPrototypes != null)
            return _goalPrototypes;

        _goalPrototypes = new List<EntityPrototype>();
        foreach (var proto in ProtoMan.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.Abstract || !proto.TryComp<StationGoalComponent>(out _, EntityManager.ComponentFactory))
                continue;

            _goalPrototypes.Add(proto);
        }

        _goalPrototypes.Sort((a, b) => string.CompareOrdinal(a.ID, b.ID));
        return _goalPrototypes;
    }

    /// <summary>
    /// Whether the id names a station goal prototype.
    /// </summary>
    public bool IsGoalPrototype(string id)
    {
        foreach (var proto in EnumerateGoalPrototypes())
        {
            if (proto.ID == id)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether there is a station a goal could be given to.
    /// </summary>
    public bool HasEligibleStation()
    {
        return _station.TryGetRandomStation<StationEventEligibleComponent>(out _);
    }

    /// <summary>
    /// Counts the living crew: connected players with a body that is neither a ghost nor dead,
    /// and the departments and jobs they hold.
    /// </summary>
    public StationGoalCrew CountCrew()
    {
        var crew = new StationGoalCrew();
        foreach (var session in _player.Sessions)
        {
            if (session.AttachedEntity is not { } entity)
                continue;

            if (HasComp<GhostComponent>(entity) || _mobState.IsDead(entity))
                continue;

            crew.Players++;

            if (!_mind.TryGetMind(entity, out var mindId, out _)
                || !_jobs.MindTryGetJobId(mindId, out var jobId)
                || jobId is not { } job)
                continue;

            crew.Jobs[job] = crew.Jobs.GetValueOrDefault(job) + 1;

            if (!_jobs.TryGetAllDepartments(job.Id, out var departments))
                continue;

            foreach (var department in departments)
            {
                ProtoId<DepartmentPrototype> departmentId = department.ID;
                crew.Departments[departmentId] = crew.Departments.GetValueOrDefault(departmentId) + 1;
            }
        }

        crew.Players += _events.PlayerCountBias;
        return crew;
    }

    /// <summary>
    /// Resolves a target for the given number of living crew with the difficulty CVar applied.
    /// </summary>
    public double ResolveTarget(StationGoalTarget target, int crew)
    {
        return ResolveTarget(target, crew, _difficulty);
    }

    /// <summary>
    /// Resolves a target: <c>(Base + PerPlayer * crew) * difficulty</c>, capped at <c>Max * difficulty</c>,
    /// rounded to a multiple of <c>Step</c> and never below one step.
    /// </summary>
    public static double ResolveTarget(StationGoalTarget target, int crew, double difficulty)
    {
        difficulty = Math.Max(difficulty, 0);
        var value = (target.Base + target.PerPlayer * Math.Max(crew, 0)) * difficulty;

        if (target.Max is { } max)
            value = Math.Min(value, max * difficulty);

        var step = target.Step > 0 ? target.Step : 1;
        value = Math.Round(value / step, MidpointRounding.AwayFromZero) * step;
        return Math.Max(value, step);
    }

    #endregion

    #region Issuing

    /// <summary>
    /// Runs the issue step of a station goal rule. Returns true when a goal was assigned.
    /// Never ends the rule and never logs above info level: the existing event tests start this rule on a bare map.
    /// </summary>
    public bool IssueFromRule(Entity<StationGoalRuleComponent> rule)
    {
        var others = EntityQueryEnumerator<StationGoalRuleComponent>();
        while (others.MoveNext(out var otherUid, out var other))
        {
            if (otherUid == rule.Owner || !other.Issued)
                continue;

            _adminLog.Add(LogType.EventRan,
                LogImpact.Low,
                $"Station goal rule {ToPrettyString(rule):rule} did nothing: a station goal was already issued this round by {ToPrettyString(otherUid):other}");
            return false;
        }

        if (!_enabled && !rule.Comp.AdminSent)
        {
            Log.Info($"Station goal rule {ToPrettyString(rule)} did nothing: station goals are disabled.");
            return false;
        }

        rule.Comp.Issued = true;

        if (!_station.TryGetRandomStation<StationEventEligibleComponent>(out var station))
        {
            Log.Info($"Station goal rule {ToPrettyString(rule)} found no event-eligible station.");
            return false;
        }

        var crew = CountCrew();
        Entity<StationGoalComponent>? assigned;
        if (rule.Comp.ForcedGoal is { } forced)
            TryAssign(forced.Id, station.Value.Owner, crew, true, out assigned);
        else
            TryAssignRandom(station.Value.Owner, crew, out assigned);

        if (assigned is not { } goal)
        {
            Log.Info($"Station goal rule {ToPrettyString(rule)} found no station goal that is possible right now.");
            return false;
        }

        AttachGoal(rule, goal, false);
        return true;
    }

    /// <summary>
    /// Admin entry point: sends the named goal (skipping its requirement checks) or a random possible goal.
    /// Replaces the round's goal if one was already issued; otherwise adds and starts the station goal rule,
    /// which lands in the round history so the random event will not also fire.
    /// </summary>
    public bool SendGoal(EntProtoId<StationGoalComponent>? id, [NotNullWhen(true)] out Entity<StationGoalComponent>? goal)
    {
        goal = null;

        if (_ticker.RunLevel != GameRunLevel.InRound)
            return false;

        if (id is { } wanted && !IsGoalPrototype(wanted.Id))
            return false;

        if (TryGetIssuedRule(out var issued))
        {
            var station = GetGoalStation(issued.Comp.Goal);
            if (station == null)
            {
                if (!_station.TryGetRandomStation<StationEventEligibleComponent>(out var picked))
                    return false;

                station = picked.Value.Owner;
            }

            var crew = CountCrew();
            if (id is { } forced)
                TryAssign(forced.Id, station.Value, crew, true, out goal);
            else
                TryAssignRandom(station.Value, crew, out goal);

            if (goal is not { } replacement)
                return false;

            var replaced = false;
            if (issued.Comp.Goal is { } old && Exists(old))
            {
                replaced = true;
                Del(old);
            }

            AttachGoal(issued, replacement, replaced);
            return true;
        }

        if (_ticker.AddGameRule(Rule, force: true) is not { } added
            || !TryComp<StationGoalRuleComponent>(added, out var ruleComp))
            return false;

        ruleComp.ForcedGoal = id;
        ruleComp.AdminSent = true;
        _ticker.StartGameRule((added.Owner, added.Comp));

        if (ruleComp.Goal is not { } sent || !TryComp<StationGoalComponent>(sent, out var sentComp))
            return false;

        goal = (sent, sentComp);
        return true;
    }

    /// <summary>
    /// Stores the goal on the rule, prints the directive and announces it.
    /// </summary>
    private void AttachGoal(Entity<StationGoalRuleComponent> rule, Entity<StationGoalComponent> goal, bool replaced)
    {
        rule.Comp.Goal = goal.Owner;
        rule.Comp.NextEvaluation = _timing.CurTime + rule.Comp.EvaluateInterval;
        _lastGoal = MetaData(goal).EntityPrototype?.ID;

        var faxNames = new List<string>();
        Deliver(goal, rule.Comp.Delivery, faxNames);
        AnnounceIssued(goal, faxNames, rule.Comp.AnnounceDetails, replaced);

        _adminLog.Add(LogType.EventRan,
            LogImpact.Medium,
            $"Station goal {ToPrettyString(goal):goal} issued to {ToPrettyString(goal.Comp.Station):station} by {ToPrettyString(rule):rule}, directive faxed to {faxNames.Count} fax machines");
    }

    /// <summary>
    /// Picks a random goal that is possible for the station right now and assigns it.
    /// Last time's goal is skipped if anything else is possible.
    /// </summary>
    private bool TryAssignRandom(EntityUid station, StationGoalCrew crew, [NotNullWhen(true)] out Entity<StationGoalComponent>? goal)
    {
        goal = null;

        var lavaland = Count<LavalandMapComponent>() > 0;
        var candidates = new List<(EntityPrototype Proto, float Weight)>();
        foreach (var proto in EnumerateGoalPrototypes())
        {
            if (!proto.TryComp<StationGoalComponent>(out var definition, EntityManager.ComponentFactory))
                continue;

            if (IsOffered(definition, crew, lavaland))
                candidates.Add((proto, definition.Weight));
        }

        if (candidates.Count > 1 && _lastGoal != null)
            candidates.RemoveAll(candidate => candidate.Proto.ID == _lastGoal);

        while (candidates.Count > 0)
        {
            var index = PickWeighted(candidates);
            var picked = candidates[index].Proto;
            candidates.RemoveAt(index);

            if (TryAssign(picked.ID, station, crew, false, out goal))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Checks a goal definition against the living crew, using prototype data only.
    /// </summary>
    private static bool IsOffered(StationGoalComponent definition, StationGoalCrew crew, bool lavaland)
    {
        if (definition.Weight <= 0 || crew.Players < definition.MinPlayers)
            return false;

        if (definition.RequiresLavaland && !lavaland)
            return false;

        foreach (var department in definition.RequiredDepartments)
        {
            if (crew.Departments.GetValueOrDefault(department) <= 0)
                return false;
        }

        if (definition.RequiredJobs.Count == 0)
            return true;

        foreach (var job in definition.RequiredJobs)
        {
            if (crew.Jobs.GetValueOrDefault(job) > 0)
                return true;
        }

        return false;
    }

    private int PickWeighted(List<(EntityPrototype Proto, float Weight)> candidates)
    {
        var total = 0f;
        foreach (var candidate in candidates)
        {
            total += candidate.Weight;
        }

        var roll = _random.NextFloat() * total;
        for (var i = 0; i < candidates.Count; i++)
        {
            roll -= candidates[i].Weight;
            if (roll <= 0)
                return i;
        }

        return candidates.Count - 1;
    }

    /// <summary>
    /// Spawns the goal, asks its conditions whether their data sources exist and, if so (or when forced),
    /// fills in its state and lets the conditions resolve their targets and baselines.
    /// </summary>
    public bool TryAssign(
        EntProtoId id,
        EntityUid station,
        StationGoalCrew crew,
        bool ignoreRequirements,
        [NotNullWhen(true)] out Entity<StationGoalComponent>? goal)
    {
        goal = null;

        var uid = Spawn(id, MapCoordinates.Nullspace);
        if (!TryComp<StationGoalComponent>(uid, out var comp))
        {
            Del(uid);
            return false;
        }

        var check = new StationGoalRequirementCheckEvent(station, crew);
        RaiseLocalEvent(uid, ref check);
        if (check.Cancelled && !ignoreRequirements)
        {
            Del(uid);
            return false;
        }

        comp.Station = station;
        comp.IssuedAt = _ticker.RoundDuration();
        comp.CrewAtIssue = crew.Players;
        comp.Reference = _random.Next(1000, 10000);
        // No bank account, no payout: keep the directive honest about it.
        comp.Credits = HasComp<StationBankAccountComponent>(station)
            ? Math.Max(comp.RewardCredits ?? _rewardCredits, 0)
            : 0;
        comp.Completed = false;
        comp.CompletedAt = null;
        comp.Progress = 0f;

        var assigned = new StationGoalAssignedEvent(station, crew);
        RaiseLocalEvent(uid, ref assigned);

        goal = (uid, comp);
        return true;
    }

    /// <summary>
    /// Admin: withdraws the rule's goal. The rule entity is kept, so the round history still holds it
    /// and the random event will not fire again this round.
    /// </summary>
    public void Withdraw(Entity<StationGoalRuleComponent> rule)
    {
        if (rule.Comp.Goal is not { } goal)
            return;

        if (TryComp<StationGoalComponent>(goal, out var comp))
        {
            Announce(Loc.GetString("station-goal-announce-withdrawn", ("name", Loc.GetString(comp.Name))));
            _adminLog.Add(LogType.EventRan, LogImpact.Medium, $"Station goal {ToPrettyString(goal):goal} withdrawn");
            Del(goal);
        }

        rule.Comp.Goal = null;
    }

    #endregion

    #region Lookup

    /// <summary>
    /// The rule that issued this round's goal, whether or not it still holds one.
    /// </summary>
    public bool TryGetIssuedRule(out Entity<StationGoalRuleComponent> rule)
    {
        var query = EntityQueryEnumerator<StationGoalRuleComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (!comp.Issued)
                continue;

            rule = (uid, comp);
            return true;
        }

        rule = default;
        return false;
    }

    /// <summary>
    /// The goal in force this round, if any.
    /// </summary>
    public bool TryGetCurrentGoal(out Entity<StationGoalComponent> goal)
    {
        goal = default;

        if (!TryGetIssuedRule(out var rule)
            || rule.Comp.Goal is not { } uid
            || !TryComp<StationGoalComponent>(uid, out var comp))
            return false;

        goal = (uid, comp);
        return true;
    }

    private EntityUid? GetGoalStation(EntityUid? goal)
    {
        if (!TryComp<StationGoalComponent>(goal, out var comp) || comp.Station is not { } station || !Exists(station))
            return null;

        return station;
    }

    #endregion

    #region Progress

    /// <summary>
    /// Asks the goal's conditions for their objectives and progress. One entry per condition.
    /// </summary>
    public List<StationGoalProgressEntry> GetProgress(Entity<StationGoalComponent> goal)
    {
        var ev = new StationGoalGetProgressEvent(goal.Comp.Station ?? EntityUid.Invalid, new List<StationGoalProgressEntry>());
        RaiseLocalEvent(goal.Owner, ref ev);
        return ev.Entries;
    }

    /// <summary>
    /// Average of the entries' fractions, each clamped to 0..1. Zero without entries.
    /// </summary>
    public static float GetOverallProgress(List<StationGoalProgressEntry> entries)
    {
        if (entries.Count == 0)
            return 0f;

        var sum = 0f;
        foreach (var entry in entries)
        {
            sum += Math.Clamp(entry.Fraction, 0f, 1f);
        }

        return sum / entries.Count;
    }

    /// <summary>
    /// Updates the goal's progress and completes it when every objective is met.
    /// Returns true if this call completed the goal.
    /// </summary>
    public bool Evaluate(EntityUid goal)
    {
        if (!TryComp<StationGoalComponent>(goal, out var comp)
            || comp.Completed
            || comp.Station is not { } station
            || !Exists(station))
            return false;

        var entries = GetProgress((goal, comp));
        comp.Progress = GetOverallProgress(entries);

        if (entries.Count == 0)
            return false;

        foreach (var entry in entries)
        {
            if (entry.Fraction < 1f)
                return false;
        }

        Complete((goal, comp));
        return true;
    }

    /// <summary>
    /// Marks the goal as met, pays the reward and announces it. Later losses do not undo it.
    /// </summary>
    public void Complete(Entity<StationGoalComponent> goal)
    {
        if (goal.Comp.Completed)
            return;

        goal.Comp.Completed = true;
        goal.Comp.CompletedAt = _ticker.RoundDuration();
        goal.Comp.Progress = 1f;

        var name = Loc.GetString(goal.Comp.Name);
        var paid = false;
        if (goal.Comp.Credits > 0
            && goal.Comp.Station is { } station
            && TryComp<StationBankAccountComponent>(station, out var bank))
        {
            if (goal.Comp.RewardAccount is { } account)
                _cargo.UpdateBankAccount((station, bank), goal.Comp.Credits, account);
            else
                _cargo.UpdateBankAccount((station, bank), goal.Comp.Credits, _cargo.CreateAccountDistribution((station, bank)));

            paid = true;
        }

        if (paid)
        {
            var accountText = goal.Comp.RewardAccount is { } rewardAccount
                ? Loc.GetString("station-goal-account-named", ("account", GetAccountName(rewardAccount)))
                : Loc.GetString("station-goal-account-split");

            Announce(Loc.GetString("station-goal-announce-completed-reward",
                ("name", name),
                ("credits", goal.Comp.Credits),
                ("account", accountText)));
        }
        else
        {
            Announce(Loc.GetString("station-goal-announce-completed", ("name", name)));
        }

        _adminLog.Add(LogType.EventRan,
            LogImpact.Medium,
            $"Station goal {ToPrettyString(goal):goal} met by {ToPrettyString(goal.Comp.Station):station}, {(paid ? goal.Comp.Credits : 0)} credits paid");
    }

    /// <summary>
    /// Adds the goal's block to the round-end summary: name, verdict and the final numbers.
    /// </summary>
    public void AppendRoundEndText(EntityUid goal, ref RoundEndTextAppendEvent args)
    {
        if (!TryComp<StationGoalComponent>(goal, out var comp))
            return;

        var entries = GetProgress((goal, comp));

        args.AddLine(Loc.GetString("station-goal-round-end-header",
            ("name", Loc.GetString(comp.Name)),
            ("summary", Loc.GetString(comp.Summary))));

        if (comp.Completed)
        {
            args.AddLine(Loc.GetString("station-goal-round-end-met",
                ("time", FormatTime(comp.CompletedAt ?? TimeSpan.Zero))));
        }
        else
        {
            args.AddLine(Loc.GetString("station-goal-round-end-not-met",
                ("percent", ToPercent(GetOverallProgress(entries)))));
        }

        foreach (var entry in entries)
        {
            args.AddLine(entry.Status);
        }

        args.AddLine(string.Empty);
    }

    #endregion

    #region Formatting

    /// <summary>
    /// Formats a round time as hours and minutes, for example 00:31.
    /// </summary>
    public static string FormatTime(TimeSpan time)
    {
        if (time < TimeSpan.Zero)
            time = TimeSpan.Zero;

        return $"{(int) time.TotalHours:00}:{time.Minutes:00}";
    }

    /// <summary>
    /// Progress as a whole percentage, rounded down so 100 only shows for a met goal.
    /// </summary>
    public static int ToPercent(float progress)
    {
        return (int) Math.Floor(Math.Clamp(progress, 0f, 1f) * 100f);
    }

    #endregion
}
