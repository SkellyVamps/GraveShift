// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server.GameTicking.Events;
using Content.Server.Station.Events;
using Content.Shared.Roles;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.Merits;

/// <summary>
/// Locks the jobs that need standing. It stands beside the playtime gate and the job whitelist and, like
/// them, only ever removes or blocks a job; it never adds one back.
/// </summary>
public sealed partial class MeritGateSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private MeritManager _manager = default!;

    private ImmutableArray<MeritJobGate> _gates = [];

    /// <summary>
    /// How many accounts on record qualify for each gated job, as of the last count.
    /// </summary>
    private readonly Dictionary<ProtoId<JobPrototype>, int> _qualified = new();

    /// <summary>
    /// Whether a count has finished since the server started.
    /// </summary>
    private bool _counted;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<StationJobsGetCandidatesEvent>(OnStationJobsGetCandidates);
        SubscribeLocalEvent<IsRoleAllowedEvent>(OnIsRoleAllowed);
        SubscribeLocalEvent<GetDisallowedJobsEvent>(OnGetDisallowedJobs);

        CacheGates();
        _ = Recount();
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
    /// Whether a connected user qualifies for a gate: the standing and, where the gate asks for it, a
    /// passed command exam.
    /// </summary>
    public bool Qualifies(NetUserId user, MeritJobGate gate)
    {
        return MeritMath.MeetsGate(gate, _manager.GetStanding(user), out _)
               && (!NeedsExam(gate) || _manager.HasPassedExam(user));
    }

    /// <summary>
    /// Whether the service record keeps this user out of this job. Missing data never locks.
    /// </summary>
    public bool IsLocked(NetUserId user, ProtoId<JobPrototype> job)
    {
        if (!GateActive
            || !TryGetGate(job, out var gate)
            || IsWaived(job)
            || !_manager.IsLoaded(user))
            return false;

        return !Qualifies(user, gate);
    }

    /// <summary>
    /// Safety valve: whether the gate of this job is held open for everyone, because too few accounts on
    /// record qualify for it or because nothing has been counted yet.
    /// </summary>
    public bool IsWaived(ProtoId<JobPrototype> job)
    {
        var minimum = _cfg.GetCVar(MeritCVars.GateMinQualified);
        return minimum > 0 && (!_counted || _qualified.GetValueOrDefault(job) < minimum);
    }

    /// <summary>
    /// The gated jobs that are currently held open for everyone.
    /// </summary>
    public List<string> WaivedJobs()
    {
        var waived = new List<string>();
        foreach (var gate in _gates)
        {
            if (IsWaived(gate.Job))
                waived.Add(gate.Job.Id);
        }

        return waived;
    }

    /// <summary>
    /// How many accounts on record qualified for a gated job at the last count.
    /// </summary>
    public int QualifiedCount(ProtoId<JobPrototype> job)
    {
        return _qualified.GetValueOrDefault(job);
    }

    /// <summary>
    /// Counts, from the database, how many accounts qualify for each gated job.
    /// </summary>
    /// <returns>Whether the set of jobs held open changed.</returns>
    public async Task<bool> Recount()
    {
        var before = WaivedJobs();

        // Read before the first await, so that one count never mixes two settings.
        var examRequired = _cfg.GetCVar(MeritCVars.ExamRequired);

        List<(Guid User, string Department, int Sum)> sums;
        var passers = new HashSet<Guid>();
        try
        {
            sums = await _manager.GetStandingSums();

            if (examRequired)
                passers.UnionWith(await _manager.GetExamPassers());
        }
        catch (Exception e)
        {
            Log.Error($"Could not count the accounts that meet the merit requirements: {e}");
            return false;
        }

        var tracked = ProtoMan.TryIndex(MeritMath.Rules, out var rules)
            ? rules.Departments.Select(d => d.Id).ToHashSet()
            : new HashSet<string>();
        var floor = _cfg.GetCVar(MeritCVars.StandingFloor);

        var standing = new Dictionary<Guid, Dictionary<string, int>>();
        foreach (var (user, department, sum) in sums)
        {
            if (!tracked.Contains(department))
                continue;

            standing.GetOrNew(user)[department] = Math.Max(sum, floor);
        }

        _qualified.Clear();
        foreach (var gate in _gates)
        {
            var count = 0;
            foreach (var (user, departments) in standing)
            {
                if (MeritMath.MeetsGate(gate, departments, out _)
                    && (!examRequired || !gate.Exam || passers.Contains(user)))
                    count++;
            }

            _qualified[gate.Job] = count;
        }

        _counted = true;

        return !before.SequenceEqual(WaivedJobs());
    }

    /// <summary>
    /// Test hook: forgets that a count has finished, as on a freshly started server.
    /// </summary>
    public void ResetCountForTest()
    {
        _counted = false;
        _qualified.Clear();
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
