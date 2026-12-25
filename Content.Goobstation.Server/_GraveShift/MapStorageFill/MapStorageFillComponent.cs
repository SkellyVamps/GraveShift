// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Containers;
using Content.Shared.Storage;

namespace Content.Goobstation.Server._GraveShift.MapStorageFill;

/// <summary>
/// Reads the "StorageFill" entries that older map files still hold for single, hand-edited containers.
/// It exists only for map files: prototypes use <see cref="EntityTableContainerFillComponent"/>.
/// </summary>
/// <remarks>
/// Can be removed once Barratry and the wizard den map have been saved without it.
/// </remarks>
[RegisterComponent, ComponentProtoName("StorageFill"), Access(typeof(MapStorageFillSystem))]
public sealed partial class MapStorageFillComponent : Component
{
    /// <summary>
    /// The items the mapper gave this container, on top of what its prototype holds.
    /// </summary>
    [DataField]
    public List<EntitySpawnEntry> Contents = new();
}
