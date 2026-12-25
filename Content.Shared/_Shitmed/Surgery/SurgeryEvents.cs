namespace Content.Shared._Shitmed.Surgery;

public sealed class SurgerySanitizationEvent : EntityEventArgs, IHandleableEvent
{
    /// <inheritdoc/>
    public bool Handled { get; set; }
}

public sealed class SurgeryPainEvent : EntityEventArgs, ICancellableEvent
{
    /// <inheritdoc/>
    public bool Cancelled { get; set; }

    /// <inheritdoc/>
    public void Cancel() => Cancelled = true;
}

public sealed class SurgeryIgnorePreviousStepsEvent : EntityEventArgs, IHandleableEvent
{
    /// <inheritdoc/>
    public bool Handled { get; set; }
}
