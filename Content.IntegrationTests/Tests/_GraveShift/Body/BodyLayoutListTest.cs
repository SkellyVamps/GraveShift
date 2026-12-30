// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._GraveShift.Body.Components;
using Content.Shared._GraveShift.Body.Prototypes;
using Content.Shared.Body;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// Compares the layouts, which name all limbs and organs with their slots, with the bodies that are made from them.
/// </summary>
/// <remarks>If it fails after a change to a layout, run Tools/_GraveShift/write_initial_bodies.py.</remarks>
[TestOf(typeof(BodyLayoutPrototype))]
public sealed class BodyLayoutListTest : GameTest
{
    private const string Dummy = "BodyLayoutListTestDummy";

    [TestPrototypes]
    private const string Prototypes = $"""
        - type: entity
          id: {Dummy}
          components:
          - type: ContainerContainer
          - type: Hands
        """;

    [SidedDependency(Side.Server)] private readonly SharedBodySystem _body = default!;
    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private readonly ISerializationManager _serialization = default!;

    [Test]
    [Description("Limbs, organs, parents, slots with their order, kind and side, hands, and the order in which everything is made.")]
    public async Task EveryListIsLikeTheBody()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            var layouts = SProtoMan.EnumeratePrototypes<BodyLayoutPrototype>().ToList();
            Assert.That(layouts, Is.Not.Empty);
            foreach (var layout in layouts)
            {
                var uid = SEntMan.SpawnAtPosition(Dummy, map.GridCoords, BodyOnly(layout));
                Assert.That(DescribeList(layout), Is.EqualTo(DescribeBody(uid)), $"The list of {layout.ID} differs from the body.");
                SEntMan.DeleteEntity(uid);
            }
        }));
    }

    [Test]
    [Description("Official's component makes the limbs and organs of a mob, and our layout gives them their slots. Both have to list the same.")]
    public async Task EveryMobIsMadeFromItsLayout()
    {
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            var checkedMobs = 0;
            foreach (var mob in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                var hasBody = mob.TryComp<SurgicalBodyComponent>(out var body, SEntMan.ComponentFactory);
                var hasList = mob.TryComp<InitialBodyComponent>(out var list, SEntMan.ComponentFactory);
                if (!hasBody || body!.Layout is not { } layoutId)
                {
                    Assert.That(!hasList || list!.Organs.Count == 0 || !hasBody, $"{mob.ID} has limbs and organs, but no layout.");
                    continue;
                }

                checkedMobs++;
                var layout = SProtoMan.Index(layoutId);
                Assert.That(hasList, $"{mob.ID} has a layout, but no limbs and organs.");
                if (!hasList)
                    continue;

                Assert.That(list!.Organs.Select(o => (o.Key, o.Value.Id)), Is.EqualTo(layout.Organs.Select(o => (o.Key, o.Value.Id))), $"{mob.ID}: limbs and organs");
                var relationships = list.Relationships ?? [];
                Assert.That(relationships.Keys, Is.EquivalentTo(layout.Relationships.Keys), $"{mob.ID}: relationships");
                foreach (var (limb, children) in relationships)
                {
                    Assert.That(children, Is.EquivalentTo(layout.Relationships.GetValueOrDefault(limb) ?? []), $"{mob.ID}: what hangs on {limb}");
                }
            }

            Assert.That(checkedMobs, Is.GreaterThan(0));
        }));
    }

    [Test]
    [Description("Checks what only the lists say, so that they can be used as they are.")]
    public async Task ListsAreConsistent()
    {
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var layout in SProtoMan.EnumeratePrototypes<BodyLayoutPrototype>())
            {
                var related = layout.Relationships.Values.SelectMany(c => c).Append(layout.Root).ToList();
                Assert.That(related, Is.EquivalentTo(layout.Organs.Keys), $"{layout.ID}: everything but the root hangs on one limb.");
                Assert.That(layout.Organs.Keys.First(), Is.EqualTo(layout.Root), layout.ID);

                foreach (var (limb, children) in layout.Relationships)
                {
                    Assert.That(layout.Slots, Does.ContainKey(limb), layout.ID);
                    var slots = layout.Slots[limb];
                    var held = slots.Limbs.Values.Select(s => s.Category).Concat(slots.Organs.Values).Where(children.Contains);
                    Assert.That(held, Is.EqualTo(children), $"{layout.ID}: what {limb} holds is in the order of its slots.");
                }

                // Without this, two kinds that are swapped in the whole list would go unnoticed.
                Assert.That(SProtoMan.Index(layout.Organs[layout.Root]).TryComp<BodyPartComponent>(out var root, SEntMan.ComponentFactory), layout.ID);
                Assert.That(Kind(layout.Root), Is.EqualTo(LimbCategory(root!.PartType, root.Symmetry)), layout.ID);
                foreach (var (limb, slots) in layout.Slots)
                {
                    Assert.That(layout.Organs, Does.ContainKey(limb), layout.ID);
                    foreach (var (name, slot) in slots.Limbs)
                    {
                        Assert.That(Kind(slot.Category), Is.EqualTo(LimbCategory(slot.Type, slot.Side)), $"{layout.ID}: {limb}, {name}");
                    }

                    foreach (var (name, category) in slots.Organs)
                    {
                        Assert.That(Kind(category), Is.EqualTo(Kind(OrganCategory(name))), $"{layout.ID}: {limb}, {name}");
                    }
                }
            }
        }));
    }

    [Test]
    [Description("If this fails, add the category to _GraveShift/Body/organ_categories.yml.")]
    public async Task EveryOrganSlotHasACategory()
    {
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var (prototype, organ) in Pair.GetPrototypesWithComponent<SurgicalOrganComponent>())
            {
                if (organ.SlotId == "")
                    continue;

                var category = OrganCategory(organ.SlotId);
                Assert.That(SProtoMan.HasIndex<OrganCategoryPrototype>(category), $"{prototype.ID} goes into \"{organ.SlotId}\", but there is no {category}.");
            }
        }));
    }

    /// <summary>
    /// The category without the number that repeated limbs and organs have.
    /// </summary>
    private static string Kind(ProtoId<OrganCategoryPrototype> category)
    {
        return category.Id.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
    }

    private static string OrganCategory(string slot)
    {
        return string.Concat(slot.Split('_').Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
    }

    private static string LimbCategory(BodyPartType type, BodyPartSymmetry side)
    {
        return (type, side) switch
        {
            (BodyPartType.Chest, _) => "Torso",
            (BodyPartType.Foot, BodyPartSymmetry.None) => "Feet",
            (BodyPartType.Arm or BodyPartType.Hand or BodyPartType.Leg, BodyPartSymmetry.None) => $"{type}s",
            (_, BodyPartSymmetry.None) => $"{type}",
            _ => $"{type}{side}",
        };
    }

    /// <summary>
    /// The components that give the dummy a body.
    /// </summary>
    private ComponentRegistry BodyOnly(BodyLayoutPrototype layout)
    {
        var organs = new MappingDataNode();
        foreach (var (category, organ) in layout.Organs)
        {
            organs.Add(category, organ.Id);
        }

        var relationships = new MappingDataNode();
        foreach (var (category, children) in layout.Relationships)
        {
            relationships.Add(category, new SequenceDataNode(children.Select(child => child.Id).ToArray()));
        }

        var node = new SequenceDataNode(
            new MappingDataNode { { "type", "SurgicalBody" }, { "layout", layout.ID } },
            new MappingDataNode { { "type", "Body" } },
            new MappingDataNode { { "type", "InitialBody" }, { "organs", organs }, { "relationships", relationships } });
        return _serialization.Read<ComponentRegistry>(node, notNullableOverride: true);
    }

    private string DescribeBody(EntityUid body)
    {
        var text = new StringBuilder();
        var limbs = _body.GetBodyChildren(body).ToList();
        var made = new List<EntityUid>();
        foreach (var (limb, comp) in limbs)
        {
            made.Add(limb);
            text.Append($"{Prototype(limb)}, {comp.PartType}, {comp.Symmetry}\n");

            foreach (var slot in BodyLayoutAccess.LimbSlots(comp))
            {
                var inside = limbs
                    .Where(l => _body.GetParentPartAndSlotOrNull(l.Id) is { } place && place.Parent == limb && place.Slot == slot.Id)
                    .ToList();
                // Many slots don't say their side today, but their name does.
                var side = slot.Id.StartsWith("left ") ? BodyPartSymmetry.Left
                    : slot.Id.StartsWith("right ") ? BodyPartSymmetry.Right
                    : BodyPartSymmetry.None;
                Assert.That(slot.Symmetry, Is.EqualTo(side).Or.EqualTo(BodyPartSymmetry.None), $"{Prototype(limb)}, {slot.Id}");
                text.Append($"  limb slot {slot.Id}, {slot.Type}, {side}: {string.Join(", ", inside.Select(l => Prototype(l.Id)))}\n");
            }

            foreach (var (slot, organ) in BodyLayoutAccess.OrganSlots(SEntMan, limb))
            {
                text.Append($"  organ slot {slot}: {(organ is { } uid ? Prototype(uid) : "")}\n");
                if (organ != null)
                    made.Add(organ.Value);
            }
        }

        text.Append("order: ").AppendJoin(", ", made.Order().Select(Prototype)).Append('\n');
        text.Append("hands: ").AppendJoin(", ", _hands.EnumerateHands(body)
            .Select(h => $"{BodyLayoutAccess.HandName(h)} {(_hands.TryGetHand(body, h, out var hand) ? hand.Value.Location : null)}"));
        return text.ToString();
    }

    private string DescribeList(BodyLayoutPrototype layout)
    {
        var text = new StringBuilder();
        var hands = new Dictionary<ProtoId<OrganCategoryPrototype>, string>();
        DescribeLimb(layout.Root);
        text.Append("order: ").AppendJoin(", ", layout.Organs.Values).Append('\n');
        text.Append("hands: ").AppendJoin(", ", layout.Organs.Keys.Where(hands.ContainsKey).Select(c => hands[c]));
        return text.ToString();

        void DescribeLimb(ProtoId<OrganCategoryPrototype> limb)
        {
            var part = SProtoMan.Index(layout.Organs[limb]).Components.TryGetComponent("BodyPart", out var comp) ? (BodyPartComponent) comp : null;
            Assert.That(part, Is.Not.Null, $"{layout.ID}: {limb} is no limb.");
            text.Append($"{layout.Organs[limb]}, {part!.PartType}, {part.Symmetry}\n");

            var children = layout.Relationships.GetValueOrDefault(limb) ?? [];
            var slots = layout.Slots.GetValueOrDefault(limb) ?? new BodyLayoutSlots();
            foreach (var (name, slot) in slots.Limbs)
            {
                text.Append($"  limb slot {name}, {slot.Type}, {slot.Side}: {Held(slot.Category)}\n");
                if (slot.Type == BodyPartType.Hand && children.Contains(slot.Category))
                    hands[slot.Category] = $"{name} {Location(slot.Side)}";
            }

            foreach (var (name, category) in slots.Organs)
            {
                text.Append($"  organ slot {name}: {Held(category)}\n");
            }

            foreach (var slot in slots.Limbs.Values.Where(s => children.Contains(s.Category)))
            {
                DescribeLimb(slot.Category);
            }

            string Held(ProtoId<OrganCategoryPrototype> category)
            {
                return children.Contains(category) ? layout.Organs[category] : "";
            }
        }
    }

    private static HandLocation Location(BodyPartSymmetry side)
    {
        return side switch
        {
            BodyPartSymmetry.Left => HandLocation.Left,
            BodyPartSymmetry.Right => HandLocation.Right,
            _ => HandLocation.Middle,
        };
    }

    private string? Prototype(EntityUid uid)
    {
        return SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;
    }
}
