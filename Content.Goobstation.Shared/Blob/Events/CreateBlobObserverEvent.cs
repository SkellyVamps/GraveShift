// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared.Blob.Events;

[Serializable, NetSerializable]
public sealed partial class CreateBlobObserverEvent : EntityEventArgs, ICancellableEvent
{
    /// <inheritdoc/>
    public bool Cancelled { get; set; }

    /// <inheritdoc/>
    public void Cancel() => Cancelled = true;

    public NetUserId UserId { get; private set; }

    public CreateBlobObserverEvent(NetUserId userId)
    {
        UserId = userId;
    }
}
