namespace Content.Shared.Kitchen;

/// <summary>
/// Raised on an entity when it is inside a microwave and it starts cooking.
/// </summary>
public sealed class BeingMicrowavedEvent(EntityUid microwave, EntityUid? user) : EntityEventArgs, IHandleableEvent
{
    /// <inheritdoc/>
    public bool Handled { get; set; }

    public EntityUid Microwave = microwave;
    public EntityUid? User = user;
}
