// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._Shitmed.Medical.Surgery.Wounds;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Inventory;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// Limbs come off and go back on with everything that belongs to them: what hangs on them, the hand and what it holds,
/// the links between the wounds and the nerves.
/// </summary>
[TestOf(typeof(SharedBodySystem))]
public sealed class LimbSeveringTest : LimbGameTest
{
    private static readonly EntProtoId LeftHand = "LeftHandHuman";
    private static readonly EntProtoId HandPack = "ClothingBackpackHarmpack";

    [SidedDependency(Side.Server)] private readonly IConsoleHost _console = default!;
    [SidedDependency(Side.Server)] private readonly InventorySystem _inventory = default!;

    private static readonly HandLocation[] Sides = [HandLocation.Left, HandLocation.Right];

    private static readonly TargetBodyPart[] Severable = AllTargets.Where(target => target != TargetBodyPart.Chest).ToArray();

    // The groin only comes off when the chest is torn apart, see GroinStaysOn.
    private static readonly TargetBodyPart[] CutOff = Severable.Where(target => target != TargetBodyPart.Groin).ToArray();

    // Humans, four-armed or oddly built bodies and one without blood.
    private static readonly EntProtoId[] Species = [Human, "MobVox", "MobDiona", "MobArachnid", "MobHarpy", "MobKobold", "MobIPC", "MobSkeletonPerson"];

    private static readonly EntProtoId Donor = "MobVox";

    // The only one of them that feels no pain at all.
    private static readonly EntProtoId Painless = "MobSkeletonPerson";

    [Test]
    [Description("The surgical way: the limb and what hangs on it come off one by one and can be put back.")]
    public async Task AmputateAndAttach()
    {
        await Prepare();
        foreach (var species in Species)
        {
            await Server.WaitAssertion(() => Assert.Multiple(() =>
            {
                foreach (var target in Severable)
                {
                    SeverAndAttach(species, target, (parent, limb) => Wounds.AmputateWoundableSafely(parent, limb, amputateChildrenSafely: true));
                }
            }));
        }
    }

    [Test]
    [Description("The violent way, without the wounds that lead to it.")]
    public async Task TearOffAndAttach()
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var target in Severable)
            {
                SeverAndAttach(Human, target, (parent, limb) => Wounds.AmputateWoundable(parent, limb));
            }
        }));
    }

    [Test]
    [Description("Cutting damage on a limb with a broken bone and little left of it takes it off with certainty.")]
    public async Task CutOffAndAttach()
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var target in CutOff)
            {
                SeverAndAttach(Human, target, (_, limb) => Cut(LimbTestAccess.BodyOf(SEntMan, limb)!.Value, target));
            }
        }));
    }

    private void SeverAndAttach(EntProtoId species, TargetBodyPart target, System.Action<EntityUid, EntityUid> sever)
    {
        var context = $"{species} {target}";
        var body = SpawnMob(species);
        var before = LimbsOf(body);
        AssertWoundLinks(body, $"{context}, new");
        AssertFeels(species, body, $"{context}, new");

        if (FindLimb(body, target) is not { } limb)
        {
            Assert.Fail($"{context}: missing from the start");
            return;
        }

        var held = Sides.Where(side => FindHand(body, side) != null).ToDictionary(side => side, side => Hold(body, side));
        var hands = Hands.GetHandCount(body);

        // From the severed limb outwards, so that they can go back in this order.
        var branch = Branch(limb)
            .Select(part => (Part: part, Place: Bodies.GetParentPartAndSlotOrNull(part)!.Value, Target: Bodies.GetTargetBodyPart(part)))
            .ToList();

        // Not every species thinks with the head.
        var brainless = branch.Any(part => Bodies.GetPartOrgans(part.Part).Any(organ => SEntMan.HasComponent<BrainComponent>(organ.Id)));

        sever(branch[0].Place.Parent, limb);
        AssertSevered(body, before, branch.Select(part => part.Part).ToList(), context);
        AssertFeels(species, body, $"{context}, severed");

        var lost = branch.Select(part => HandSide(part.Target)).Any(side => side != null) ? HandSide(target) : null;
        Assert.That(Hands.GetHandCount(body), Is.EqualTo(lost == null ? hands : hands - 1), $"{context}: hands left");
        var fell = target == TargetBodyPart.Groin; // With both legs.
        Assert.That(Standing.IsDown(body), Is.EqualTo(fell || brainless), $"{context}: lying");
        foreach (var (side, item) in held)
        {
            if (fell)
            {
                Assert.That(IsLyingOnTheFloor(item), Is.True, $"{context}: kept hold of the {side} item in the fall");
            }
            else if (side == lost)
            {
                Assert.That(FindHand(body, side), Is.Null, $"{context}: the hand is still there");
                Assert.That(Hands.IsHolding(body, item), Is.False, $"{context}: still holding the item");
                Assert.That(IsLyingOnTheFloor(item), Is.True, $"{context}: the item didn't fall");
            }
            else
            {
                Assert.That(FindHand(body, side), Is.Not.Null, $"{context}: lost the hand on the {side} as well");
                if (MobStates.IsAlive(body))
                    Assert.That(Hands.IsHolding(body, item), Is.True, $"{context}: dropped what the {side} hand held");
            }
        }

        foreach (var part in branch)
        {
            Assert.That(Bodies.AttachPart(part.Place.Parent, part.Place.Slot, part.Part), Is.True, $"{context}: {part.Target} can't be put back");
        }

        Assert.That(LimbsOf(body), Is.EquivalentTo(before), $"{context}: limbs after attaching");
        foreach (var part in branch)
        {
            Assert.That(FindLimb(body, part.Target), Is.EqualTo(part.Part), $"{context}: {part.Target} after attaching");
            Assert.That(Bodies.GetParentPartOrNull(part.Part), Is.EqualTo(part.Place.Parent), $"{context}: {part.Target} hangs elsewhere");
        }

        AssertWoundLinks(body, $"{context}, attached");
        AssertFeels(species, body, $"{context}, attached");
        Assert.That(Hands.GetHandCount(body), Is.EqualTo(hands), $"{context}: hands after attaching");

        if (lost != null && FindHand(body, lost.Value) is { } hand)
        {
            Assert.That(Hands.GetHeldItem(body, hand), Is.Null, $"{context}: the item came back with the hand");
            if (MobStates.IsAlive(body))
                Hold(body, lost.Value);
        }

        SEntMan.DeleteEntity(body);
    }

    private void AssertSevered(EntityUid body, HashSet<EntityUid> before, List<EntityUid> off, string context)
    {
        Assert.That(LimbsOf(body), Is.EquivalentTo(before.Except(off)), $"{context}: limbs left");
        AssertWoundLinks(body, $"{context}, severed");
        foreach (var part in off)
        {
            var name = $"{context}: {SEntMan.ToPrettyString(part)}";
            Assert.That(SEntMan.EntityExists(part), Is.True, $"{name} is gone");
            Assert.That(IsLyingOnTheFloor(part), Is.True, $"{name} is not on the floor");
            Assert.That(LimbTestAccess.BodyOf(SEntMan, part), Is.Null, $"{name} still belongs to the body");
            Assert.That(Bodies.GetParentPartOrNull(part), Is.Null, $"{name} still hangs on something");
            AssertLooseLinks(part, [part], context);
        }
    }

    private void AssertFeels(EntProtoId species, EntityUid body, string context)
    {
        if (species == Painless)
            Assert.That(Consciousness.TryGetNerveSystem(body, out _), Is.False, $"{context}: feels pain");
        else
            AssertNerves(body, context);
    }

    [Test]
    [Description("A limb that is deleted takes what hangs on it and its organs along, and the rest of the body stays in order. What a hand held falls.")]
    public async Task DeletedLimbs()
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var target in Severable)
            {
                var context = $"{target}, deleted";
                var body = SpawnMob(Human);
                var before = LimbsOf(body);
                var organs = Bodies.GetBodyOrgans(body).Select(organ => organ.Id).ToList();
                var held = Sides.ToDictionary(side => side, side => Hold(body, side));
                var limb = Limb(body, target);
                var branch = Branch(limb);
                var gone = branch.SelectMany(part => Bodies.GetPartOrgans(part)).Select(organ => organ.Id).ToList();

                SEntMan.DeleteEntity(limb);
                Assert.That(branch.Concat(gone).Where(uid => !SEntMan.Deleted(uid)), Is.Empty, $"{context}: left over");
                Assert.That(LimbsOf(body), Is.EquivalentTo(before.Except(branch)), $"{context}: limbs");
                Assert.That(Bodies.GetBodyOrgans(body).Select(organ => organ.Id), Is.EquivalentTo(organs.Except(gone)), $"{context}: organs");
                AssertWoundLinks(body, context, deleted: true);
                if (target != TargetBodyPart.Head) // The brain is what feels.
                    AssertNerves(body, context);

                foreach (var (side, item) in held)
                {
                    var lost = HandSide(target) == side;
                    Assert.That(FindHand(body, side) == null, Is.EqualTo(lost), $"{context}: {side} hand");
                    if (lost)
                        Assert.That(IsLyingOnTheFloor(item), Is.True, $"{context}: the item didn't fall");
                }

                SEntMan.DeleteEntity(body);
            }
        }));
    }

    [Test]
    [Description("The same for limbs that are off already.")]
    public async Task DeletedLooseLimbs()
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            var body = SpawnMob(Human);
            foreach (var (target, outer) in new[] { (TargetBodyPart.LeftArm, TargetBodyPart.LeftHand), (TargetBodyPart.RightLeg, TargetBodyPart.RightFoot) })
            {
                var limb = Limb(body, target);
                var end = Limb(body, outer);
                TakeOffWhole(limb);
                SEntMan.DeleteEntity(end);
                Assert.That(Branch(limb), Is.EqualTo(new[] { limb }), $"{target} without its end");
                AssertLooseLinks(limb, [limb], $"{target} without its end", deleted: true);
                SEntMan.DeleteEntity(limb);
            }

            var head = Limb(body, TargetBodyPart.Head);
            var organs = Bodies.GetPartOrgans(head).Select(organ => organ.Id).ToList();
            var arm = Limb(body, TargetBodyPart.RightArm);
            var hand = Limb(body, TargetBodyPart.RightHand);
            Assert.That(organs, Is.Not.Empty);
            TakeOffWhole(head);
            TakeOffWhole(arm);
            SEntMan.DeleteEntity(head);
            SEntMan.DeleteEntity(arm);
            Assert.That(organs.Append(hand).Where(uid => !SEntMan.Deleted(uid)), Is.Empty, "left over");
            AssertWoundLinks(body, "without the loose limbs");
        }));
    }

    private void TakeOffWhole(EntityUid limb)
    {
        var (parent, slot) = Bodies.GetParentPartAndSlotOrNull(limb)!.Value;
        Assert.That(Bodies.DetachPart(parent, slot, limb), Is.True, $"{SEntMan.ToPrettyString(limb)} stayed on");
    }

    [Test]
    [Description("Taken off whole, an arm keeps its hand and a leg its foot, and both go back together.")]
    public async Task WholeLimbs()
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var species in Species)
            {
                foreach (var target in new[] { TargetBodyPart.LeftArm, TargetBodyPart.RightArm, TargetBodyPart.LeftLeg, TargetBodyPart.RightLeg, TargetBodyPart.Groin })
                {
                    var context = $"{species} {target}";
                    var body = SpawnMob(species);
                    var before = LimbsOf(body);
                    var limb = Limb(body, target);
                    var branch = Branch(limb);
                    Assert.That(branch, Has.Count.GreaterThan(1), context);
                    var parents = branch.ToDictionary(part => part, part => Bodies.GetParentPartOrNull(part));
                    var place = Bodies.GetParentPartAndSlotOrNull(limb)!.Value;

                    Assert.That(Bodies.TryDetachPart(limb), Is.True, context);
                    Assert.That(LimbsOf(body), Is.EquivalentTo(before.Except(branch)), $"{context}: limbs left");
                    Assert.That(Branch(limb), Is.EquivalentTo(branch), $"{context}: what still hangs on it");
                    AssertWoundLinks(body, $"{context}, taken off");
                    AssertLooseLinks(limb, branch, context);
                    foreach (var part in branch)
                    {
                        Assert.That(LimbTestAccess.BodyOf(SEntMan, part), Is.Null, $"{context}: {SEntMan.ToPrettyString(part)} still belongs to the body");
                    }

                    Assert.That(Bodies.AttachPart(place.Parent, place.Slot, limb), Is.True, context);
                    Assert.That(LimbsOf(body), Is.EquivalentTo(before), $"{context}: limbs after attaching");
                    foreach (var part in branch)
                    {
                        Assert.That(Bodies.GetParentPartOrNull(part), Is.EqualTo(parents[part]), $"{context}: {SEntMan.ToPrettyString(part)} hangs elsewhere");
                    }

                    AssertWoundLinks(body, $"{context}, attached");
                    AssertFeels(species, body, $"{context}, attached");
                    SEntMan.DeleteEntity(body);
                }
            }
        }));
    }

    [Test]
    [Description("""
        The body names its limbs in a fixed order, from the middle outwards. Damage and healing are handed out in it and
        much code takes the first limb it finds.
        """)]
    public async Task OrderOfLimbs()
    {
        await Prepare();
        TargetBodyPart[] order =
        [
            TargetBodyPart.Chest, TargetBodyPart.Groin,
            TargetBodyPart.RightLeg, TargetBodyPart.RightFoot, TargetBodyPart.LeftLeg, TargetBodyPart.LeftFoot,
            TargetBodyPart.RightArm, TargetBodyPart.RightHand, TargetBodyPart.LeftArm, TargetBodyPart.LeftHand,
            TargetBodyPart.Head,
        ];
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var species in Species)
            {
                var body = SpawnMob(species);
                Assert.That(OrderOf(body), Is.EqualTo(order), $"{species}");

                // A limb that was off returns to its old place.
                var leg = Limb(body, TargetBodyPart.RightLeg);
                var place = Bodies.GetParentPartAndSlotOrNull(leg)!.Value;
                Bodies.TryDetachPart(leg);
                Assert.That(OrderOf(body), Is.EqualTo(order.Where(target => target is not (TargetBodyPart.RightLeg or TargetBodyPart.RightFoot))), $"{species}, one leg");
                Bodies.AttachPart(place.Parent, place.Slot, leg);
                Assert.That(OrderOf(body), Is.EqualTo(order), $"{species}, leg back on");
                SEntMan.DeleteEntity(body);
            }
        }));
    }

    private List<TargetBodyPart> OrderOf(EntityUid body)
    {
        return Bodies.GetBodyChildren(body).Select(limb => Bodies.GetTargetBodyPart(limb.Id)).ToList();
    }

    [Test]
    [Description("A limb only goes where there is a free place for its kind. The arm of someone else does, even of another species.")]
    public async Task PlacesForLimbs()
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            var body = SpawnMob(Human);
            var donor = SpawnMob(Donor);
            var arm = Limb(body, TargetBodyPart.LeftArm);
            var hand = Limb(body, TargetBodyPart.LeftHand);
            var place = Bodies.GetParentPartAndSlotOrNull(arm)!.Value;
            var otherArm = Limb(donor, TargetBodyPart.LeftArm);
            var otherHand = Limb(donor, TargetBodyPart.LeftHand);
            var otherLeg = Limb(donor, TargetBodyPart.LeftLeg);
            var handSlot = Bodies.GetParentPartAndSlotOrNull(otherHand)!.Value.Slot;
            Wounds.AmputateWoundableSafely(Limb(donor, TargetBodyPart.Chest), otherArm, amputateChildrenSafely: true);
            Wounds.AmputateWoundableSafely(Limb(donor, TargetBodyPart.Groin), otherLeg, amputateChildrenSafely: true);

            void Refused(EntityUid limb, string slot, string what)
            {
                var before = LimbsOf(body);
                Assert.That(Bodies.AttachPart(place.Parent, slot, limb), Is.False, what);
                Assert.That(LimbsOf(body), Is.EquivalentTo(before), what);
                Assert.That(LimbTestAccess.BodyOf(SEntMan, limb), Is.Null, what);
                AssertWoundLinks(body, what);
                AssertLooseLinks(limb, [limb], what);
            }

            Refused(otherArm, place.Slot, "a second arm in the same place");
            Wounds.AmputateWoundableSafely(place.Parent, arm, amputateChildrenSafely: true);
            Refused(otherLeg, place.Slot, "a leg in place of the arm");
            Refused(otherArm, "no such place", "an arm in a place that doesn't exist");
            Assert.That(Bodies.TryDetachPart(arm), Is.False, "Took off a limb that is off.");

            Assert.That(Bodies.AttachPart(place.Parent, place.Slot, otherArm), Is.True);
            Assert.That(Bodies.AttachPart(otherArm, handSlot, otherHand), Is.True);
            Assert.That(FindLimb(body, TargetBodyPart.LeftHand), Is.EqualTo(otherHand));
            Assert.That(FindLimb(donor, TargetBodyPart.LeftHand), Is.Null);
            AssertWoundLinks(body, "arm of a donor");
            AssertNerves(body, "arm of a donor");
            AssertWoundLinks(donor, "donor");
            Hold(body, HandLocation.Left);
            Assert.That(Bodies.GetBodyChildren(body).Select(limb => limb.Id), Does.Not.Contain(hand));
        }));
    }

    [Test]
    [Description("A right limb doesn't go into a left place, nor the other way around. Its own place still takes it.")]
    public async Task SidesOfLimbs()
    {
        await Prepare();
        (TargetBodyPart Left, TargetBodyPart Right)[] pairs =
        [
            (TargetBodyPart.LeftHand, TargetBodyPart.RightHand),
            (TargetBodyPart.LeftArm, TargetBodyPart.RightArm),
            (TargetBodyPart.LeftFoot, TargetBodyPart.RightFoot),
            (TargetBodyPart.LeftLeg, TargetBodyPart.RightLeg),
        ];
        foreach (var species in Species)
        {
            await Server.WaitAssertion(() => Assert.Multiple(() =>
            {
                foreach (var (leftTarget, rightTarget) in pairs)
                {
                    var what = $"{species} {leftTarget}";
                    var body = SpawnMob(species);
                    var left = Limb(body, leftTarget);
                    var right = Limb(body, rightTarget);
                    var leftPlace = Bodies.GetParentPartAndSlotOrNull(left)!.Value;
                    var rightPlace = Bodies.GetParentPartAndSlotOrNull(right)!.Value;
                    Wounds.AmputateWoundableSafely(leftPlace.Parent, left, amputateChildrenSafely: true);
                    Wounds.AmputateWoundableSafely(rightPlace.Parent, right, amputateChildrenSafely: true);

                    Assert.That(Bodies.AttachPart(leftPlace.Parent, leftPlace.Slot, right), Is.False, what);
                    Assert.That(Bodies.AttachPart(rightPlace.Parent, rightPlace.Slot, left), Is.False, what);
                    Assert.That(Bodies.AttachPart(leftPlace.Parent, leftPlace.Slot, left), Is.True, what);
                    Assert.That(Bodies.AttachPart(rightPlace.Parent, rightPlace.Slot, right), Is.True, what);
                    SEntMan.DeleteEntity(body);
                }
            }));
        }
    }

    [Test]
    [Description("A hand with nothing left of it doesn't survive the loss of its arm, and what it held falls.")]
    public async Task MangledHand()
    {
        await Prepare();
        EntityUid hand = default;
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            var body = SpawnMob(Human);
            hand = Limb(body, TargetBodyPart.LeftHand);
            var arm = Limb(body, TargetBodyPart.LeftArm);
            var limbs = LimbsOf(body);
            var item = Hold(body, HandLocation.Left);
            Hit(body, TargetBodyPart.LeftHand, "Caustic", 50);
            Assert.That(Woundable(hand).WoundableSeverity, Is.EqualTo(WoundableSeverity.Mangled));
            Assert.That(FindLimb(body, TargetBodyPart.LeftHand), Is.EqualTo(hand), "Damage alone took the hand off.");

            Wounds.AmputateWoundableSafely(Limb(body, TargetBodyPart.Chest), arm, amputateChildrenSafely: true);
            Assert.That(LimbsOf(body), Is.EquivalentTo(limbs.Except([arm, hand])));
            Assert.That(Branch(arm), Is.EqualTo(new[] { arm }), "The hand still hangs on the arm.");
            Assert.That(Hands.GetHandCount(body), Is.EqualTo(1));
            Assert.That(IsLyingOnTheFloor(item), Is.True);
            AssertWoundLinks(body, "arm off");
            AssertNerves(body, "arm off");
            AssertLooseLinks(arm, [arm], "arm");
        }));
        await RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(hand), Is.False, "The hand is still there."));
    }

    [Test]
    [Description("No cut takes the groin off while the chest is whole, and nothing takes the chest off.")]
    public async Task GroinStaysOn()
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var target in new[] { TargetBodyPart.Groin, TargetBodyPart.Chest })
            {
                var body = SpawnMob(Human);
                var limb = Limb(body, target);
                Traumas.SetBoneIntegrity(LimbTestAccess.BoneOf(SEntMan, limb), 0);
                for (var i = 0; i < 5; i++)
                {
                    Hit(body, target, "Slash", 20);
                }

                Assert.That(FindLimb(body, target), Is.EqualTo(limb), $"{target}");
                AssertWoundLinks(body, $"{target}");
                SEntMan.DeleteEntity(body);
            }
        }));
    }

    [Test]
    [Description("A hand from the addhand command is one hand more with all its links, until it comes off.")]
    public async Task ThirdHand()
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            var body = SpawnMob(Human);
            var limbs = LimbsOf(body);
            _console.ExecuteCommand($"addhand {SEntMan.GetNetEntity(body)} {LeftHand}");
            var hand = LimbsOf(body).Except(limbs).Single();
            Assert.That(Bodies.GetParentPartOrNull(hand), Is.EqualTo(Limb(body, TargetBodyPart.LeftArm)).Or.EqualTo(Limb(body, TargetBodyPart.RightArm)));
            Assert.That(Bodies.GetBodyPartCount(body, BodyPartType.Hand), Is.EqualTo(3));
            Assert.That(Bodies.BodyHasChild(body, hand), Is.True);
            AssertWoundLinks(body, "third hand");
            AssertNerves(body, "third hand");
            AssertHands(body, 3);

            Assert.That(Bodies.TryDetachPart(hand), Is.True);
            Assert.That(Bodies.GetBodyPartCount(body, BodyPartType.Hand), Is.EqualTo(2));
            AssertWoundLinks(body, "third hand off");
            AssertNerves(body, "third hand off");
            AssertHands(body, 2);
        }));
    }

    [Test]
    [Description("The pack with two arms gives two hands while it is worn and the body stays as it is.")]
    public async Task HandsFromClothes()
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            var body = SpawnMob(Human);
            var limbs = LimbsOf(body);
            var pack = SEntMan.SpawnAtPosition(HandPack, Coords);
            Assert.That(_inventory.TryEquip(body, pack, "back", force: true), Is.True);
            var items = AssertHands(body, 4);
            Assert.That(LimbsOf(body), Is.EquivalentTo(limbs));

            Assert.That(_inventory.TryUnequip(body, "back", force: true), Is.True);
            AssertHands(body, 2);
            Assert.That(items.Count(item => IsLyingOnTheFloor(item)), Is.EqualTo(items.Count), "The items of the extra hands didn't fall.");
        }));
    }

    /// <summary>
    /// Counts the hands, fills each of them and empties the first two again.
    /// </summary>
    private List<EntityUid> AssertHands(EntityUid body, int count)
    {
        var hands = Hands.EnumerateHands(body).ToList();
        Assert.That(hands, Has.Count.EqualTo(count));
        Assert.That(Hands.GetHandCount(body), Is.EqualTo(count));
        var items = new List<EntityUid>();
        foreach (var hand in hands)
        {
            var item = SEntMan.SpawnAtPosition(Item, Coords);
            Assert.That(Hands.TryPickup(body, item, hand, animate: false), Is.True, hand);
            items.Add(item);
        }

        foreach (var item in items)
        {
            Assert.That(Hands.IsHolding(body, item), Is.True);
        }

        foreach (var hand in hands.Where(hand => Hands.TryGetHand(body, hand, out var info) && info.Value.Location != HandLocation.Middle))
        {
            Hands.TryDrop(body, hand);
        }

        return items;
    }
}
