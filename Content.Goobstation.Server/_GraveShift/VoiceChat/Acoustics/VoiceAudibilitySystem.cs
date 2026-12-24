// SPDX-License-Identifier: MIT
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f) and adapted to Goob's voice chat

using System.Numerics;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.Mobs.Components;
using Content.Shared.Wall;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server._GraveShift.VoiceChat.Acoustics;

/// <summary>
/// How well a voice gets from one place to another: walls, closed doors, windows, vacuum and containers.
/// It does not decide who is in range of whom; the voice chat routing does that.
/// </summary>
/// <remarks>
/// On one grid, sound takes the shortest path over the tiles from the speaker (<see cref="AcousticField"/>), so it
/// goes round walls through open doorways. Between grids, or off grid, it has to go in a straight line.
/// Tile data is cached per grid and paths per source; both are dropped when something air tight or a floor tile
/// changes nearby, and grow stale after <see cref="MaxAge"/> so that pressure changes are picked up.
/// </remarks>
public sealed partial class VoiceAudibilitySystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan CleanupInterval = TimeSpan.FromSeconds(10);

    // The client's volume is full up to here and falls off in a straight line to the range.
    private const float FullVolumeDistance = 1f;
    // Someone right beside a container still hears the person inside, however short the range.
    private const float ContainerReserve = 1.5f;
    private const float LineStep = 0.25f;

    private EntityQuery<AirtightComponent> _airtightQuery;
    private EntityQuery<VoiceAcousticBarrierComponent> _barrierQuery;
    private EntityQuery<VoiceContainerAcousticsComponent> _containerQuery;
    private EntityQuery<MapGridComponent> _gridQuery;
    private EntityQuery<WallMountComponent> _wallMountQuery;
    private EntityQuery<MobStateComponent> _mobQuery;

    private readonly Dictionary<EntityUid, GridAcoustics> _grids = new();
    private readonly Dictionary<EntityUid, SourceField> _fields = new();
    private readonly Dictionary<EntityUid, Place> _places = new();
    private readonly HashSet<(EntityUid Grid, Vector2i Tile)> _crossed = new();
    private readonly List<EntityUid> _stale = new();

    private float _minPressure;
    private float _fullPressure;
    private float _defaultPenalty;
    private float _defaultMuffle;
    private TimeSpan _nextCleanup;

    /// <summary>
    /// Whether the voice.acoustics setting is on.
    /// </summary>
    public bool Enabled { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        _airtightQuery = GetEntityQuery<AirtightComponent>();
        _barrierQuery = GetEntityQuery<VoiceAcousticBarrierComponent>();
        _containerQuery = GetEntityQuery<VoiceContainerAcousticsComponent>();
        _gridQuery = GetEntityQuery<MapGridComponent>();
        _wallMountQuery = GetEntityQuery<WallMountComponent>();
        _mobQuery = GetEntityQuery<MobStateComponent>();

        SubscribeLocalEvent<AirtightChanged>(OnAirtightChanged);
        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);
        SubscribeLocalEvent<GridRemovalEvent>(OnGridRemoved);

        Subs.CVar(_cfg, GoobCVars.VoiceChatAcoustics, value => Enabled = value, true);
        Subs.CVar(_cfg, GoobCVars.VoiceChatMinPressure, value => { _minPressure = value; InvalidateAll(); }, true);
        Subs.CVar(_cfg, GoobCVars.VoiceChatFullPressure, value => _fullPressure = value, true);
        Subs.CVar(_cfg, GoobCVars.VoiceChatDefaultBarrierPenalty, value => { _defaultPenalty = value; InvalidateAll(); }, true);
        Subs.CVar(_cfg, GoobCVars.VoiceChatDefaultBarrierMuffle, value => { _defaultMuffle = value; InvalidateAll(); }, true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextCleanup)
            return;

        _nextCleanup = now + CleanupInterval;
        _stale.Clear();
        foreach (var (source, field) in _fields)
        {
            if (now - field.Computed > CleanupInterval)
                _stale.Add(source);
        }

        foreach (var source in _stale)
        {
            _fields.Remove(source);
        }
    }

    private void OnAirtightChanged(ref AirtightChanged args)
    {
        // The event carries no position when an entity is first set up, so also use where the component last was.
        Invalidate(args.Position.Grid, args.Position.Tile);
        Invalidate(args.Airtight.LastPosition.Grid, args.Airtight.LastPosition.Tile);
    }

    private void OnTileChanged(ref TileChangedEvent args)
    {
        foreach (var change in args.Changes)
        {
            Invalidate(args.Entity, change.GridIndices);
        }
    }

    private void OnGridRemoved(GridRemovalEvent args)
    {
        _grids.Remove(args.EntityUid);
    }

    private void Invalidate(EntityUid grid, Vector2i tile)
    {
        if (!_grids.TryGetValue(grid, out var data) || !data.Tiles.Remove(tile))
            return;

        // Only the paths that reach this far can have changed.
        foreach (var field in _fields.Values)
        {
            if (field.Grid != grid)
                continue;

            var delta = field.Field.Origin - tile;
            if (Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y)) <= field.MaxDistance + 1f)
                field.Dirty = true;
        }
    }

    private void InvalidateAll()
    {
        _grids.Clear();
        _fields.Clear();
    }

    /// <summary>
    /// Where entities are is remembered until this is called, so call it when they may have moved.
    /// </summary>
    public void ResetPositions()
    {
        _places.Clear();
    }

    /// <summary>
    /// Whether voice can be made or picked up where this entity is: there is enough air around it.
    /// </summary>
    public bool HasAir(EntityUid uid)
    {
        return PressureFactor(GetPlace(uid)) > 0f;
    }

    /// <summary>
    /// Whether this is open floor with air on it, rather than the inside of a wall or a closed door.
    /// </summary>
    public bool IsOpenAir(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || !_gridQuery.TryComp(grid, out var gridComp))
            return HasAir(uid);

        var tile = GetTile(grid, _map.TileIndicesFor(grid, gridComp, xform.Coordinates));
        return tile.Open && tile.Fill.IsNone && tile.Pressure >= _minPressure;
    }

    /// <summary>
    /// What happens to a voice on its way from <paramref name="source"/> to <paramref name="ear"/>.
    /// </summary>
    /// <param name="range">How far this voice carries in open air, which its volume falls off over.</param>
    /// <param name="limit">How far it may have to carry here, counting detours and obstacles.</param>
    /// <param name="pressure">How well the air carries the voice, from 0 to 1.</param>
    /// <returns>False if nothing can be heard.</returns>
    public bool TryGetAcoustic(EntityUid source, EntityUid ear, float range, float limit, out VoiceAcoustic acoustic, out float pressure)
    {
        acoustic = VoiceAcoustic.Clean;
        pressure = 1f;

        var from = GetPlace(source);
        var to = GetPlace(ear);

        if (from.Map.MapId != to.Map.MapId || from.Map.MapId == MapId.Nullspace)
            return false;

        // A radio or phone you carry is heard wherever you are.
        if (source == ear || IsInside(from, ear) && !_mobQuery.HasComp(source))
            return true;

        var shared = CountShared(from.Containers, to.Containers);

        // Both in the very same container, breathing the same air.
        if (shared > 0 && shared == from.Containers.Count && shared == to.Containers.Count)
        {
            pressure = Factor(_atmos.GetContainingMixture(source));
            acoustic = VoiceAcoustic.From(pressure, 0f);
            return pressure > 0f;
        }

        pressure = PressureFactor(from) * PressureFactor(to);
        if (pressure <= 0f)
            return false;

        var straight = Vector2.Distance(from.Map.Position, to.Map.Position);
        if (straight > limit)
            return false;

        var extra = 0f;
        float muffle;

        if (from.Grid is { } grid && grid == to.Grid)
        {
            var field = GetField(source, grid, from.Tile, limit);
            if (!field.TryGetNode(to.Tile, out var node))
                return false;

            // Only what the path costs beyond open floor, so that open air sounds the same as with no acoustics.
            extra = MathF.Max(0f, node.Distance - TileDistance(from.Tile, to.Tile));
            muffle = node.Muffle;
        }
        else
        {
            var barrier = TraceLine(from, to);
            if (barrier.Blocks)
                return false;

            extra = barrier.Penalty;
            muffle = barrier.Muffle;
        }

        // What both are inside of does not separate them.
        var container = 0f;
        for (var i = 0; i < from.Containers.Count - shared; i++)
        {
            container += from.Containers[i].Penalty;
        }

        for (var i = 0; i < to.Containers.Count - shared; i++)
        {
            container += to.Containers[i].Penalty;
        }

        var distance = straight + extra + MathF.Min(container, MathF.Max(0f, range - ContainerReserve));
        if (distance > limit)
            return false;

        // The client already fades the voice over the straight distance; this is what is left over.
        var direct = AcousticMath.Falloff(straight, FullVolumeDistance, range, 1f);
        var gain = direct > 0f ? AcousticMath.Falloff(distance, FullVolumeDistance, range, 1f) / direct : 1f;
        acoustic = VoiceAcoustic.From(gain * pressure, muffle);
        return true;
    }

    private static float TileDistance(Vector2i a, Vector2i b)
    {
        var x = Math.Abs(a.X - b.X);
        var y = Math.Abs(a.Y - b.Y);
        return Math.Max(x, y) + (MathF.Sqrt(2f) - 1f) * Math.Min(x, y);
    }

    private static bool IsInside(Place place, EntityUid owner)
    {
        foreach (var container in place.Containers)
        {
            if (container.Owner == owner)
                return true;
        }

        return false;
    }

    private static int CountShared(List<(EntityUid Owner, float Penalty)> a, List<(EntityUid Owner, float Penalty)> b)
    {
        // Innermost first, so compare from the end.
        var shared = 0;
        while (shared < a.Count && shared < b.Count && a[a.Count - 1 - shared].Owner == b[b.Count - 1 - shared].Owner)
        {
            shared++;
        }

        return shared;
    }

    private Place GetPlace(EntityUid uid)
    {
        if (_places.TryGetValue(uid, out var place))
            return place;

        var containers = new List<(EntityUid Owner, float Penalty)>();
        var outermost = uid;

        for (var depth = 0; depth < 8; depth++)
        {
            if (!_container.TryGetContainingContainer((outermost, null, null), out var container))
                break;

            outermost = container.Owner;
            containers.Add((outermost, _containerQuery.TryComp(outermost, out var acoustics) ? acoustics.Penalty : 0f));
        }

        var xform = Transform(outermost);
        var coordinates = _transform.GetMapCoordinates(outermost, xform);
        EntityUid? grid = null;
        var tile = Vector2i.Zero;
        Vector2i? airTile = null;

        if (xform.GridUid is { } gridUid && _gridQuery.TryComp(gridUid, out var gridComp))
        {
            grid = gridUid;
            tile = _map.TileIndicesFor(gridUid, gridComp, xform.Coordinates);

            // A tile filled by a structure may have no air of its own, so the air beside it counts. Intercoms,
            // cameras and the like sit inside the wall: they also sound and listen on the tile they face. Someone
            // standing in plastic flaps or a holofan stays where they are.
            var fill = GetTile(gridUid, tile).Fill;
            if (!fill.IsNone)
            {
                airTile = FindOpenTile(outermost, xform, gridUid, tile);
                if (fill.Blocks || !_mobQuery.HasComp(outermost))
                    tile = airTile.Value;
            }
        }

        place = new Place(uid, outermost, coordinates, grid, tile, containers, airTile);
        _places[uid] = place;
        return place;
    }

    private Vector2i FindOpenTile(EntityUid uid, TransformComponent xform, EntityUid grid, Vector2i tile)
    {
        var angle = _wallMountQuery.TryComp(uid, out var mount) ? mount.Direction + xform.LocalRotation : Angle.Zero;
        var facing = angle.ToWorldVec();
        var front = new Vector2i((int) MathF.Round(facing.X), (int) MathF.Round(facing.Y));
        if (front == Vector2i.Zero)
            front = new Vector2i(0, -1);

        var left = new Vector2i(-front.Y, front.X);
        ReadOnlySpan<Vector2i> offsets = stackalloc Vector2i[]
        {
            front, -front, left, -left,
            front * 2, -front * 2, left * 2, -left * 2,
            front + left, front - left, -front + left, -front - left,
        };

        // The first open tile with air, so that the vacuum side of a hull is not picked; else the first open one.
        Vector2i? airless = null;
        foreach (var offset in offsets)
        {
            var other = GetTile(grid, tile + offset);
            if (!other.Open || !other.Fill.IsNone)
                continue;

            if (other.Pressure >= _minPressure)
                return tile + offset;

            airless ??= tile + offset;
        }

        return airless ?? tile;
    }

    private float PressureFactor(Place place)
    {
        // What is around the outermost container: the air inside a sealed suit or mech carries nothing outside.
        var mixture = place.AirTile is { } air && place.Grid is { } grid
            ? _atmos.GetTileMixture(grid, Transform(grid).MapUid, air)
            : _atmos.GetContainingMixture(place.Outermost);
        return Factor(mixture);
    }

    private float Factor(GasMixture? mixture)
    {
        return AcousticMath.PressureFactor(mixture?.Pressure ?? 0f, _minPressure, _fullPressure);
    }

    private AcousticField GetField(EntityUid source, EntityUid grid, Vector2i origin, float limit)
    {
        // Paths over tiles are up to a tenth longer than straight lines, and both ends may be off their tile's middle.
        var maxDistance = limit * 1.09f + 2f;
        var now = _timing.CurTime;

        if (!_fields.TryGetValue(source, out var cached))
        {
            cached = new SourceField();
            _fields[source] = cached;
        }
        else if (!cached.Dirty && cached.Grid == grid && cached.Field.Origin == origin &&
                 cached.MaxDistance >= maxDistance && now - cached.Computed < MaxAge)
        {
            return cached.Field;
        }

        var data = GetGrid(grid);
        cached.Field.Compute(data.Source, origin, new AcousticSettings(maxDistance, _minPressure));
        cached.Grid = grid;
        cached.MaxDistance = maxDistance;
        cached.Computed = now;
        cached.Dirty = false;
        return cached.Field;
    }

    /// <summary>
    /// What lies on the straight line between two places that are not on the same grid. Vacuum blocks.
    /// </summary>
    private AcousticBarrier TraceLine(Place from, Place to)
    {
        var blocked = new AcousticBarrier(0f, 1f, true);
        var total = AcousticBarrier.None;
        var mapId = from.Map.MapId;
        var delta = to.Map.Position - from.Map.Position;
        var steps = Math.Max(1, (int) MathF.Ceiling(delta.Length() / LineStep));

        _crossed.Clear();
        if (from.Grid is { } origin)
            _crossed.Add((origin, from.Tile));

        for (var i = 1; i < steps; i++)
        {
            var point = from.Map.Position + delta * (i / (float) steps);
            AcousticTile tile = default;
            (EntityUid Grid, Vector2i Tile) key = default;

            if (_map.TryFindGridAt(mapId, point, out var grid, out var gridComp))
            {
                key = (grid, _map.TileIndicesFor(grid, gridComp, new MapCoordinates(point, mapId)));
                tile = GetTile(key.Grid, key.Tile);
            }

            if (!tile.Open)
            {
                // Open space, or the open ground of a planet.
                var map = _map.TryGetMap(mapId, out var mapUid) ? mapUid : null;
                if (Factor(_atmos.GetTileMixture(null, map, Vector2i.Zero)) <= 0f)
                    return blocked;

                continue;
            }

            if (tile.Fill.IsNone && !tile.HasEdges && tile.Pressure < _minPressure)
                return blocked;

            if (!_crossed.Add(key))
                continue;

            var barrier = tile.Fill;
            // Directional windows count once for the tile they are on, whichever side the line passes.
            if (tile.HasEdges)
            {
                for (var d = 0; d < 4; d++)
                {
                    var edge = tile.GetEdge((AcousticDirection) d);
                    if (edge.IsNone)
                        continue;

                    barrier = barrier.Combine(edge);
                    break;
                }
            }

            total = total.Combine(barrier);
            if (total.Blocks)
                return blocked;
        }

        return total;
    }

    private GridAcoustics GetGrid(EntityUid grid)
    {
        if (!_grids.TryGetValue(grid, out var data))
        {
            data = new GridAcoustics(this, grid);
            _grids[grid] = data;
        }

        return data;
    }

    private AcousticTile GetTile(EntityUid grid, Vector2i indices)
    {
        return GetGrid(grid).Source.GetTile(indices);
    }

    private AcousticTile ReadTile(EntityUid grid, Vector2i indices)
    {
        if (!_gridQuery.TryComp(grid, out var gridComp))
            return AcousticTile.Closed;

        if (!_map.TryGetTileRef(grid, gridComp, indices, out var tileRef) || tileRef.Tile.IsEmpty)
        {
            // On a planet the map is itself the grid, and ground without a tile still has the map's air.
            var mapUid = Transform(grid).MapUid;
            return grid == mapUid
                ? new AcousticTile { Open = true, Pressure = _atmos.GetTileMixture(null, mapUid, indices)?.Pressure ?? 0f }
                : AcousticTile.Closed;
        }

        var tile = new AcousticTile { Open = true };

        foreach (var uid in _map.GetAnchoredEntities(grid, gridComp, indices))
        {
            if (!_airtightQuery.TryComp(uid, out var airtight) || !airtight.AirBlocked)
                continue;

            // Already turned with the entity.
            var directions = airtight.AirBlockedDirection;
            if (directions == AtmosDirection.Invalid)
                continue;

            var barrier = GetBarrier(uid);

            if (directions == AtmosDirection.All)
            {
                tile.Fill = tile.Fill.Combine(barrier);
                continue;
            }

            if ((directions & AtmosDirection.North) != 0)
                tile.SetEdge(AcousticDirection.North, barrier);
            if ((directions & AtmosDirection.East) != 0)
                tile.SetEdge(AcousticDirection.East, barrier);
            if ((directions & AtmosDirection.South) != 0)
                tile.SetEdge(AcousticDirection.South, barrier);
            if ((directions & AtmosDirection.West) != 0)
                tile.SetEdge(AcousticDirection.West, barrier);
        }

        if (tile.Fill.IsNone)
            tile.Pressure = _atmos.GetTileMixture(grid, Transform(grid).MapUid, indices)?.Pressure ?? 0f;

        return tile;
    }

    private AcousticBarrier GetBarrier(EntityUid uid)
    {
        if (_barrierQuery.TryComp(uid, out var barrier))
            return new AcousticBarrier(barrier.Penalty, barrier.Muffle, barrier.Blocks);

        return _defaultPenalty < 0f
            ? new AcousticBarrier(0f, 1f, true)
            : new AcousticBarrier(_defaultPenalty, _defaultMuffle, false);
    }

    private sealed record Place(
        EntityUid Entity,
        EntityUid Outermost,
        MapCoordinates Map,
        EntityUid? Grid,
        Vector2i Tile,
        List<(EntityUid Owner, float Penalty)> Containers,
        Vector2i? AirTile);

    private sealed class SourceField
    {
        public readonly AcousticField Field = new();
        public EntityUid Grid;
        public float MaxDistance;
        public TimeSpan Computed;
        public bool Dirty;
    }

    private sealed class GridAcoustics
    {
        public readonly Dictionary<Vector2i, (AcousticTile Tile, TimeSpan Read)> Tiles = new();
        public readonly TileSource Source;

        public GridAcoustics(VoiceAudibilitySystem system, EntityUid grid)
        {
            Source = new TileSource(system, grid, this);
        }
    }

    private sealed class TileSource(VoiceAudibilitySystem system, EntityUid grid, GridAcoustics data) : IAcousticTileSource
    {
        public AcousticTile GetTile(Vector2i position)
        {
            var now = system._timing.CurTime;
            if (data.Tiles.TryGetValue(position, out var cached) && now - cached.Read < MaxAge)
                return cached.Tile;

            var tile = system.ReadTile(grid, position);
            data.Tiles[position] = (tile, now);
            return tile;
        }
    }
}
