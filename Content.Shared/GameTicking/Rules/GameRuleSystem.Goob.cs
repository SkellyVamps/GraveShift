// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using Content.Shared.Station.Components;
using Content.Shared.Station.Systems;
using Robust.Shared.Map;

namespace Content.Shared.GameTicking.Rules;

// Goobstation - the old server GameRuleSystem<T> station helpers.
// Official moved them onto StationSystem when GameRuleSystem went to Shared (#45834);
// Goob rules still call them with EntityUid based signatures, so they forward to StationSystem here.
public abstract partial class GameRuleSystem<T> where T : IComponent
{
    [Dependency] private StationSystem _goobStation = default!;

    /// <summary>
    ///     Utility function for finding a random event-eligible station entity
    /// </summary>
    protected bool TryGetRandomStation([NotNullWhen(true)] out EntityUid? station, Func<EntityUid, bool>? filter = null)
    {
        station = null;

#pragma warning disable CS0618 // non-generic version is the event-eligible lookup the old helper did
        if (!_goobStation.TryGetRandomStation(out Entity<StationDataComponent>? found, filter))
            return false;
#pragma warning restore CS0618

        station = found.Value.Owner;
        return true;
    }

    protected bool TryFindRandomTile(out Vector2i tile,
        [NotNullWhen(true)] out EntityUid? targetStation,
        out EntityUid targetGrid,
        out EntityCoordinates targetCoords)
    {
        tile = default;
        targetStation = null;
        targetGrid = EntityUid.Invalid;
        targetCoords = EntityCoordinates.Invalid;

        if (!TryGetRandomStation(out targetStation))
            return false;

        return TryFindRandomTileOnStation((targetStation.Value, Comp<StationDataComponent>(targetStation.Value)),
            out tile,
            out targetGrid,
            out targetCoords);
    }

    /// <summary>
    ///     Picks a random tile on the main grid of the station, see ServerStationSystem.TryFindRandomTileOnStation.
    /// </summary>
    protected bool TryFindRandomTileOnStation(Entity<StationDataComponent> station,
        out Vector2i tile,
        out EntityUid targetGrid,
        out EntityCoordinates targetCoords)
    {
        targetGrid = EntityUid.Invalid;

        if (!_goobStation.TryFindRandomTileOnStation(station, out tile, out var grid, out targetCoords))
            return false;

        targetGrid = grid.Value.Owner;
        return true;
    }
}
