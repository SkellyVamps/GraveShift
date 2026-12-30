// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Decals;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared.FloorCleaner;

[Serializable, NetSerializable]
public sealed partial class FloorCleanerDoAfterEvent : DoAfterEvent
{
    [DataField(required: true)]
    public List<NetEntity> Entities = default!;

    [DataField]
    public HashSet<(DecalIndex Index, Decal Decal)> Decals = default!;

    public FloorCleanerDoAfterEvent(List<NetEntity> entities, HashSet<(DecalIndex Index, Decal Decal)> decals)
    {
        Entities = entities;
        Decals = decals;
    }

    public override DoAfterEvent Clone() => this;
}
