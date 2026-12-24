// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Ghost;
using Content.Shared.Mind.Components;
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
/// The department audit: an occasional event in which a ghost plays a CentCom Auditor. The auditor arrives
/// by shuttle, orders audits and files reports on the audit terminal, and CentCom answers with a verdict that
/// moves the standing points of the department.
/// </summary>
/// <remarks>
/// The rule ends itself when the offer runs out, or once the auditor is gone and no verdict is pending. A
/// rule that cannot begin is marked abandoned and ends on its next update.
/// </remarks>
public sealed partial class MeritAuditRuleSystem : StationEventSystem<MeritAuditRuleComponent>
{
    [Dependency] private MeritSystem _merits = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IChatManager _chatManager = default!;

    private const int MaxNameLength = 64;

    public static readonly EntProtoId Rule = "MeritDepartmentAudit";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GhostRoleSpawnerUsedEvent>(OnSpawnerUsed);
        SubscribeLocalEvent<MeritInspectorComponent, MindAddedMessage>(OnInspectorMindAdded);
        InitializeShuttle();
        InitializeTerminal();
        _merits.RoundClosing += OnRoundClosing;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _merits.RoundClosing -= OnRoundClosing;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        SettleDueReports();
        PrintDue();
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

        if (_cfg.GetCVar(MeritCVars.AuditShuttle) && TryLoadShuttle(comp, out var aboard))
            coordinates = aboard;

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

        if (comp.Inspector != null)
        {
            UpdateShuttle(comp);

            if (AuditorGone(comp) && !VerdictPending())
                End(uid);

            return;
        }

        if (Timing.CurTime < comp.OfferEnds)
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
        RemoveShuttle(rule.Comp);
    }

    /// <summary>
    /// Whether the body of an auditor who arrived is deleted or has no player's mind in it any more.
    /// </summary>
    private bool AuditorGone(MeritAuditRuleComponent comp)
    {
        return comp.ArrivedAt != null
               && (comp.Inspector is not { } body
                   || TerminatingOrDeleted(body)
                   || !TryComp<MindContainerComponent>(body, out var container)
                   || container.Mind == null);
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
        var own = exclude is { } account ? _merits.DepartmentsOfAccount(account) : null;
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
        comp.InspectorAccount = account;
        comp.InspectorName = Truncate(Name(mob));
        comp.ArrivedAt = _ticker.RoundDuration();

        AdminLogManager.Add(LogType.GraveShiftMerits,
            LogImpact.Low,
            $"Department audit: {ToPrettyString(mob)} took the auditor role");

        if (_player.TryGetSessionById(account, out var session))
            _chatManager.DispatchServerMessage(session, Loc.GetString("merits-audit-brief"), true);

        // A shuttle announces the auditor when it docks.
        if (comp.Shuttle == null)
            AnnounceArrival(comp);
        else
            SendShuttle(comp, mob);
    }

    private void AnnounceArrival(MeritAuditRuleComponent comp)
    {
        Announce(Loc.GetString("merits-audit-announce-arrival", ("name", comp.InspectorName)));
    }

    /// <summary>
    /// To everyone in the round, wherever they are: a station announcement would miss crew off the station.
    /// </summary>
    private void Announce(string message)
    {
        ChatSystem.DispatchFilteredAnnouncement(Filter.Empty().AddWhere(GameTicker.UserHasJoinedGame), message);
    }

    #endregion

    private string DepartmentName(ProtoId<DepartmentPrototype> id)
    {
        return ProtoMan.TryIndex(id, out var department) ? Loc.GetString(department.Name) : id.Id;
    }

    private static string Truncate(string text)
    {
        return MeritMath.Truncate(text, MaxNameLength);
    }
}
