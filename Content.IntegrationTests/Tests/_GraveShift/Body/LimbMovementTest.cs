// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Hands.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// Legs, feet and their bones decide who stands and how fast they walk.
/// </summary>
[TestOf(typeof(SharedBodySystem))]
public sealed class LimbMovementTest : LimbGameTest
{
    private static readonly EntProtoId[] Species = [Human, "MobVox", "MobDiona", "MobArachnid", "MobHarpy", "MobKobold", "MobIPC", "MobSkeletonPerson"];

    private void AssertSpeed(EntityUid body, (float Walk, float Sprint) whole, float share, string context)
    {
        var (walk, sprint) = LimbTestAccess.SpeedOf(SEntMan, body);
        Assert.That(walk, Is.EqualTo(whole.Walk * share).Within(0.001f), $"{context}: walking");
        Assert.That(sprint, Is.EqualTo(whole.Sprint * share).Within(0.001f), $"{context}: running");
    }

    [Test]
    [Description("One leg gives half the speed and no way to stand up again, none gives no speed and a fall that empties the hands. New legs undo it.")]
    public async Task Legs()
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var species in Species)
            {
                var name = species.Id;
                var body = SpawnMob(species);
                var whole = LimbTestAccess.SpeedOf(SEntMan, body);
                if (species == Human)
                    Assert.That(whole, Is.EqualTo((2.5f, 4.5f)), name);

                Assert.That(whole.Walk, Is.GreaterThan(0f), name);
                Assert.That(whole.Sprint, Is.GreaterThan(whole.Walk), name);
                Assert.That(Bodies.GetBodyPartCount(body, BodyPartType.Leg), Is.EqualTo(2), name);
                Assert.That(Standing.IsDown(body), Is.False, name);
                var item = Hold(body, HandLocation.Left);

                var left = Limb(body, TargetBodyPart.LeftLeg);
                var right = Limb(body, TargetBodyPart.RightLeg);
                var leftPlace = Bodies.GetParentPartAndSlotOrNull(left)!.Value;
                var rightPlace = Bodies.GetParentPartAndSlotOrNull(right)!.Value;

                Assert.That(Bodies.TryDetachPart(left), Is.True, name);
                Assert.That(Bodies.GetBodyPartCount(body, BodyPartType.Leg), Is.EqualTo(1), name);
                AssertSpeed(body, whole, 0.5f, $"{name}, one leg");
                Assert.That(Standing.IsDown(body), Is.False, $"{name} fell with one leg left");
                Assert.That(Hands.IsHolding(body, item), Is.True, $"{name} dropped the item with one leg left");
                Standing.Down(body, dropHeldItems: false);
                Assert.That(Standing.Stand(body), Is.False, $"{name} stood up on one leg");
                Standing.Stand(body, force: true);

                Assert.That(Bodies.TryDetachPart(right), Is.True, name);
                Assert.That(Bodies.BodyHasPartType(body, BodyPartType.Leg), Is.False, name);
                AssertSpeed(body, whole, 0f, $"{name}, no legs");
                Assert.That(Standing.IsDown(body), Is.True, $"{name} stands without legs");
                Assert.That(Hands.IsHolding(body, item), Is.False, $"{name} held on to the item in the fall");
                Assert.That(Standing.Stand(body), Is.False, $"{name} stood up without legs");

                Assert.That(Bodies.AttachPart(leftPlace.Parent, leftPlace.Slot, left), Is.True, name);
                AssertSpeed(body, whole, 0.5f, $"{name}, one leg again");
                Assert.That(Standing.Stand(body), Is.False, $"{name} stood up on one leg again");
                Assert.That(Bodies.AttachPart(rightPlace.Parent, rightPlace.Slot, right), Is.True, name);
                AssertSpeed(body, whole, 1f, $"{name}, both legs again");
                Assert.That(Standing.Stand(body), Is.True, $"{name} can't stand on two legs");
                SEntMan.DeleteEntity(body);
            }
        }));
    }

    [Test]
    [Description("""
        A missing foot slows its leg down but nobody falls. Today the speed only follows with the next change of a leg or
        foot bone, so the test makes one. It holds as well if the speed follows at once.
        """)]
    public async Task Feet()
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            var body = SpawnMob(Human);
            var whole = LimbTestAccess.SpeedOf(SEntMan, body);
            var scratch = 60;

            foreach (var (target, share) in new[] { (TargetBodyPart.LeftFoot, 0.72f), (TargetBodyPart.RightFoot, 0.44f) })
            {
                Assert.That(Bodies.TryDetachPart(Limb(body, target)), Is.True, $"{target}");
                Assert.That(Standing.IsDown(body), Is.False, $"fell after {target}");

                // Too little to count as damaged.
                scratch--;
                Traumas.SetBoneIntegrity(LimbTestAccess.BoneOf(SEntMan, Limb(body, TargetBodyPart.LeftLeg)), scratch);
                AssertSpeed(body, whole, share, $"without {target}");
                Assert.That(Standing.IsDown(body), Is.False, $"fell without {target}");
            }

            Standing.Down(body);
            Assert.That(Standing.Stand(body), Is.True, "Someone without feet can stand up.");
        }));
    }

    [Test]
    [Description("""
        The state of the bones in legs and feet sets the speed, and two broken legs end in a fall. Today the speed follows
        one change late, so every state is set twice. It holds as well if the speed follows at once.
        """)]
    public async Task Bones()
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            var body = SpawnMob(Human);
            var whole = LimbTestAccess.SpeedOf(SEntMan, body);

            void Set(TargetBodyPart target, int integrity)
            {
                var bone = LimbTestAccess.BoneOf(SEntMan, Limb(body, target));
                Traumas.SetBoneIntegrity(bone, integrity + 1);
                Traumas.SetBoneIntegrity(bone, integrity);
            }

            void Check(TargetBodyPart target, int integrity, float share, bool down = false)
            {
                Set(target, integrity);
                AssertSpeed(body, whole, share, $"{target} at {integrity}");
                Assert.That(Standing.IsDown(body), Is.EqualTo(down), $"{target} at {integrity}: down");
            }

            Check(TargetBodyPart.LeftFoot, 30, (1 + 0.77f) / 2);
            Check(TargetBodyPart.LeftFoot, 20, (1 + 0.66f) / 2);
            Check(TargetBodyPart.LeftFoot, 0, (1 + 0.55f) / 2);
            Check(TargetBodyPart.LeftFoot, 50, 1);

            Check(TargetBodyPart.LeftLeg, 30, (1 + 1 / 1.6f) / 2);
            Check(TargetBodyPart.LeftLeg, 20, (1 + 1 / 2f) / 2);
            Check(TargetBodyPart.LeftLeg, 0, 0.5f);
            Check(TargetBodyPart.RightLeg, 30, 1 / 1.6f / 2);
            Check(TargetBodyPart.RightLeg, 20, 1 / 2f / 2, down: true);
            Check(TargetBodyPart.RightLeg, 0, 0, down: true);
            Check(TargetBodyPart.RightLeg, 50, 0.5f);
            Check(TargetBodyPart.LeftLeg, 50, 1);
        }));
    }
}
