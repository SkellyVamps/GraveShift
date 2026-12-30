// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Mech;
using Content.Shared.Mech.Components;
using Content.Shared.Station.Systems;

namespace Content.Goobstation.Server._GraveShift.StationGoals.Conditions;

/// <summary>
/// Handles <see cref="StationGoalExosuitsConditionComponent"/>: counts exosuits built after the directive
/// arrived that still exist and are not broken.
/// </summary>
public sealed partial class StationGoalExosuitsConditionSystem : EntitySystem
{
    [Dependency] private StationGoalSystem _goals = default!;
    [Dependency] private StationSystem _station = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StationGoalExosuitsConditionComponent, StationGoalAssignedEvent>(OnAssigned);
        SubscribeLocalEvent<StationGoalExosuitsConditionComponent, StationGoalGetProgressEvent>(OnGetProgress);
    }

    private void OnAssigned(Entity<StationGoalExosuitsConditionComponent> ent, ref StationGoalAssignedEvent args)
    {
        ent.Comp.Required = _goals.ResolveTarget(ent.Comp.Target, args.Crew.Players);
        ent.Comp.Preexisting.Clear();
        ent.Comp.Counted.Clear();

        var query = EntityQueryEnumerator<MechComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            ent.Comp.Preexisting.Add(uid);
        }
    }

    private void OnGetProgress(Entity<StationGoalExosuitsConditionComponent> ent, ref StationGoalGetProgressEvent args)
    {
        var comp = ent.Comp;

        var query = EntityQueryEnumerator<MechComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var meta))
        {
            if (comp.Counted.Contains(uid) || comp.Preexisting.Contains(uid))
                continue;

            if (meta.EntityPrototype is { } proto && comp.Excluded.Contains(proto.ID))
                continue;

            if (_station.GetOwningStation(uid) != args.Station)
                continue;

            comp.Counted.Add(uid);
        }

        var working = 0;
        foreach (var uid in comp.Counted)
        {
            if (TryComp<MechComponent>(uid, out var mech) && mech.State != MechState.Broken)
                working++;
        }

        var required = (int) Math.Round(comp.Required, MidpointRounding.AwayFromZero);
        var fraction = comp.Required <= 0
            ? 1f
            : (float) Math.Clamp(working / comp.Required, 0d, 1d);

        args.Entries.Add(new StationGoalProgressEntry(
            Loc.GetString(comp.Task, ("required", required)),
            Loc.GetString(comp.Status, ("current", working), ("required", required)),
            fraction));
    }
}
