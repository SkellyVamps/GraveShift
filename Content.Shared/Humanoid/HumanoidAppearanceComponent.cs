// SPDX-License-Identifier: MIT

using Content.Goobstation.Common.Barks; // Goob Station - Barks
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared.Humanoid;

// GraveShift start - species, sex, gender, age and voice are in HumanoidProfileComponent, colours, pictures and markings on the organs
// (VisualOrganComponent, VisualOrganMarkingsComponent), and what clothes hide in HideableHumanoidLayersComponent.
// Everybody reads and changes them with the functions of SharedHumanoidAppearanceSystem.
// GraveShift end
[NetworkedComponent, RegisterComponent, AutoGenerateComponentState(true)]
public sealed partial class HumanoidAppearanceComponent : Component
{
    [DataField, AutoNetworkedField]
    public HashSet<HumanoidVisualLayers> PermanentlyHidden = new();

    [DataField] // Goob Station - Barks
    public ProtoId<BarkPrototype> BarkVoice { get; set; } = SharedHumanoidAppearanceSystem.DefaultBarkVoice; // Goob Station - Barks

    /// <summary>
    ///     Any custom base layers this humanoid might have. See:
    ///     limb transplants (potentially), robotic arms, etc.
    ///     Stored on the server, this is merged in the client into
    ///     all layer settings.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Dictionary<HumanoidVisualLayers, CustomBaseLayerInfo> CustomBaseLayers = new();

    /// <summary>
    ///     The initial profile and base layers to apply to this humanoid.
    /// </summary>
    [DataField]
    public ProtoId<HumanoidProfilePrototype>? Initial { get; private set; }

    /// <summary>
    ///     Shitmed Change: Whether the character's own looks were loaded. Limbs don't copy the looks before that.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool ProfileLoaded;

    // begin Goobstation: port EE height/width sliders

    /// <summary>
    ///     The height of this humanoid.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float Height = 1f;

    /// <summary>
    ///     The width of this humanoid.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float Width = 1f;

    /// <summary>
    ///     GraveShift - How much each part of the hitbox was multiplied for height and width so far, on the server only.
    /// </summary>
    [ViewVariables]
    public Dictionary<string, float> HitboxFactors = new();

    // end Goobstation: port EE height/width sliders
}

[DataDefinition]
[Serializable, NetSerializable]
public readonly partial struct CustomBaseLayerInfo
{
    public CustomBaseLayerInfo(string? id, Color? color = null, string? shader = null) // Goobstation edit
    {
        DebugTools.Assert(id == null || IoCManager.Resolve<IPrototypeManager>().HasIndex<HumanoidSpeciesSpriteLayer>(id));
        Id = id;
        Color = color;
        Shader = shader; // Goobtation
    }

    /// <summary>
    ///     ID of this custom base layer. Must be a <see cref="HumanoidSpeciesSpriteLayer"/>.
    /// </summary>
    [DataField]
    public ProtoId<HumanoidSpeciesSpriteLayer>? Id { get; init; }

    /// <summary>
    ///     Color of this custom base layer. Null implies skin colour if the corresponding <see cref="HumanoidSpeciesSpriteLayer"/> is set to match skin.
    /// </summary>
    [DataField]
    public Color? Color { get; init; }

    // Goobstation
    [DataField]
    public string? Shader { get; init; }
}
