using Content.Goobstation.Server.StationEvents.Components;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Server.StationEvents.Events;
using Content.Shared.StationEvents.Events;
using Content.Shared.GameTicking.Components;
using Robust.Shared.Random;
using Content.Shared.Station.Components;

namespace Content.Goobstation.Server.StationEvents.Events;

public sealed partial class JobDistributionErrorRule : StationEventSystem<JobDistributionErrorRuleComponent>
{
    /// <summary>
    /// Early merged from wizden in pr #4677.
    /// </summary>
    [Dependency] private ServerStationJobsSystem _stationJobs = default!;

    protected override void Started(Entity<JobDistributionErrorRuleComponent, GameRuleComponent> rule, ref GameRuleStartedEvent args)
    {
        base.Started(rule, ref args);

        var (_, component, _) = rule;
        if (!TryGetRandomStation(out var chosenStation, HasComp<StationJobsComponent>))
            return;

        int jobsAdded = RobustRandom.Next(component.MinJobs, component.MaxJobs);

        for (int i = 0; i < jobsAdded; i++)
        {
            int slotsAdded = RobustRandom.Next(component.MinAmount, component.MaxAmount);
            var chosenJob = RobustRandom.PickAndTake(component.Jobs);

            _stationJobs.TryAdjustJobSlot(chosenStation.Value, chosenJob, slotsAdded, true, true);
        }
    }
}
