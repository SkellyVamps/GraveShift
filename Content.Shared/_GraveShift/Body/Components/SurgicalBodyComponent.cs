// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._GraveShift.Body.Prototypes;
using Content.Shared._Shitmed.Body;
using Content.Shared.Body;
using Content.Shared.Body.Systems;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._GraveShift.Body.Components;

/// <summary>
/// What Goob's limbs, wounds and surgery need to know about a body, next to official's <see cref="BodyComponent"/>.
/// </summary>
/// <remarks>
/// Everything with a body has this too. Prototypes must name both, see BodyComponentsTest. If a body is added in
/// another way, <see cref="SharedBodySystem"/> adds this.
/// </remarks>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedBodySystem))]
public sealed partial class SurgicalBodyComponent : Component
{
    /// <summary>
    /// Names the slots of its limbs, and what belongs into them.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<BodyLayoutPrototype>? Layout;

    /// <summary>
    /// The limb that all others hang on.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? RootPart;

    /// <summary>
    /// False while official's system still puts a new body together.
    /// </summary>
    [DataField]
    public bool Ready;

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
