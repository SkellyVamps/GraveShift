// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Server.Shuttles;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Ghost.Components;
using Content.Shared.Maps;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Physics;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Robust.Shared.Containers;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Goobstation.Server._GraveShift.Merits.Audit;

// The auditor's shuttle: loaded from an existing shuttle file onto a map of its own, sent to a free dock of
// the station when the role is taken, and removed again. No station map is changed for it. Whenever it cannot
// work, the auditor arrives at an arrivals spawn point instead.
public sealed partial class MeritAuditRuleSystem
{
    [Dependency] private MapLoaderSystem _mapLoader = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;
    [Dependency] private DockingSystem _docking = default!;
    [Dependency] private ServerStationSystem _stations = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedMoverController _mover = default!;

    private void InitializeShuttle()
    {
        SubscribeLocalEvent<FTLCompletedEvent>(OnShuttleArrived);
    }

    /// <summary>
    /// Loads the shuttle and picks the floor tile the auditor will stand on. The shuttle's flight console is
    /// removed, so that nobody can fly it away.
    /// </summary>
    private bool TryLoadShuttle(MeritAuditRuleComponent comp, out EntityCoordinates aboard)
    {
        aboard = EntityCoordinates.Invalid;

        var map = _map.CreateMap(out var mapId);
        var options = DeserializationOptions.Default with { InitializeMaps = true };

        if (!_mapLoader.TryLoadGrid(mapId, comp.ShuttlePath, out var grid, options)
            || !HasComp<ShuttleComponent>(grid.Value)
            || !TryFindFloor(grid.Value, out aboard))
        {
            Log.Warning($"Could not prepare the auditor's shuttle from {comp.ShuttlePath}");
            QueueDel(map);
            return false;
        }

        comp.Shuttle = grid.Value.Owner;
        comp.ShuttleMap = map;

        var consoles = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (consoles.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == comp.Shuttle)
                QueueDel(uid);
        }

        return true;
    }

    /// <summary>
    /// The unblocked floor tile closest to the middle of a grid.
    /// </summary>
    private bool TryFindFloor(Entity<MapGridComponent> grid, out EntityCoordinates coordinates)
    {
        coordinates = EntityCoordinates.Invalid;
        var middle = grid.Comp.LocalAABB.Center;
        var best = float.MaxValue;

        foreach (var tile in _map.GetAllTiles(grid, grid.Comp))
        {
            if (_turf.IsSpace(tile) || _turf.IsTileBlocked(tile, CollisionGroup.MobMask))
                continue;

            var spot = _map.GridTileToLocal(grid, grid.Comp, tile.GridIndices);
            var distance = Vector2.DistanceSquared(spot.Position, middle);
            if (distance >= best)
                continue;

            best = distance;
            coordinates = spot;
        }

        return best < float.MaxValue;
    }

    /// <summary>
    /// A place for a shuttle at a dock of a grid that is free and reserved for nobody: docks with a priority
    /// (arrivals, evacuation) are left alone. Null when there is none.
    /// </summary>
    public DockingConfig? FindFreeDock(EntityUid shuttle, EntityUid grid)
    {
        var shuttleDocks = _docking.GetDocks(shuttle);

        foreach (var (dockUid, dock) in _docking.GetDocks(grid))
        {
            if (dock.Docked || HasComp<PriorityDockComponent>(dockUid))
                continue;

            foreach (var (ownUid, own) in shuttleDocks)
            {
                if (_docking.GetDockingConfig(shuttle, grid, ownUid, own, dockUid, dock) is { } config)
                    return config;
            }
        }

        return null;
    }

    /// <summary>
    /// Flies the shuttle to a free dock, or gives the shuttle up when there is none. Flying without a dock
    /// would leave it in open space, so it is never done.
    /// </summary>
    private void SendShuttle(MeritAuditRuleComponent comp, EntityUid auditor)
    {
        if (comp.Shuttle is not { } shuttle
            || !TryComp<ShuttleComponent>(shuttle, out var drive)
            || !TryGetStationGrid(out var grid)
            || FindFreeDock(shuttle, grid) is not { } config)
        {
            GiveUpShuttle(comp, auditor);
            return;
        }

        _shuttle.FTLToCoordinates(shuttle, drive, config.Coordinates, config.Angle);

        // A jump that never started would leave the auditor on the shuttle's own map for good.
        if (!HasComp<FTLComponent>(shuttle))
            GiveUpShuttle(comp, auditor);
    }

    private bool TryGetStationGrid(out EntityUid grid)
    {
        grid = default;

        if (!TryGetRandomStation(out var station)
            || !TryComp<StationDataComponent>(station, out var data)
            || _stations.GetLargestGrid((station.Value, data)) is not { } largest)
            return false;

        grid = largest;
        return true;
    }

    private void OnShuttleArrived(ref FTLCompletedEvent args)
    {
        var query = QueryActiveRules();
        while (query.MoveNext(out _, out var comp, out _, out _))
        {
            if (comp.Shuttle != args.Entity || comp.DockedAt != null)
                continue;

            QueueDel(comp.ShuttleMap);
            comp.ShuttleMap = null;

            // A dock taken during the flight makes the jump look for any other, arrivals and evacuation
            // included. Those must stay free, so the shuttle leaves at once.
            if (_docking.GetDocks(args.Entity).Any(dock => dock.Comp.Docked) && !AtPriorityDock(args.Entity))
                comp.DockedAt = Timing.CurTime;
            else
                RemoveShuttle(comp);

            AnnounceArrival(comp);
        }
    }

    private bool AtPriorityDock(EntityUid shuttle)
    {
        return _docking.GetDocks(shuttle).Any(dock => HasComp<PriorityDockComponent>(dock.Comp.DockedWith));
    }

    /// <summary>
    /// The fallback after the role was taken: the auditor is moved to an arrivals spawn point.
    /// </summary>
    private void GiveUpShuttle(MeritAuditRuleComponent comp, EntityUid auditor)
    {
        if (TryGetArrivalPoint(out var coordinates))
            _transform.SetCoordinates(auditor, coordinates);

        RemoveShuttle(comp);
        AnnounceArrival(comp);
    }

    private void UpdateShuttle(MeritAuditRuleComponent comp)
    {
        if (comp.Shuttle == null || comp.DockedAt is not { } docked)
            return;

        var stayed = Timing.CurTime - docked;
        if (stayed >= comp.ShuttleLongestStay)
        {
            RemoveShuttle(comp);
            return;
        }

        // Looking who is aboard walks every mob, so not on every tick.
        if (stayed < comp.ShuttleEmptyStay || Timing.CurTime < comp.NextAboardCheck)
            return;

        comp.NextAboardCheck = Timing.CurTime + TimeSpan.FromSeconds(1);
        if (Aboard(comp.Shuttle.Value).Count == 0)
            RemoveShuttle(comp);
    }

    /// <summary>
    /// Everyone on a grid: anything that can live or holds a mind. Ghosts are not aboard.
    /// </summary>
    private List<EntityUid> Aboard(EntityUid grid)
    {
        var found = new HashSet<EntityUid>();

        var mobs = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (mobs.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid == grid)
                found.Add(uid);
        }

        var minds = EntityQueryEnumerator<MindContainerComponent, TransformComponent>();
        while (minds.MoveNext(out var uid, out var container, out var xform))
        {
            if (xform.GridUid == grid && container.Mind != null && !HasComp<GhostComponent>(uid))
                found.Add(uid);
        }

        return found.ToList();
    }

    /// <summary>
    /// Takes the shuttle and its map out of the round. Whoever is still aboard is put on the station first:
    /// behind the dock it is at, or at an arrivals spawn point.
    /// </summary>
    private void RemoveShuttle(MeritAuditRuleComponent comp)
    {
        if (comp.Shuttle is { } shuttle && !TerminatingOrDeleted(shuttle))
        {
            var aboard = Aboard(shuttle);
            if (aboard.Count > 0 && (TryGetDockside(shuttle, out var spot) || TryGetArrivalPoint(out spot)))
            {
                foreach (var uid in aboard)
                {
                    _containers.TryRemoveFromContainer(uid, true);
                    _transform.SetCoordinates(uid, spot);
                }
            }

            _docking.UndockDocks(shuttle);
            ForgetGrid(shuttle);
            QueueDel(shuttle);
        }

        if (comp.ShuttleMap is { } map && !TerminatingOrDeleted(map))
            QueueDel(map);

        comp.Shuttle = null;
        comp.ShuttleMap = null;
        comp.DockedAt = null;
    }

    /// <summary>
    /// A mover keeps the grid it last stood on as the frame of its view for a moment. Those still holding to
    /// a grid that is about to be deleted take the one they are on now.
    /// </summary>
    private void ForgetGrid(EntityUid grid)
    {
        var movers = EntityQueryEnumerator<InputMoverComponent, TransformComponent>();
        while (movers.MoveNext(out var uid, out var mover, out var xform))
        {
            if (mover.RelativeEntity == grid && xform.GridUid != grid)
                _mover.ResetCamera(uid);
        }
    }

    /// <summary>
    /// The tile on the station's side of the dock the shuttle is docked at.
    /// </summary>
    private bool TryGetDockside(EntityUid shuttle, out EntityCoordinates spot)
    {
        foreach (var dock in _docking.GetDocks(shuttle))
        {
            if (dock.Comp.DockedWith is not { } other || TerminatingOrDeleted(other))
                continue;

            var xform = Transform(other);
            var inward = xform.LocalRotation.RotateVec(new Vector2(0f, 1f));
            spot = new EntityCoordinates(xform.ParentUid, xform.LocalPosition + inward);
            return true;
        }

        spot = EntityCoordinates.Invalid;
        return false;
    }
}
