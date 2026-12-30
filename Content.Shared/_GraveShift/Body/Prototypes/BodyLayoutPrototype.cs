// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Robust.Shared.Prototypes;

namespace Content.Shared._GraveShift.Body.Prototypes;

/// <summary>
/// The limbs and organs that a whole body has, and the slot that each of them is in. Official's
/// <see cref="InitialBodyComponent"/> makes a new body and knows nothing about slots. This gives them out, and it tells
/// later what is missing.
/// </summary>
/// <remarks>
/// After a change run Tools/_GraveShift/write_initial_bodies.py, which writes the InitialBody components from these.
/// BodyLayoutListTest compares both with the bodies in the game.
/// </remarks>
[Prototype]
public sealed partial class BodyLayoutPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// The limb that all others hang on.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<OrganCategoryPrototype> Root;

    /// <summary>
    /// Every limb and organ, in the order in which they are made. Same as in official's InitialBody component.
    /// </summary>
    [DataField(required: true)]
    public Dictionary<ProtoId<OrganCategoryPrototype>, EntProtoId> Organs = new();

    /// <summary>
    /// What hangs on or is in each limb: first the limbs, then the organs, each in the order of its slots.
    /// Same as in official's InitialBody component.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<OrganCategoryPrototype>, HashSet<ProtoId<OrganCategoryPrototype>>> Relationships = new();

    /// <summary>
    /// What each limb may hold. A slot is empty if <see cref="Relationships"/> doesn't list its category for that limb.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<OrganCategoryPrototype>, BodyLayoutSlots> Slots = new();

    /// <summary>
    /// How many limbs the whole body has.
    /// </summary>
    public int LimbCount => 1 + Slots.Keys.Sum(limb => GetLimbs(limb).Count());

    /// <summary>
    /// The limbs that hang on this one in a whole body, in the order in which they are made. Slots that stay empty are left out.
    /// </summary>
    public IEnumerable<BodyLayoutContent> GetLimbs(ProtoId<OrganCategoryPrototype> limb)
    {
        if (!Slots.TryGetValue(limb, out var slots) || !Relationships.TryGetValue(limb, out var related))
            yield break;

        // Each category is there only once, so this finds one slot at most.
        foreach (var (category, prototype) in Organs)
        {
            if (!related.Contains(category))
                continue;

            foreach (var (slot, place) in slots.Limbs)
            {
                if (place.Category == category)
                    yield return new BodyLayoutContent(slot, category, prototype);
            }
        }
    }

    /// <summary>
    /// The organs that are in this limb in a whole body, in the order in which they are made. A heart asks whether there is
    /// a brain already, so the order matters. Slots that stay empty are left out.
    /// </summary>
    public IEnumerable<BodyLayoutContent> GetOrgans(ProtoId<OrganCategoryPrototype> limb)
    {
        if (!Slots.TryGetValue(limb, out var slots) || !Relationships.TryGetValue(limb, out var related))
            yield break;

        foreach (var (category, prototype) in Organs)
        {
            if (!related.Contains(category))
                continue;

            foreach (var (slot, content) in slots.Organs)
            {
                if (content == category)
                    yield return new BodyLayoutContent(slot, category, prototype);
            }
        }
    }

    /// <summary>
    /// Whether the whole body has a limb of this kind that is the only one of it, such as a head. Of hands and feet there
    /// are two, a left and a right one, so they don't count.
    /// </summary>
    public bool HasSingleLimb(BodyPartType type)
    {
        // The chest is in the middle and in no slot.
        var name = type.ToString().ToLowerInvariant();
        return type == BodyPartType.Chest || Slots.Keys.Any(limb => GetLimbs(limb).Any(content => content.Slot == name));
    }
}

/// <summary>
/// A limb or organ of a whole body and the name of the slot it is in.
/// </summary>
public readonly record struct BodyLayoutContent(string Slot, ProtoId<OrganCategoryPrototype> Category, EntProtoId Prototype);

/// <summary>
/// The slots of one limb by name, in the order in which the game goes through them.
/// </summary>
[DataDefinition]
public sealed partial class BodyLayoutSlots
{
    [DataField]
    public Dictionary<string, BodyLayoutLimbSlot> Limbs = new();

    [DataField]
    public Dictionary<string, ProtoId<OrganCategoryPrototype>> Organs = new();
}

/// <summary>
/// A place for a limb on another limb.
/// </summary>
[DataDefinition]
public sealed partial class BodyLayoutLimbSlot
{
    [DataField(required: true)]
    public ProtoId<OrganCategoryPrototype> Category;

    [DataField(required: true)]
    public BodyPartType Type;

    [DataField]
    public BodyPartSymmetry Side = BodyPartSymmetry.None;
}
