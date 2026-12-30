// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Common._GraveShift.StatusEffects;

/// <summary>
/// A status effect that gives its target components for as long as it lasts.
/// A component the target already had is left as it is, and stays when the effect ends.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TimedComponentsStatusEffectComponent : Component
{
    /// <summary>
    /// The components to give.
    /// </summary>
    [DataField]
    public ComponentRegistry Components = new();

    /// <summary>
    /// Names of the components this effect itself added, and so takes away when it ends.
    /// Cloning skips these, so that a timed effect does not become permanent on the clone.
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<string> Granted = new();

    /// <summary>
    /// When the alert's cooldown began, kept while time is added to the effect.
    /// </summary>
    [ViewVariables]
    public TimeSpan? AlertStart;
}

/// <summary>
/// Raised on the target after an effect with <see cref="TimedComponentsStatusEffectComponent"/> has ended.
/// Its components and its alert are gone by then.
/// </summary>
[ByRefEvent]
public readonly record struct TimedStatusEffectEndedEvent(EntProtoId Effect);

/// <summary>
/// Raised on an effect with <see cref="TimedComponentsStatusEffectComponent"/> when it is applied to a target that
/// already has it, before its time changes. Also raised when the time will stay the same.
/// </summary>
/// <param name="Target">The entity the effect is attached to.</param>
/// <param name="Adding">Whether the new time is added to the time left, rather than replacing it.</param>
[ByRefEvent]
public readonly record struct TimedStatusEffectReappliedEvent(EntityUid Target, bool Adding);
