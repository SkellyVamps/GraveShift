// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Shared._GraveShift.Humanoid;

/// <summary>
/// The looks of a character in the old form: hair and beard on their own, every other marking in one list.
/// </summary>
/// <remarks>
/// Official's form is in <see cref="HumanoidCharacterAppearance"/>. Old characters and files must stay readable.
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
/// How many markings of each kind there could be, and the ones that are added if there are fewer. See
/// <see cref="OldMarkingLimitsPrototype"/>.
/// </summary>
public sealed record OldLimits(Dictionary<MarkingCategories, int> Limits, Dictionary<MarkingCategories, List<ProtoId<MarkingPrototype>>> Defaults);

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

    /// <summary>A colour that the game couldn't read before. If it's no name of a colour either, something else stands in its place.</summary>
    BrokenColor,

    /// <summary>There is no such marking.</summary>
    UnknownMarking,

    /// <summary>The hair is no hair, or the beard no beard.</summary>
    WrongStyle,
}
