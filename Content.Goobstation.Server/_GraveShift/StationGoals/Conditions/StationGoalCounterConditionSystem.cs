// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.Cargo.Components;
using Content.Server.Salvage.JobBoard;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Content.Shared.Salvage.JobBoard;
using Content.Shared.Station.Systems;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.StationGoals.Conditions;

/// <summary>
/// Handles <see cref="StationGoalCounterConditionComponent"/>: technologies, cargo bounties, salvage jobs
/// and station funds. Only reads the data; nothing here changes the systems it measures.
/// </summary>
public sealed partial class StationGoalCounterConditionSystem : EntitySystem
{
    [Dependency] private StationGoalSystem _goals = default!;
    [Dependency] private StationSystem _station = default!;

    /// <summary>
    /// A research goal is not offered with fewer technologies than this left to unlock.
    /// </summary>
    private const int MinLockedTechnologies = 3;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StationGoalCounterConditionComponent, StationGoalRequirementCheckEvent>(OnRequirementCheck);
        SubscribeLocalEvent<StationGoalCounterConditionComponent, StationGoalAssignedEvent>(OnAssigned);
        SubscribeLocalEvent<StationGoalCounterConditionComponent, StationGoalGetProgressEvent>(OnGetProgress);
    }

    private void OnRequirementCheck(Entity<StationGoalCounterConditionComponent> ent, ref StationGoalRequirementCheckEvent args)
    {
        if (!TryRead(ent.Comp.Counter, args.Station, out _, out var remaining))
        {
            args.Cancelled = true;
            return;
        }

        switch (ent.Comp.Counter)
        {
            case StationGoalCounter.Technologies when remaining < MinLockedTechnologies:
            case StationGoalCounter.SalvageJobs when remaining < 1 || !HasJobBoard(args.Station):
                args.Cancelled = true;
                break;
        }
    }

    private void OnAssigned(Entity<StationGoalCounterConditionComponent> ent, ref StationGoalAssignedEvent args)
    {
        ent.Comp.Required = _goals.ResolveTarget(ent.Comp.Target, args.Crew.Players);
        ent.Comp.Baseline = 0;
        ent.Comp.Best = 0;

        if (!TryRead(ent.Comp.Counter, args.Station, out var value, out var remaining))
            return;

        ent.Comp.Baseline = value;

        // Never ask for more than is left to do.
        if (remaining is { } left && left >= 1)
            ent.Comp.Required = Math.Min(ent.Comp.Required, left);
    }

    private void OnGetProgress(Entity<StationGoalCounterConditionComponent> ent, ref StationGoalGetProgressEvent args)
    {
        var comp = ent.Comp;
        var read = TryRead(comp.Counter, args.Station, out var value, out _);

        if (comp.Counter == StationGoalCounter.StationFunds)
        {
            // Funds follow the live balance: money that is spent again does not count.
            var balance = read ? value : comp.Baseline;
            var goalBalance = comp.Baseline + comp.Required;
            args.Entries.Add(new StationGoalProgressEntry(
                Loc.GetString(comp.Task, ("required", Whole(goalBalance)), ("baseline", Whole(comp.Baseline))),
                Loc.GetString(comp.Status,
                    ("current", Whole(balance)),
                    ("required", Whole(goalBalance)),
                    ("baseline", Whole(comp.Baseline))),
                Fraction(balance - comp.Baseline, comp.Required)));
            return;
        }

        // Count-up counters keep the best value seen, so a destroyed data source does not erase progress.
        if (read)
            comp.Best = Math.Max(comp.Best, value - comp.Baseline);

        args.Entries.Add(new StationGoalProgressEntry(
            Loc.GetString(comp.Task, ("required", Whole(comp.Required)), ("baseline", Whole(comp.Baseline))),
            Loc.GetString(comp.Status,
                ("current", Whole(comp.Best)),
                ("required", Whole(comp.Required)),
                ("baseline", Whole(comp.Baseline))),
            Fraction(comp.Best, comp.Required)));
    }

    /// <summary>
    /// Reads a counter for a station. False when its data source does not exist.
    /// </summary>
    /// <param name="counter">The counter to read.</param>
    /// <param name="station">The station to read it for.</param>
    /// <param name="value">Current value of the counter.</param>
    /// <param name="remaining">How much the counter can still grow, for counters with an upper limit.</param>
    private bool TryRead(StationGoalCounter counter, EntityUid station, out double value, out double? remaining)
    {
        value = 0;
        remaining = null;

        if (!Exists(station))
            return false;

        switch (counter)
        {
            case StationGoalCounter.Technologies:
            {
                var found = false;
                var query = EntityQueryEnumerator<ResearchServerComponent, TechnologyDatabaseComponent>();
                while (query.MoveNext(out var uid, out _, out var database))
                {
                    if (_station.GetOwningStation(uid) != station)
                        continue;

                    var unlocked = database.UnlockedTechnologies;
                    found = true;
                    value = Math.Max(value, unlocked.Count);
                }

                if (!found)
                    return false;

                remaining = Math.Max(ProtoMan.EnumeratePrototypes<TechnologyPrototype>().Count() - value, 0);
                return true;
            }

            case StationGoalCounter.CargoBounties:
            {
                if (!TryComp<StationCargoBountyDatabaseComponent>(station, out var bounties))
                    return false;

                var history = bounties.History;
                foreach (var entry in history)
                {
                    if (entry.Result == CargoBountyHistoryData.BountyResult.Completed)
                        value++;
                }

                return true;
            }

            case StationGoalCounter.SalvageJobs:
            {
                if (!TryComp<SalvageJobsDataComponent>(station, out var jobs))
                    return false;

                // Local copies: the component only grants read access to other systems.
                var completed = jobs.CompletedJobs;
                var ranks = jobs.RankThresholds;
                value = completed.Count;

                var groups = new HashSet<ProtoId<CargoBountyGroupPrototype>>();
                foreach (var rank in ranks.Values)
                {
                    if (rank.BountyGroup is { } group)
                        groups.Add(group);
                }

                var left = 0;
                foreach (var job in ProtoMan.EnumeratePrototypes<CargoBountyPrototype>())
                {
                    if (groups.Contains(job.Group) && !completed.Contains(job.ID))
                        left++;
                }

                remaining = left;
                return true;
            }

            case StationGoalCounter.StationFunds:
            {
                if (!TryComp<StationBankAccountComponent>(station, out var bank))
                    return false;

                var accounts = bank.Accounts;
                foreach (var balance in accounts.Values)
                {
                    value += balance;
                }

                return true;
            }

            default:
                return false;
        }
    }

    private bool HasJobBoard(EntityUid station)
    {
        var query = EntityQueryEnumerator<SalvageJobBoardConsoleComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (_station.GetOwningStation(uid) == station)
                return true;
        }

        return false;
    }

    private static int Whole(double value)
    {
        return (int) Math.Round(value, MidpointRounding.AwayFromZero);
    }

    private static float Fraction(double current, double required)
    {
        if (required <= 0)
            return 1f;

        return (float) Math.Clamp(current / required, 0d, 1d);
    }
}
