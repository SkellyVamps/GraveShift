using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Weapons.Melee;

namespace Content.Shared._Shitmed.Weapons.Melee.Events;

public sealed class AttemptHandsMeleeEvent(BodyPartSymmetry? targetBodyPartSymmetry = null) : EntityEventArgs, ICancellableEvent, IBodyPartRelayEvent, IBoneRelayEvent
{
    /// <inheritdoc/>
    public bool Cancelled { get; set; }

    /// <inheritdoc/>
    public void Cancel() => Cancelled = true;

    public BodyPartType TargetBodyPart => BodyPartType.Hand;
    public BodyPartSymmetry? TargetBodyPartSymmetry => targetBodyPartSymmetry;

    public bool RaiseOnParent => true;

    public bool Handled { get; set; }

}
