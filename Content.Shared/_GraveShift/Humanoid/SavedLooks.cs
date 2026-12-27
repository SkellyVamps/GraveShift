// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Shared._GraveShift.Humanoid;

/// <summary>
/// The looks of a character in the old form: hair and beard on their own, every other marking in one list.
/// </summary>
/// <remarks>
/// The same as today's <see cref="HumanoidCharacterAppearance"/>. It has a type of its own because that class gets official's
/// form in stage 8 of the body system, and old characters and files must still be readable then.
/// </remarks>
public sealed record OldLooks(
    string Hair,
    Color HairColor,
    string Beard,
    Color BeardColor,
    Color Eyes,
    Color Skin,
    List<Marking> Markings);

/// <summary>
/// The looks of a character in official's form: organ, layer, markings.
/// </summary>
/// <remarks>
/// Has what official's HumanoidCharacterAppearance has. In stage 8 of the body system that class takes its place.
/// </remarks>
public sealed record OrganLooks(
    Color EyeColor,
    Color SkinColor,
    Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> Markings);

/// <summary>
/// Something in saved looks that could not be taken over as it is.
/// </summary>
/// <param name="Kind">What is wrong.</param>
/// <param name="Text">What was saved.</param>
public readonly record struct LooksFault(LooksFaultKind Kind, string Text)
{
    public override string ToString() => $"{Kind}: {Text}";
}

public enum LooksFaultKind : byte
{
    /// <summary>The list of markings isn't a list.</summary>
    BrokenList,

    /// <summary>The text of a marking can't be read.</summary>
    BrokenMarking,

    /// <summary>A colour that today's game can't read. If it's no name of a colour either, something else stands in its place.</summary>
    BrokenColor,

    /// <summary>There is no such marking.</summary>
    UnknownMarking,

    /// <summary>No organ of the species has the layer of the marking.</summary>
    NoOrgan,

    /// <summary>The hair is no hair, or the beard no beard.</summary>
    WrongStyle,
}
