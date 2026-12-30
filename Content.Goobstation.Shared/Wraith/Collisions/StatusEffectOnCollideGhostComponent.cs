using Content.Goobstation.Common._GraveShift.StatusEffects;
using Content.Shared.Whitelist;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared.Wraith.Collisions;

[RegisterComponent, NetworkedComponent]
public sealed partial class StatusEffectOnCollideGhostComponent : Component
{
    [DataField]
    public EntProtoId StatusEffect = TimedStatusEffects.Corporeal; // GraveShift

    [DataField]
    public EntityWhitelist? Whitelist;

    [DataField]
    public TimeSpan Duration;

    [DataField]
    public bool Refresh = true;

    [ViewVariables]
    public string FixtureId = "statusEffectCollision";
}

/// <summary>
/// Raised on the entity that collided with the object
/// </summary>
[ByRefEvent]
public record struct StatusEffectOnCollideEvent(TimeSpan EffectTimespan);
