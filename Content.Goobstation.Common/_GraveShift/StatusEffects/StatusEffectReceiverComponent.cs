// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Common._GraveShift.StatusEffects;

/// <summary>
/// Marks an entity (nearly always a mob) that the timed effects based on <c>GraveShiftStatusEffectBase</c> can affect.
/// Several spells, shockwaves and thrown items also use it to tell a creature from an object.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class StatusEffectReceiverComponent : Component
{
    /// <summary>
    /// Effects with <see cref="AllowListStatusEffectComponent"/> that this entity can get. It is immune to the others.
    /// </summary>
    /// <remarks>
    /// Also holds <c>StatusEffectKnockdown</c> on mobs without hands that can still be shoved over.
    /// </remarks>
    [DataField, AutoNetworkedField]
    public List<EntProtoId> Allowed = new();
}
