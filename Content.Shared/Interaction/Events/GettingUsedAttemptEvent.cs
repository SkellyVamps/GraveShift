// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared.Interaction.Events;

/// <summary>
/// Event raised on an item when attempting to use it in your hands. Cancelling it stops the interaction.
/// </summary>
/// <param name="user">The user of said item</param>
public sealed class GettingUsedAttemptEvent(EntityUid user) : EntityEventArgs, ICancellableEvent
{
    /// <inheritdoc/>
    public bool Cancelled { get; set; }

    /// <inheritdoc/>
    public void Cancel() => Cancelled = true;

    public EntityUid User = user;
}
