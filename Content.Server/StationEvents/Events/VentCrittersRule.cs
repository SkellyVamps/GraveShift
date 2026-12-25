// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.GameTicking.Rules.Components;
using Content.Server.Pinpointer;
using Content.Server.StationEvents.Components;
using Content.Shared.Antag;
using Content.Shared.EntityTable;
using Content.Shared.GameTicking.Components;
using Content.Shared.Pinpointer;
using Content.Shared.Station.Components;
using Content.Shared.StationEvents.Components;
using Content.Shared.StationEvents.Events;
using Content.Shared.Storage;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server.StationEvents.Events;

/// <summary>
/// DeltaV: Reworked vent critters to spawn a number of mobs at a single telegraphed location.
/// This gives players time to run away and let sec do their job.
/// </summary>
/// <remarks>
/// This entire file is rewritten, ignore upstream changes.
/// </remarks>
public sealed partial class VentCrittersRule : StationEventSystem<VentCrittersRuleComponent>
{
    /*
     * DO NOT COPY PASTE THIS TO MAKE YOUR MOB EVENT.
     * USE THE PROTOTYPE.
     */

    [Dependency] private AntagSelectionSystem _antag = default!;
    [Dependency] private EntityTableSystem _entityTable = default!;
    [Dependency] private ISharedPlayerManager _player = default!;
    [Dependency] private NavMapSystem _navMap = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private List<EntityCoordinates> _locations = new();

    protected override void Added(Entity<VentCrittersRuleComponent, GameRuleComponent> ent, ref GameRuleAddedEvent args)
    {
        var comp = ent.Comp1;

        PickLocation(comp);
        // GraveShift - with no valid location the rule is not ended here but quietly in Started, before any
        // announcement. (Ending in Added is tolerated by GameTicker.SpawnGameRule now, so this is only a choice.)
        if (comp.Location is not {} coords)
            return;

        var mapCoords = _transform.ToMapCoordinates(coords);
        if (!_navMap.TryGetNearestBeacon(mapCoords, out var beacon, out _))
            return;

        var nearest = beacon?.Comp?.Text!;
        Comp<StationEventComponent>(ent).StartAnnouncement = Loc.GetString("station-event-vent-creatures-start-announcement-deltav", ("location", nearest));

        base.Added(ent, ref args);
    }

    protected override void Started(Entity<VentCrittersRuleComponent, GameRuleComponent> ent, ref GameRuleStartedEvent args)
    {
        if (ent.Comp1.Location == null)
        {
            ForceEndSelf((ent.Owner, ent.Comp2));
            return;
        }

        base.Started(ent, ref args);
    }

    protected override void Ended(Entity<VentCrittersRuleComponent> rule, ref GameRuleEndedEvent args)
    {
        base.Ended(rule, ref args);

        var comp = rule.Comp;

        if (comp.Location is not {} coords)
            return;

        // GraveShift - rules now also "end" when their entity is deleted (round cleanup); never spawn into a map that is going away.
        if (TerminatingOrDeleted(rule.Owner) || !coords.IsValid(EntityManager))
            return;

        var players = _antag.GetTotalPlayerCount(_player.Sessions);
        var min = comp.Min * players / comp.PlayerRatio;
        var max = Math.Max(comp.Max * players / comp.PlayerRatio, min); // Goob - Fix (min above max)
        var count = Math.Max(RobustRandom.Next(min, max), 1);
        Log.Info($"Spawning {count} critters for {ToPrettyString(rule):rule}");
        for (int i = 0; i < count; i++)
        {
            foreach (var spawn in _entityTable.GetSpawns(comp.Table))
            {
                SpawnAttachedTo(spawn, coords);
            }
        }

        if (comp.SpecialEntries.Count == 0)
            return;

        // guaranteed spawn
        var specialEntry = RobustRandom.Pick(comp.SpecialEntries);
        SpawnAttachedTo(specialEntry.PrototypeId, coords);
    }

    private void PickLocation(VentCrittersRuleComponent comp)
    {
        if (!Station.TryGetRandomStation<StationEventEligibleComponent>(out var station))
            return;

        var locations = EntityQueryEnumerator<VentCritterSpawnLocationComponent, TransformComponent>();
        _locations.Clear();
        while (locations.MoveNext(out var uid, out _, out var transform))
        {
            if (!transform.Anchored)
                continue;

            if (CompOrNull<StationMemberComponent>(transform.GridUid)?.Station == station.Value.Owner)
            {
                _locations.Add(transform.Coordinates);
            }
        }

        if (_locations.Count > 0)
            comp.Location = RobustRandom.Pick(_locations);
    }
}
