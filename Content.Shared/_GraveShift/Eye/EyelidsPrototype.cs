// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Eye.Blinking;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._GraveShift.Eye;

/// <summary>
/// Eyelids for one picture of eyes. Characters whose eyes have no eyelids keep them open.
/// </summary>
[Prototype]
public sealed partial class EyelidsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// The eyes that these eyelids cover completely, seen from every side.
    /// </summary>
    [DataField(required: true)]
    public SpriteSpecifier.Rsi Eyes = default!;

    /// <summary>
    /// The file with the eyelids. Their names start with <see cref="EyeBlinkingComponent.StatePrefix"/>.
    /// </summary>
    [DataField(required: true)]
    public ResPath Eyelids;

    /// <summary>
    /// Species with these eyes on whose head the eyelids look wrong.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<SpeciesPrototype>> NotOn = new();

    /// <summary>
    /// How bright the eyelids are compared with the skin, for species with a darker head than usual. The others have
    /// <see cref="EyeBlinkingComponent.BlinkSkinColorMultiplier"/>.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<SpeciesPrototype>, float> Brightness = new();

    /// <summary>
    /// Markings that lie over the eyes and cover the eyelids too, such as eye patches and fringes.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<MarkingPrototype>> CoveredBy = new();

    /// <summary>
    /// Markings that paint the face around the eyes in another colour, with the name of the picture whose colour the eyelids take.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<MarkingPrototype>, string> ColorFrom = new();

    /// <summary>
    /// Markings that change the eyes so much that the eyelids don't fit any more.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<MarkingPrototype>> NotWith = new();
}
