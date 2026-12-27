// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Shared.Body.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._GraveShift.Body.Prototypes;

/// <summary>
/// The limbs and organs of a body, written the way official's bodies are. Nothing uses it yet: it takes over from the
/// <see cref="BodyPrototype"/> with the same ID when bodies are stored official's way. See Docs/Designs/body-system-port.md.
/// </summary>
/// <remarks>
/// Written by Tools/_GraveShift/write_body_layouts.py. BodyLayoutListTest compares it with the bodies in the game.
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
    /// Organs that come with official's way of storing bodies, by the limb they will be in. Today's bodies don't have them.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<ProtoId<OrganCategoryPrototype>, EntProtoId>> LaterOrgans = new();
}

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
