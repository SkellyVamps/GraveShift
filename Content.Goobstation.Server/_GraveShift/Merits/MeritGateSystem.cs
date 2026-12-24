// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Immutable;
using System.Linq;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server.Administration.Managers;
using Content.Server.Antag;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Events;
using Content.Server.Station.Events;
using Content.Server.Station.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Server.Player;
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
/// The decision is made once per round and job, when the round's first jobs are about to be handed out. Each
/// ready player counts for one gated job only (see <see cref="Decide"/>). A job that nobody counts for is open
/// to everyone for that round, at round start and for late joiners. Otherwise the job is on points for the
/// round. Before a round has decided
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
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private ServerAntagSelectionSystem _antag = default!;
    [Dependency] private ServerStationJobsSystem _stationJobs = default!;
    [Dependency] private ServerGameTicker _ticker = default!;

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
        // After antagonist selection: who is pre-selected decides who can take a job that may not be one.
        SubscribeLocalEvent<RulePlayerSpawningEvent>(OnPlayerSpawning, after: new[] { typeof(ServerAntagSelectionSystem) });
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
    /// Whether a passed exam is part of qualifying for this gate at present. An exam that cannot be sat (it
    /// is missing, or has no usable question) is not asked for.
    /// </summary>
    public bool NeedsExam(MeritJobGate gate)
    {
        return gate.Exam is { } exam
               && _cfg.GetCVar(MeritCVars.ExamRequired)
               && ProtoMan.TryIndex(exam, out var proto)
               && proto.Drawn > 0;
    }

    /// <summary>
    /// Whether a connected user qualifies for a gate: every listed counter and, where the gate asks for it,
    /// the exam it names, passed.
    /// </summary>
    public bool Qualifies(NetUserId user, MeritJobGate gate)
    {
        return StandingMath.MeetsGate(gate.Points, _manager.GetStanding(user))
               && (!NeedsExam(gate) || _manager.HasPassedExam(user, gate.Exam!.Value));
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
    /// Decides, for the round that is starting, which gated jobs are on points. Each ready player counts
    /// for one of them only: among the gated jobs they have switched on, qualify for and could be given, the
    /// one they set highest, whether or not a station has a place for it at round start. Of two jobs set
    /// equally high, one with such a place comes before one with none, and then the one listed first in the
    /// rules comes first. When more players count for a job
    /// than it has round-start seats, the extra ones count for their next job instead (see
    /// <see cref="CountedJobs"/>). Every gated job nobody counts for is open to everyone for the round. The
    /// decision stands until the round is over.
    /// </summary>
    public void Decide(IEnumerable<NetUserId> ready, IReadOnlyDictionary<NetUserId, HumanoidCharacterProfile> profiles)
    {
        _open.Clear();
        RoundDecided = true;

        var seats = new Dictionary<ProtoId<JobPrototype>, int>();
        foreach (var gate in _gates)
        {
            seats[gate.Job] = RoundStartSeats(gate.Job);
        }

        var wanted = new Dictionary<NetUserId, List<(ProtoId<JobPrototype> Job, JobPriority Priority)>>();
        foreach (var user in ready)
        {
            wanted[user] = WantedJobs(user, profiles, seats);
        }

        var counted = CountedJobs(wanted, seats);
        foreach (var gate in _gates)
        {
            if (!counted.Contains(gate.Job))
                _open.Add(gate.Job);
        }

        _merits.SendStateToAll();
    }

    /// <summary>
    /// The gated jobs a ready player could count for, the one they would rather have first.
    /// </summary>
    private List<(ProtoId<JobPrototype> Job, JobPriority Priority)> WantedJobs(
        NetUserId user,
        IReadOnlyDictionary<NetUserId, HumanoidCharacterProfile> profiles,
        IReadOnlyDictionary<ProtoId<JobPrototype>, int> seats)
    {
        if (!_manager.IsLoaded(user) || !profiles.TryGetValue(user, out var profile))
            return new List<(ProtoId<JobPrototype>, JobPriority)>();

        // The sort is stable: what is left equal stays in the order of the rules.
        return _gates
            .Where(gate => Wants(user, gate, profile))
            .OrderByDescending(gate => profile.JobPriorities[gate.Job])
            .ThenByDescending(gate => seats[gate.Job] > 0)
            .Select(gate => (gate.Job, profile.JobPriorities[gate.Job]))
            .ToList();
    }

    /// <summary>
    /// The jobs that end up with a player counting for them, one job per player. Every player asks for their
    /// first job; a job keeps as many as it has seats and passes the rest on to their next one. It keeps those
    /// who set it highest, among equals those with the fewest jobs left after it (someone with nowhere else to
    /// go stays), and then the lowest account id. The result does not depend on the order the players are
    /// listed in, nor on who is given a job later. A job no station has a seat for keeps one. This does not
    /// look further ahead than one job: in longer chains another choice could sometimes reserve one job more.
    /// </summary>
    private HashSet<ProtoId<JobPrototype>> CountedJobs(
        IReadOnlyDictionary<NetUserId, List<(ProtoId<JobPrototype> Job, JobPriority Priority)>> wanted,
        IReadOnlyDictionary<ProtoId<JobPrototype>, int> seats)
    {
        var holders = new Dictionary<ProtoId<JobPrototype>, List<(NetUserId User, int Index)>>();
        var asking = new Queue<(NetUserId User, int Index)>(wanted.Keys.Select(user => (user, 0)));

        while (asking.TryDequeue(out var claim))
        {
            if (claim.Index >= wanted[claim.User].Count)
                continue;

            var job = wanted[claim.User][claim.Index].Job;
            var held = holders.GetOrNew(job);
            held.Add(claim);
            if (held.Count <= Math.Max(seats[job], 1))
                continue;

            var extra = held
                .OrderByDescending(other => wanted[other.User][other.Index].Priority)
                .ThenBy(other => wanted[other.User].Count - other.Index)
                .ThenBy(other => other.User.UserId)
                .Last();
            held.Remove(extra);
            asking.Enqueue((extra.User, extra.Index + 1));
        }

        return holders.Keys.ToHashSet();
    }

    /// <summary>
    /// Whether a ready player has a gated job switched on and could be given it.
    /// </summary>
    private bool Wants(NetUserId user, MeritJobGate gate, HumanoidCharacterProfile profile)
    {
        return profile.JobPriorities.TryGetValue(gate.Job, out var priority)
               && priority != JobPriority.Never
               && Qualifies(user, gate)
               && CanBeAssigned(user, gate.Job);
    }

    /// <summary>
    /// How many seats the stations have for the job at round start together.
    /// </summary>
    private int RoundStartSeats(ProtoId<JobPrototype> job)
    {
        long seats = 0;
        foreach (var station in _ticker.GetSpawnableStations())
        {
            // A null slot count means the station takes any number.
            if (_stationJobs.GetRoundStartJobs(station).TryGetValue(job, out var slots))
                seats += slots ?? int.MaxValue;
        }

        return (int) Math.Min(seats, int.MaxValue);
    }

    /// <summary>
    /// The checks job assignment makes (role requirements, whitelist, bans, pre-selected antagonist): someone
    /// who could not be given the job does not keep everyone else out of it for the round.
    /// </summary>
    private bool CanBeAssigned(NetUserId user, ProtoId<JobPrototype> job)
    {
        if (!_players.TryGetSessionById(user, out var session)
            || _bans.GetJobBans(user) is { } bans && bans.Contains(job))
            return false;

        var jobs = new List<ProtoId<JobPrototype>> { job };
        var ev = new StationJobsGetCandidatesEvent(user, jobs);
        RaiseLocalEvent(ref ev);
        if (!jobs.Contains(job))
            return false;

        if (_antag.GetPreSelectedAntagSessionsWithBlacklist().TryGetValue(session, out var blacklist)
            && blacklist.Contains(job))
            return false;

        return ProtoMan.Index(job).CanBeAntag || !_antag.GetPreSelectedAntagSessions().Contains(session);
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
