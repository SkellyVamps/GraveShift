// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server.Chat.Managers;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.Actions;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Ghost;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles;
using Content.Shared.Spawners.Components;
using Content.Shared.Station.Components;
using Content.Shared.StationEvents.Events;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Goobstation.Server._GraveShift.Merits.Audit;

/// <summary>
/// The department audit: an occasional event in which a ghost plays a Central Command inspector whose verdict
/// moves the standing of one department's head by 1.
/// </summary>
/// <remarks>
/// The rule ends itself when the offer runs out, when no department can be audited, or with the verdict. The
/// rule entity stays for the rest of the round, so an ended rule still knows its verdict. A rule that cannot
/// begin is marked abandoned and ends on its next update; it still counts as the round's one audit.
/// </remarks>
public sealed partial class MeritAuditRuleSystem : StationEventSystem<MeritAuditRuleComponent>
{
    [Dependency] private MeritSystem _merits = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    public const string CommendedReason = "AuditCommended";
    public const string ReprimandedReason = "AuditReprimanded";
    private const int MaxNameLength = 64;

    public static readonly EntProtoId Rule = "MeritDepartmentAudit";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GhostRoleSpawnerUsedEvent>(OnSpawnerUsed);
        SubscribeLocalEvent<MeritInspectorComponent, MindAddedMessage>(OnInspectorMindAdded);
        SubscribeNetworkEvent<MeritAuditVerdictRequestEvent>(OnVerdictRequest);
    }

    #region Starting

    /// <summary>
    /// Whether an audit is on offer or under way.
    /// </summary>
    public bool IsAuditRunning()
    {
        var query = QueryActiveRules();
        while (query.MoveNext(out _, out var comp, out _, out _))
        {
            if (!comp.Abandoned)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Adds and starts an audit rule. An audit sent by an admin starts even when the audit is switched off or
    /// the station is nearly empty, and may name the department.
    /// </summary>
    /// <returns>The rule entity, which may already have ended itself. Null when the rule could not be added.</returns>
    public EntityUid? StartAudit(ProtoId<DepartmentPrototype>? department, bool adminSent, string? adminName = null)
    {
        if (GameTicker.AddGameRule(Rule, force: true) is not { } added
            || !TryComp<MeritAuditRuleComponent>(added, out var comp))
            return null;

        comp.ForcedDepartment = department;
        comp.AdminSent = adminSent;

        if (adminSent)
        {
            AdminLogManager.Add(LogType.GraveShiftMerits,
                LogImpact.Medium,
                $"{adminName ?? "An administrator"} started a department audit ({department?.Id ?? "random department"})");
        }

        GameTicker.StartGameRule((added.Owner, added.Comp));
        return added.Owner;
    }

    protected override void Started(Entity<MeritAuditRuleComponent, GameRuleComponent> rule, ref GameRuleStartedEvent args)
    {
        base.Started(rule, ref args);

        var comp = rule.Comp1;

        if (!comp.AdminSent
            && (!_cfg.GetCVar(MeritCVars.Enabled)
                || !_cfg.GetCVar(MeritCVars.AuditEnabled)
                || _ticker.RunLevel != GameRunLevel.InRound
                || _merits.CountLivingCrew() < _cfg.GetCVar(MeritCVars.MinCrew)))
        {
            comp.Abandoned = true;
            return;
        }

        if (comp.ForcedDepartment == null && EligibleDepartments(null).Count == 0
            || !TryGetArrivalPoint(out var coordinates))
        {
            comp.Abandoned = true;
            return;
        }

        comp.SpawnerEntity = SpawnAtPosition(comp.Spawner, coordinates);
        comp.OfferEnds = Timing.CurTime + TimeSpan.FromMinutes(_cfg.GetCVar(MeritCVars.AuditWaitMinutes));

        AdminLogManager.Add(LogType.GraveShiftMerits,
            LogImpact.Low,
            $"Department audit: the inspector role is on offer at {ToPrettyString(comp.SpawnerEntity.Value)}");
    }

    protected override void ActiveTick(EntityUid uid, MeritAuditRuleComponent comp, GameRuleComponent gameRule, float frameTime)
    {
        base.ActiveTick(uid, comp, gameRule, frameTime);

        // Not ended inside the start itself: whoever started the rule may still be working with it.
        if (comp.Abandoned)
        {
            End(uid);
            return;
        }

        if (comp.Inspector != null || Timing.CurTime < comp.OfferEnds)
            return;

        // A raffle for the role is under way: whoever joined in the offer's last seconds is not robbed of
        // it. The raffle has its own time limit, and the offer ends on the first update after it if nobody
        // won.
        if (HasComp<GhostRoleRaffleComponent>(comp.SpawnerEntity))
            return;

        AdminLogManager.Add(LogType.GraveShiftMerits, LogImpact.Low, $"Department audit: nobody took the inspector role");
        End(uid);
    }

    protected override void Ended(Entity<MeritAuditRuleComponent> rule, ref GameRuleEndedEvent args)
    {
        base.Ended(rule, ref args);

        // An offer nobody took goes with its rule, however the rule ended. A taken marker deletes itself.
        if (rule.Comp.Inspector == null && rule.Comp.SpawnerEntity is { } spawner && !TerminatingOrDeleted(spawner))
            QueueDel(spawner);

        rule.Comp.SpawnerEntity = null;
    }

    private void End(EntityUid rule)
    {
        GameTicker.EndGameRule(rule);
    }

    /// <summary>
    /// Whether an audit rule is still running. A rule that has ended has lost its game rule component, and
    /// asking the game ticker about it would log an error each time.
    /// </summary>
    private bool IsRunning(EntityUid rule)
    {
        return HasComp<GameRuleComponent>(rule) && GameTicker.IsGameRuleActive(rule);
    }

    /// <summary>
    /// Where the inspector arrives: one of the station's late-join spawn points, or a random station tile
    /// when the map has none.
    /// </summary>
    private bool TryGetArrivalPoint(out EntityCoordinates coordinates)
    {
        coordinates = EntityCoordinates.Invalid;

        if (!TryGetRandomStation(out var station))
            return false;

        var points = new List<EntityCoordinates>();
        var query = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var point, out var xform))
        {
            if (point.SpawnType == SpawnPointType.LateJoin && Station.GetOwningStation(uid, xform) == station)
                points.Add(xform.Coordinates);
        }

        if (points.Count > 0)
        {
            coordinates = RobustRandom.Pick(points);
            return true;
        }

        return TryComp<StationDataComponent>(station, out var data)
               && TryFindRandomTileOnStation((station.Value, data), out _, out _, out coordinates);
    }

    /// <summary>
    /// The departments that have enough living crew to be audited, without those an account belonged to as
    /// crew this round.
    /// </summary>
    public List<ProtoId<DepartmentPrototype>> EligibleDepartments(NetUserId? exclude)
    {
        var eligible = new List<ProtoId<DepartmentPrototype>>();

        if (!ProtoMan.TryIndex(MeritMath.Rules, out var rules))
            return eligible;

        var living = _merits.CountLivingCrewByDepartment();
        var own = exclude is { } account ? _merits.DepartmentsOf(account) : null;
        var needed = _cfg.GetCVar(MeritCVars.AuditMinDepartmentCrew);

        foreach (var department in rules.AuditDepartments)
        {
            if (living.GetValueOrDefault(department) >= needed && own?.Contains(department) != true)
                eligible.Add(department);
        }

        return eligible;
    }

    #endregion

    #region Arrival

    private void OnSpawnerUsed(ref GhostRoleSpawnerUsedEvent args)
    {
        var query = QueryActiveRules();
        while (query.MoveNext(out var uid, out var comp, out _, out _))
        {
            if (comp.SpawnerEntity != args.Spawner)
                continue;

            comp.Inspector = args.Spawned;
            EnsureComp<MeritInspectorComponent>(args.Spawned).Rule = uid;
            return;
        }
    }

    private void OnInspectorMindAdded(EntityUid uid, MeritInspectorComponent inspector, MindAddedMessage args)
    {
        // The mind's player is set before it is moved into the body.
        if (inspector.Arrived
            || args.Mind.Comp.UserId is not { } account
            || !TryComp<MeritAuditRuleComponent>(inspector.Rule, out var rule)
            || !IsRunning(inspector.Rule))
            return;

        inspector.Arrived = true;
        Arrive((inspector.Rule, rule), uid, account);
    }

    private void Arrive(Entity<MeritAuditRuleComponent> rule, EntityUid mob, NetUserId account)
    {
        var comp = rule.Comp;
        _player.TryGetSessionById(account, out var session);

        var department = comp.ForcedDepartment;
        if (department == null)
        {
            var eligible = EligibleDepartments(account);
            if (eligible.Count > 0)
                department = RobustRandom.Pick(eligible);
        }

        if (department is not { } drawn)
        {
            // The player keeps the body as a plain visitor.
            if (session != null)
                _chatManager.DispatchServerMessage(session, Loc.GetString("merits-audit-brief-none"), true);

            AdminLogManager.Add(LogType.GraveShiftMerits,
                LogImpact.Low,
                $"Department audit: no department could be audited when {ToPrettyString(mob)} arrived");

            End(rule);
            return;
        }

        comp.Department = drawn;
        comp.InspectorAccount = account;
        comp.InspectorName = Truncate(Name(mob));
        comp.ArrivedAt = _ticker.RoundDuration();

        var departmentName = DepartmentName(drawn);

        // To everyone in the round, wherever they are: a station announcement would miss crew off the station.
        ChatSystem.DispatchFilteredAnnouncement(
            Filter.Empty().AddWhere(GameTicker.UserHasJoinedGame),
            Loc.GetString("merits-audit-announce-arrival", ("name", comp.InspectorName), ("department", departmentName)));

        AdminLogManager.Add(LogType.GraveShiftMerits,
            LogImpact.Low,
            $"Department audit: {ToPrettyString(mob)} arrived to audit {drawn.Id}");

        _actions.AddAction(mob, MeritSystem.OpenRecordAction);

        if (session == null)
            return;

        _chatManager.DispatchServerMessage(session,
            Loc.GetString("merits-audit-brief",
                ("department", departmentName),
                ("minutes", _cfg.GetCVar(MeritCVars.AuditMinMinutes))),
            true);

        _merits.SendState(session);
    }

    #endregion

    #region Verdict

    private void OnVerdictRequest(MeritAuditVerdictRequestEvent ev, EntitySessionEventArgs args)
    {
        var success = TryVerdict(args.SenderSession, ev.Verdict, out var message);
        RaiseNetworkEvent(new MeritIssueResultEvent(success, message), args.SenderSession);
    }

    /// <summary>
    /// Whether a session is the inspector of an audit that has a department, and which.
    /// </summary>
    private bool TryGetAudit(ICommonSession session, out Entity<MeritAuditRuleComponent> rule, out EntityUid body)
    {
        rule = default;
        body = default;

        if (session.AttachedEntity is not { } attached
            || !TryComp<MeritInspectorComponent>(attached, out var inspector)
            || !TryComp<MeritAuditRuleComponent>(inspector.Rule, out var comp)
            || comp.Department == null
            || comp.InspectorAccount != session.UserId)
            return false;

        // An audit that was ended without a verdict (by an admin) is over.
        if (comp.Verdict == null && !IsRunning(inspector.Rule))
            return false;

        rule = (inspector.Rule, comp);
        body = attached;
        return true;
    }

    /// <summary>
    /// Gives the verdict of the audit a session is conducting, if every rule allows it.
    /// <paramref name="message"/> is the localised answer for the inspector either way.
    /// </summary>
    public bool TryVerdict(ICommonSession session, MeritAuditVerdict verdict, out string message)
    {
        if (!_cfg.GetCVar(MeritCVars.Enabled))
        {
            message = Loc.GetString("merits-issue-fail-disabled");
            return false;
        }

        // Also when someone else was put into the inspector's body: only the account that took the role rules.
        if (!Enum.IsDefined(verdict) || !TryGetAudit(session, out var rule, out var body))
        {
            message = Loc.GetString("merits-audit-fail-not-inspector");
            return false;
        }

        var comp = rule.Comp;

        if (comp.Verdict != null)
        {
            message = Loc.GetString("merits-audit-fail-done");
            return false;
        }

        if (_ticker.RunLevel != GameRunLevel.InRound)
        {
            message = Loc.GetString("merits-issue-fail-round", ("minutes", _cfg.GetCVar(MeritCVars.MinRoundMinutes)));
            return false;
        }

        if (_mobState.IsDead(body))
        {
            message = Loc.GetString("merits-issue-fail-giver");
            return false;
        }

        if (verdict != MeritAuditVerdict.NoFinding)
        {
            var seconds = SecondsUntilVerdict(comp);
            if (seconds > 0)
            {
                message = Loc.GetString("merits-audit-fail-early", ("minutes", (seconds + 59) / 60));
                return false;
            }

            if (_merits.CountLivingCrew() < _cfg.GetCVar(MeritCVars.MinCrew))
            {
                message = Loc.GetString("merits-issue-fail-crew");
                return false;
            }
        }

        Apply(rule, session, verdict);

        if (verdict == MeritAuditVerdict.NoFinding)
            message = Loc.GetString("merits-audit-ok-none");
        else if (comp.Heads == 0)
            message = Loc.GetString("merits-audit-ok-no-head");
        else
            message = Loc.GetString("merits-audit-ok", ("count", comp.Affected));

        return true;
    }

    private void Apply(Entity<MeritAuditRuleComponent> rule, ICommonSession session, MeritAuditVerdict verdict)
    {
        var comp = rule.Comp;
        if (comp.Department is not { } department || comp.InspectorAccount is not { } inspector)
            return;

        comp.Verdict = verdict;

        if (verdict != MeritAuditVerdict.NoFinding)
        {
            var commended = verdict == MeritAuditVerdict.Commended;
            var notice = commended ? "merits-notice-audit-commended" : "merits-notice-audit-reprimanded";
            var now = DateTime.UtcNow;

            // The head of the department answers for it: nobody else gets an entry. A department without a
            // head still hears its verdict, and nothing is recorded.
            var receivers = _merits.AuditReceivers(department, inspector);
            comp.Heads = receivers.Count;

            var writes = new List<Task<bool>>(receivers.Count);
            foreach (var (account, mindId) in receivers)
            {
                var row = new MeritEntry
                {
                    ReceiverUserId = account.UserId,
                    GiverUserId = inspector.UserId,
                    Department = department.Id,
                    Amount = commended ? 1 : -1,
                    Kind = (int) MeritEntryKind.Audit,
                    Status = (int) MeritEntryStatus.Pending,
                    ReasonId = commended ? CommendedReason : ReprimandedReason,
                    Note = null,
                    GiverName = comp.InspectorName,
                    GiverJob = null,
                    ReceiverName = _merits.EntryName(mindId),
                    RoundId = _ticker.RoundId,
                    IssuedAt = now,
                };

                if (_merits.RuleStrikes(row))
                    row.Status = (int) MeritEntryStatus.Flagged;

                writes.Add(_merits.RecordSystemEntry(row, notice));
            }

            // The number of entries stored, which can be lower than the number of heads: an account the
            // database does not know gets none. Until the database has answered it is the number of heads.
            if (writes.All(write => write.IsCompleted))
            {
                // Every task has finished, and none can fault.
#pragma warning disable RA0004
                comp.Affected = writes.Count(write => write.Result);
#pragma warning restore RA0004
            }
            else
            {
                comp.Affected = receivers.Count;
                _ = CountStored(rule, inspector, writes);
            }
        }

        ChatSystem.DispatchFilteredAnnouncement(
            Filter.Empty().AddWhere(GameTicker.UserHasJoinedGame),
            Loc.GetString(verdict switch
                {
                    MeritAuditVerdict.Commended when comp.Heads == 0 => "merits-audit-announce-commended-no-head",
                    MeritAuditVerdict.Commended => "merits-audit-announce-commended",
                    MeritAuditVerdict.Reprimanded when comp.Heads == 0 => "merits-audit-announce-reprimanded-no-head",
                    MeritAuditVerdict.Reprimanded => "merits-audit-announce-reprimanded",
                    _ => "merits-audit-announce-none",
                },
                ("department", DepartmentName(department))));

        AdminLogManager.Add(LogType.GraveShiftMerits,
            LogImpact.Medium,
            $"Department audit: {session:player} as inspector {comp.InspectorName} gave the verdict {verdict} on {department.Id} in round {_ticker.RoundId}, {comp.Heads} head(s) of the department, {comp.Affected} entries recorded");

        _merits.SendState(session);
        End(rule);
    }

    /// <summary>
    /// Corrects the number of entries a verdict recorded once every write has answered, so that the
    /// round-end line and the inspector's Audit tab show what was stored.
    /// </summary>
    private async Task CountStored(Entity<MeritAuditRuleComponent> rule, NetUserId inspector, List<Task<bool>> writes)
    {
        // The writes never fault.
        var stored = (await Task.WhenAll(writes)).Count(written => written);

        if (TerminatingOrDeleted(rule) || rule.Comp.Affected == stored)
            return;

        AdminLogManager.Add(LogType.GraveShiftMerits,
            LogImpact.Medium,
            $"Department audit: {stored} of the {rule.Comp.Affected} entries of the verdict could be stored");

        rule.Comp.Affected = stored;

        if (_player.TryGetSessionById(inspector, out var session))
            _merits.SendState(session);
    }

    protected override void AppendRoundEndText(Entity<MeritAuditRuleComponent> rule, ref RoundEndTextAppendEvent args)
    {
        base.AppendRoundEndText(rule, ref args);

        // Called for ended rules too.
        if (rule.Comp.Verdict is not { } verdict || rule.Comp.Department is not { } department)
            return;

        // A commendation or reprimand of a department without a head says so.
        var line = verdict != MeritAuditVerdict.NoFinding && rule.Comp.Heads == 0
            ? "merits-audit-roundend-no-head"
            : "merits-audit-roundend";

        args.AddLine(Loc.GetString(line,
            ("department", DepartmentName(department)),
            ("verdict", Loc.GetString(verdict switch
            {
                MeritAuditVerdict.Commended => "merits-audit-verdict-commended",
                MeritAuditVerdict.Reprimanded => "merits-audit-verdict-reprimanded",
                _ => "merits-audit-verdict-none",
            })),
            ("count", rule.Comp.Affected)));
    }

    /// <summary>
    /// The audit a session is conducting, for its service record. Null for everyone but the inspector.
    /// </summary>
    public MeritAuditData? GetAuditData(ICommonSession session)
    {
        if (!TryGetAudit(session, out var rule, out _) || rule.Comp.Department is not { } department)
            return null;

        return new MeritAuditData(department.Id, SecondsUntilVerdict(rule.Comp), rule.Comp.Verdict, rule.Comp.Affected);
    }

    /// <summary>
    /// Whole seconds until the inspector may commend or reprimand, rounded up. 0 when they may.
    /// </summary>
    private int SecondsUntilVerdict(MeritAuditRuleComponent comp)
    {
        if (comp.ArrivedAt is not { } arrived)
            return 0;

        var left = arrived + TimeSpan.FromMinutes(_cfg.GetCVar(MeritCVars.AuditMinMinutes)) - _ticker.RoundDuration();
        return left <= TimeSpan.Zero ? 0 : (int) Math.Ceiling(left.TotalSeconds);
    }

    #endregion

    private string DepartmentName(ProtoId<DepartmentPrototype> id)
    {
        return ProtoMan.TryIndex(id, out var department) ? Loc.GetString(department.Name) : id.Id;
    }

    private static string Truncate(string text)
    {
        return text.Length <= MaxNameLength ? text : text[..MaxNameLength];
    }
}
