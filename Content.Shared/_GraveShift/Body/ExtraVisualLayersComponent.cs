// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Humanoid;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._GraveShift.Body;

/// <summary>
/// More pictures that a limb gives to the body, each on a layer of its own. Official's VisualOrgan has only one. For
/// example the tail of a monkey's torso, or the eyes on the head of a species without an eyes organ.
/// </summary>
/// <remarks>
/// The colours come from the profile of the VisualOrgan on the same limb. Never change a picture in here in place: on the
/// client the last state from the server holds the same objects.
/// </remarks>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class ExtraVisualLayersComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public Dictionary<HumanoidVisualLayers, ExtraLayer> Layers = new();
}

/// <summary>
/// One picture of <see cref="ExtraVisualLayersComponent"/>.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class ExtraLayer
{
    /// <summary>
    /// The picture, written like the data of a VisualOrgan. A colour in here counts only if neither the skin nor the eyes
    /// give one.
    /// </summary>
    [DataField(required: true)]
    public PrototypeLayerData Data = new();

    /// <summary>
    /// Whether it has the colour of the skin.
    /// </summary>
    [DataField]
    public bool MatchSkin = true;

    /// <summary>
    /// Whether it has the colour of the eyes. Goes before <see cref="MatchSkin"/>.
    /// </summary>
    [DataField]
    public bool UseEyeColor;
}
