// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Goobstation.Common.Footprints;

[Serializable, NetSerializable]
public sealed class FootprintChangedEvent(NetEntity entity) : EntityEventArgs
{
    public NetEntity Entity = entity;
}

/// <summary>
/// Raised on an entity just before it attempts to leave a footprint or interact with a puddle for footprints.
/// </summary>
// Slasher
[ByRefEvent]
public sealed class FootprintLeaveAttemptEvent(EntityUid uid) : EntityEventArgs, ICancellableEvent
{
    /// <inheritdoc/>
    public bool Cancelled { get; set; }

    /// <inheritdoc/>
    public void Cancel() => Cancelled = true;

    public EntityUid Uid { get; } = uid;
}
