// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Shared._GraveShift.Humanoid;

/// <summary>
/// How many markings of each kind a species could have before the limits counted by layer. Only <see cref="LooksConverter"/> uses it,
/// so that characters from that time keep what they wore. Windows go by the limits of the <see cref="MarkingsGroupPrototype"/>.
/// </summary>
/// <remarks>
/// A new species needs none. Don't change the numbers: a lower one takes markings from saved characters.
/// </remarks>
[Prototype]
public sealed partial class OldMarkingLimitsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// A kind that isn't in it had no limit.
    /// </summary>
    [DataField(required: true)]
    public Dictionary<MarkingCategories, int> Limits = new();

    /// <summary>
    /// The kinds that the old window never left empty. The game doesn't use it any more, only the recorded lists of the tests show it.
    /// </summary>
    [DataField]
    public HashSet<MarkingCategories> Required = new();

    /// <summary>
    /// The markings that the species never goes without. They count as the kind they stand under, which isn't always their own: any
    /// marking of the kind Arms takes the place of the first scales of a Vox.
    /// </summary>
    [DataField]
    public Dictionary<MarkingCategories, List<ProtoId<MarkingPrototype>>> Defaults = new();
}
