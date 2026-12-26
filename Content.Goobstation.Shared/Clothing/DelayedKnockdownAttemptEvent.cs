// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Inventory;

namespace Content.Goobstation.Shared.Clothing;

public sealed class DelayedKnockdownAttemptEvent : EntityEventArgs, ICancellableEvent, IInventoryRelayEvent
{
    /// <inheritdoc/>
    public bool Cancelled { get; set; }

    /// <inheritdoc/>
    public void Cancel() => Cancelled = true;

    public SlotFlags TargetSlots => SlotFlags.OUTERCLOTHING;

    public float DelayDelta = 0f;

    public float KnockdownTimeDelta = 0f;
}
