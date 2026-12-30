// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Goobstation.Server._GraveShift.MapStorageFill;

/// <summary>
/// Puts the items listed in <see cref="MapStorageFillComponent"/> in their container when the map starts.
/// </summary>
public sealed partial class MapStorageFillSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedContainerSystem _container = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MapStorageFillComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<MapStorageFillComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Contents.Count == 0)
            return;

        var containerId = HasComp<StorageComponent>(ent)
            ? StorageComponent.ContainerId
            : SharedEntityStorageSystem.ContainerName;

        if (!_container.TryGetContainer(ent, containerId, out var container))
        {
            Log.Error($"{ToPrettyString(ent)} has mapped contents but no {containerId} container.");
            return;
        }

        var coordinates = new EntityCoordinates(ent, default);
        foreach (var item in EntitySpawnCollection.GetSpawns(ent.Comp.Contents, _random))
        {
            var spawned = SpawnAttachedTo(item, coordinates);
            if (_container.Insert(spawned, container))
                continue;

            Log.Error($"Mapped item {ToPrettyString(spawned)} does not fit in {ToPrettyString(ent)}.");
            Del(spawned);
        }
    }
}
