// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.Power.PTL;
using Content.Shared.Station.Systems;

namespace Content.Goobstation.Server._GraveShift.StationGoals.Conditions;

/// <summary>
/// Handles <see cref="StationGoalPowerExportConditionComponent"/>. A laser's total energy only grows while it
/// is selling power through an unobstructed beam, so its increase is the energy actually sold.
/// </summary>
public sealed partial class StationGoalPowerExportConditionSystem : EntitySystem
{
    [Dependency] private StationGoalSystem _goals = default!;
    [Dependency] private StationSystem _station = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StationGoalPowerExportConditionComponent, StationGoalAssignedEvent>(OnAssigned);
        SubscribeLocalEvent<StationGoalPowerExportConditionComponent, StationGoalGetProgressEvent>(OnGetProgress);
    }

    private void OnAssigned(Entity<StationGoalPowerExportConditionComponent> ent, ref StationGoalAssignedEvent args)
    {
        ent.Comp.Required = _goals.ResolveTarget(ent.Comp.Target, args.Crew.Players);
        ent.Comp.Transmitted = 0;
        ent.Comp.Seen.Clear();

        // Energy sold before the directive arrived does not count.
        var query = EntityQueryEnumerator<PTLComponent>();
        while (query.MoveNext(out var uid, out var laser))
        {
            ent.Comp.Seen[uid] = laser.TotalEnergy;
        }
    }

    private void OnGetProgress(Entity<StationGoalPowerExportConditionComponent> ent, ref StationGoalGetProgressEvent args)
    {
        var query = EntityQueryEnumerator<PTLComponent>();
        while (query.MoveNext(out var uid, out var laser))
        {
            if (_station.GetOwningStation(uid) != args.Station)
                continue;

            var last = ent.Comp.Seen.GetValueOrDefault(uid);
            if (laser.TotalEnergy > last)
                ent.Comp.Transmitted += laser.TotalEnergy - last;

            ent.Comp.Seen[uid] = laser.TotalEnergy;
        }

        var fraction = ent.Comp.Required <= 0
            ? 1f
            : (float) Math.Clamp(ent.Comp.Transmitted / ent.Comp.Required, 0d, 1d);

        args.Entries.Add(new StationGoalProgressEntry(
            Loc.GetString(ent.Comp.Task, ("required", ent.Comp.Required)),
            Loc.GetString(ent.Comp.Status, ("current", ent.Comp.Transmitted), ("required", ent.Comp.Required)),
            fraction));
    }
}
