// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Immutable;
using System.Linq;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server.Administration.Managers;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Events;
using Content.Server.Station.Events;
using Content.Shared.GameTicking;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.Merits;

/// <summary>
/// Locks the jobs that need standing points. It stands beside the playtime gate and the job whitelist and,
/// like them, only ever removes or blocks a job; it never adds one back.
/// </summary>
/// <remarks>
/// The decision is made once per round and job, when the round's first jobs are about to be handed out: a
/// job that no ready player both qualifies for and has switched on is open to everyone for that round, at
/// round start and for late joiners. Otherwise the job is on points for the round. Before a round has decided
/// (in the lobby) nothing is locked: nobody can be given a job there anyway.
/// A player is judged every time a job is chosen, from the live counters; someone who drops below a
/// threshold during a round keeps the job they are playing.
/// </remarks>
public sealed partial class MeritGateSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private MeritManager _manager = default!;
    [Dependency] private MeritSystem _merits = default!;
    [Dependency] private IBanManager _bans = default!;

    private ImmutableArray<MeritJobGate> _gates = [];

    /// <summary>
    /// The gated jobs that are open to everyone in the running round.
    /// </summary>
    private readonly HashSet<ProtoId<JobPrototype>> _open = new();

    /// <summary>
    /// Whether the running round has decided which jobs are on points.
    /// </summary>
    public bool RoundDecided { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<RulePlayerSpawningEvent>(OnPlayerSpawning);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
        SubscribeLocalEvent<StationJobsGetCandidatesEvent>(OnStationJobsGetCandidates);
        SubscribeLocalEvent<IsRoleAllowedEvent>(OnIsRoleAllowed);
        SubscribeLocalEvent<GetDisallowedJobsEvent>(OnGetDisallowedJobs);

        CacheGates();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs ev)
    {
        if (ev.WasModified<MeritRulesPrototype>())
            CacheGates();
    }

    private void CacheGates()
    {
        _gates = ProtoMan.TryIndex(MeritMath.Rules, out var rules)
            ? [..rules.Gates]
            : [];
    }

    private bool GateActive => _cfg.GetCVar(MeritCVars.Enabled) && _cfg.GetCVar(MeritCVars.Gate);

    /// <summary>
    /// The gates of the rules prototype.
    /// </summary>
    public ImmutableArray<MeritJobGate> Gates => _gates;

    public bool TryGetGate(ProtoId<JobPrototype> job, out MeritJobGate gate)
    {
        foreach (var candidate in _gates)
        {
            if (candidate.Job != job)
                continue;

            gate = candidate;
            return true;
        }

        gate = default!;
        return false;
    }

    /// <summary>
    /// Whether the command exam is part of qualifying for this gate at present.
    /// </summary>
    public bool NeedsExam(MeritJobGate gate)
    {
        return gate.Exam && _cfg.GetCVar(MeritCVars.ExamRequired);
    }

    /// <summary>
    /// Whether a connected user qualifies for a gate: every listed counter and, where the gate asks for it,
    /// a passed command exam.
    /// </summary>
    public bool Qualifies(NetUserId user, MeritJobGate gate)
    {
        return StandingMath.MeetsGate(gate.Points, _manager.GetStanding(user))
               && (!NeedsExam(gate) || _manager.HasPassedExam(user));
    }

    /// <summary>
    /// Whether the service record keeps this user out of this job right now. Missing data never locks, and
    /// neither does a round that has not decided yet.
    /// </summary>
    public bool IsLocked(NetUserId user, ProtoId<JobPrototype> job)
    {
        if (!GateActive
            || !RoundDecided
            || !TryGetGate(job, out var gate)
            || _open.Contains(job)
            || !_manager.IsLoaded(user))
            return false;

        return !Qualifies(user, gate);
    }

    /// <summary>
    /// Whether a gated job is open to everyone in the running round.
    /// </summary>
    public bool IsOpen(ProtoId<JobPrototype> job)
    {
        return RoundDecided && _open.Contains(job);
    }

    /// <summary>
    /// The gated jobs that are open to everyone in the running round, in the order of the rules.
    /// </summary>
    public List<string> OpenJobs()
    {
        var open = new List<string>();
        foreach (var gate in _gates)
        {
            if (IsOpen(gate.Job))
                open.Add(gate.Job.Id);
        }

        return open;
    }

    private void OnPlayerSpawning(RulePlayerSpawningEvent ev)
    {
        Decide(ev.PlayerPool.Select(session => session.UserId), ev.Profiles);
    }

    /// <summary>
    /// Decides, for the round that is starting, which gated jobs are on points: those that at least one
    /// ready player both qualifies for and has switched on in the character they readied with. Every other
    /// gated job is open to everyone for the round. The decision stands until the round is over.
    /// </summary>
    public void Decide(IEnumerable<NetUserId> ready, IReadOnlyDictionary<NetUserId, HumanoidCharacterProfile> profiles)
    {
        _open.Clear();
        RoundDecided = true;

        var players = ready.ToList();

        foreach (var gate in _gates)
        {
            var wanted = false;
            foreach (var user in players)
            {
                if (!_manager.IsLoaded(user)
                    || !profiles.TryGetValue(user, out var profile)
                    || !profile.JobPriorities.TryGetValue(gate.Job, out var priority)
                    || priority == JobPriority.Never
                    || !Qualifies(user, gate)
                    // Someone who is banned from the job cannot take it, so they do not put it on points
                    // and keep everyone else out of it for the round.
                    || _bans.GetJobBans(user) is { } bans && bans.Contains(gate.Job))
                    continue;

                wanted = true;
                break;
            }

            if (!wanted)
                _open.Add(gate.Job);
        }

        _merits.SendStateToAll();
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        // The service record sends everyone their state when a round is cleaned up; this runs first or
        // second, so it sends again to be sure the lobby shows nothing as decided.
        Undecide();
    }

    /// <summary>
    /// Forgets the round's decision, as in the lobby before a round.
    /// </summary>
    public void Undecide()
    {
        if (!RoundDecided && _open.Count == 0)
            return;

        _open.Clear();
        RoundDecided = false;
        _merits.SendStateToAll();
    }

    private void OnStationJobsGetCandidates(ref StationJobsGetCandidatesEvent ev)
    {
        if (!GateActive)
            return;

        for (var i = ev.Jobs.Count - 1; i >= 0; i--)
        {
            if (IsLocked(ev.Player, ev.Jobs[i]))
                ev.Jobs.RemoveSwap(i);
        }
    }

    private void OnIsRoleAllowed(ref IsRoleAllowedEvent ev)
    {
        if (ev.Jobs is null || !GateActive)
            return;

        foreach (var job in ev.Jobs)
        {
            if (IsLocked(ev.Player.UserId, job))
                ev.Cancelled = true;
        }
    }

    private void OnGetDisallowedJobs(ref GetDisallowedJobsEvent ev)
    {
        if (!GateActive)
            return;

        foreach (var gate in _gates)
        {
            if (IsLocked(ev.Player.UserId, gate.Job))
                ev.Jobs.Add(gate.Job);
        }
    }
}
