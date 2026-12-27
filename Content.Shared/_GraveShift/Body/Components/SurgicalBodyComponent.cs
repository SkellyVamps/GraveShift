// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Shitmed.Body;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared._GraveShift.Body.Components;

/// <summary>
/// What Goob's limbs, wounds and surgery need to know about a body. These fields were part of
/// <see cref="BodyComponent"/>, which is to be replaced by official's.
/// </summary>
/// <remarks>
/// Everything with a body has this too. Prototypes must name both, see BodyComponentsTest. If a body is added in
/// another way, <see cref="SharedBodySystem"/> adds this.
/// </remarks>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedBodySystem))]
public sealed partial class SurgicalBodyComponent : Component
{
    [DataField, AutoNetworkedField]
    public SoundSpecifier GibSound = new SoundCollectionSpecifier("gib");

    /// <summary>
    /// The amount of legs required to move at full speed.
    /// If 0, then legs do not impact speed.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int RequiredLegs;

    [ViewVariables]
    [DataField, AutoNetworkedField]
    public HashSet<EntityUid> LegEntities = new();

    // WD EDIT START
    /// <summary>
    /// Whether thermal vision shows it.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool ThermalVisibility = true;
    // WD EDIT END

    // Shitmed Change
    /// <summary>
    /// Whether it has limbs with wounds of their own, or takes damage as a whole.
    /// </summary>
    [DataField]
    public BodyType BodyType = BodyType.Complex;

    // Goobstation
    /// <summary>
    /// When its wounds heal by themselves the next time.
    /// </summary>
    [ViewVariables, AutoNetworkedField, Access(Other = AccessPermissions.ReadWrite)]
    public TimeSpan HealAt;
}
