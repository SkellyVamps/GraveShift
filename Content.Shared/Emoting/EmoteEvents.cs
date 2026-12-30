namespace Content.Shared.Emoting;

public sealed class EmoteAttemptEvent(EntityUid uid) : EntityEventArgs, ICancellableEvent
{
    /// <inheritdoc/>
    public bool Cancelled { get; set; }

    /// <inheritdoc/>
    public void Cancel() => Cancelled = true;

    public EntityUid Uid { get; } = uid;
}
