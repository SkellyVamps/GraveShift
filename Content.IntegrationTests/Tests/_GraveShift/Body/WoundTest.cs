// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._Shitmed.Medical.Surgery.Pain.Systems;
using Content.Shared._Shitmed.Medical.Surgery.Traumas;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Components;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Systems;
using Content.Shared._Shitmed.Medical.Surgery.Wounds;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Systems;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Alert;
using Content.Shared.Body.Systems;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// Wounds on the limbs: what is left of a limb, bleeding, healing, bones and pain.
/// </summary>
[TestOf(typeof(WoundSystem))]
public sealed class WoundTest : LimbGameTest
{
    private static readonly ProtoId<AlertPrototype> BrokenBones = "BrokenBones";

    [SidedDependency(Side.Server)] private readonly AlertsSystem _alerts = default!;
    [SidedDependency(Side.Server)] private readonly BloodstreamSystem _blood = default!;
    [SidedDependency(Side.Server)] private readonly PainSystem _pain = default!;

    private bool Bleeds(EntityUid limb)
    {
        return Wounds.GetWoundableWounds(limb).Any(wound => SEntMan.TryGetComponent<BleedInflicterComponent>(wound, out var bleeds) && bleeds.IsBleeding);
    }

    [Test]
    [Description("A hit leaves a wound on its limb alone, which hurts, and healing the damage takes both away.")]
    public async Task HitAndHeal()
    {
        await Prepare();
        EntityUid body = default;
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            body = SpawnMob(Human);
            Assert.That(Consciousness.TryGetNerveSystem(body, out var system), Is.True);
            var total = FixedPoint2.Zero;
            foreach (var target in AllTargets)
            {
                var limb = Limb(body, target);
                var cap = Woundable(limb).IntegrityCap;
                Assert.That(Woundable(limb).WoundableIntegrity, Is.EqualTo(cap), $"{target}: new");
                Assert.That(Wounds.GetWoundableStatesOnBody(body)[target], Is.EqualTo(WoundableSeverity.Healthy), $"{target}: new");
                Assert.That(_pain.TryGetPainModifier(system!.Value, limb, "WoundPain", out _), Is.False, $"{target}: pain when new");

                // Too weak for bones, nerves or bleeding.
                Hit(body, target, "Blunt", 7);
                total += 7;
                Assert.That(Woundable(limb).WoundableIntegrity, Is.EqualTo(cap - 7), $"{target}: hit");
                Assert.That(Wounds.GetWoundableWounds(limb).Count(), Is.EqualTo(1), $"{target}: wounds");
                Assert.That(Wounds.GetWoundableSeverityPoint(limb), Is.EqualTo(FixedPoint2.New(7)), $"{target}: severity");
                Assert.That(Damageable.GetTotalDamage(limb), Is.EqualTo(FixedPoint2.New(7)), $"{target}: damage");
                Assert.That(Damageable.GetTotalDamage(body), Is.EqualTo(total), $"{target}: damage of the body");
                Assert.That(Bleeds(limb), Is.False, $"{target}: bleeding");
                Assert.That(_pain.TryGetPainModifier(system.Value, limb, "WoundPain", out _), Is.True, $"{target}: no pain");
            }

            Assert.That(Bodies.TryGetRootPart(body, out var root), Is.True);
            Assert.That(Wounds.GetAllWounds(root!.Value.Owner).Count(), Is.EqualTo(AllTargets.Length));
        }));
        // The pain is added up now and then.
        await RunSeconds(0.5f);
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(Consciousness.TryGetNerveSystem(body, out var system), Is.True);
            Assert.That(system!.Value.Comp.Pain, Is.GreaterThan(FixedPoint2.Zero));
            foreach (var target in AllTargets)
            {
                Hit(body, target, "Blunt", -7);
                var limb = Limb(body, target);
                Assert.That(Woundable(limb).WoundableIntegrity, Is.EqualTo(Woundable(limb).IntegrityCap), $"{target}: healed");
                Assert.That(Damageable.GetTotalDamage(limb), Is.EqualTo(FixedPoint2.Zero), $"{target}: damage after healing");
                Assert.That(_pain.TryGetPainModifier(system.Value, limb, "WoundPain", out _), Is.False, $"{target}: pain after healing");
            }

            Assert.That(Damageable.GetTotalDamage(body), Is.EqualTo(FixedPoint2.Zero));
        }));
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Bodies.TryGetRootPart(body, out var root), Is.True);
            Assert.That(Wounds.GetAllWounds(root!.Value.Owner), Is.Empty);
        });
    }

    [Test]
    [Description("A lost limb takes its wound and its pain along.")]
    public async Task LostLimb()
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            var body = SpawnMob(Human);
            Assert.That(Consciousness.TryGetNerveSystem(body, out var system), Is.True);
            foreach (var target in new[] { TargetBodyPart.LeftHand, TargetBodyPart.RightArm, TargetBodyPart.LeftLeg })
            {
                var limb = Limb(body, target);
                Hit(body, target, "Blunt", 7);
                // Nothing is left of the limbs lost before.
                Assert.That(Damageable.GetTotalDamage(body), Is.EqualTo(FixedPoint2.New(7)), $"{target}: damage of the body");
                Assert.That(_pain.TryGetPainModifier(system!.Value, limb, "WoundPain", out _), Is.True, $"{target}: no pain");
                Assert.That(Bodies.TryDetachPart(limb), Is.True, $"{target}");
                Assert.That(_pain.TryGetPainModifier(system.Value, limb, "WoundPain", out _), Is.False, $"{target}: still hurts");
                Assert.That(Damageable.GetTotalDamage(limb), Is.EqualTo(FixedPoint2.New(7)), $"{target}: the limb healed");
            }
        }));
    }

    [Test]
    [Description("""
        A wounded limb brings its wound back, and it can be healed on the body. Today the damage of the whole body and the state
        of the limb only follow with the next hit or healing, so the test asks after one. It holds as well if they follow at once.
        """)]
    public async Task WoundedLimbReturns()
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var target in new[] { TargetBodyPart.LeftArm, TargetBodyPart.RightLeg, TargetBodyPart.RightFoot, TargetBodyPart.Head })
            {
                var body = SpawnMob(Human);
                var limb = Limb(body, target);
                var place = Bodies.GetParentPartAndSlotOrNull(limb)!.Value;
                // Too weak for bones, nerves or bleeding, all of which stop the healing.
                Hit(body, target, "Blunt", 6);
                var branch = Branch(limb).Select(part => (Part: part, Place: Bodies.GetParentPartAndSlotOrNull(part)!.Value)).ToList();
                Wounds.AmputateWoundableSafely(place.Parent, limb, amputateChildrenSafely: true);
                Hit(body, TargetBodyPart.Chest, "Blunt", 7);
                Assert.That(Damageable.GetTotalDamage(body), Is.EqualTo(FixedPoint2.New(7)), $"{target}: off");

                foreach (var part in branch)
                {
                    Assert.That(Bodies.AttachPart(part.Place.Parent, part.Place.Slot, part.Part), Is.True, $"{target}");
                }

                Assert.That(Wounds.GetWoundableWounds(limb).Count(), Is.EqualTo(1), $"{target}: wound");
                Hit(body, TargetBodyPart.Chest, "Blunt", 1);
                Assert.That(Damageable.GetTotalDamage(body), Is.EqualTo(FixedPoint2.New(14)), $"{target}: back on");
                Assert.That(Bodies.TryGetRootPart(body, out var root), Is.True);
                Assert.That(Wounds.GetAllWounds(root!.Value.Owner).Count(), Is.EqualTo(2), $"{target}: wounds of the body");

                Hit(body, target, "Blunt", 1);
                Assert.That(Damageable.GetTotalDamage(limb), Is.EqualTo(FixedPoint2.New(7)), $"{target}: hit again");
                Assert.That(Wounds.GetWoundableStatesOnBody(body)[target], Is.Not.EqualTo(WoundableSeverity.Severed), $"{target}: state");
                Assert.That(Wounds.TryHealWoundsOnWoundable(limb, 7, out _), Is.True, $"{target}: wound can't heal");
                Assert.That(Woundable(limb).WoundableIntegrity, Is.EqualTo(Woundable(limb).IntegrityCap), $"{target}: healed");
                SEntMan.DeleteEntity(body);
            }
        }));
    }

    [Test]
    [Description("""
        The picture of the body in the corner shows wounded and lost limbs. Today a lost limb only appears there with the next
        change of another limb, so the test makes one. It holds as well if it appears at once.
        """)]
    public async Task PictureOfTheBody()
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            var body = SpawnMob(Human);

            void Check(string context, params (TargetBodyPart Target, WoundableSeverity State)[] expected)
            {
                var status = SEntMan.GetComponent<TargetingComponent>(body).BodyStatus;
                foreach (var target in AllTargets)
                {
                    var state = expected.Where(part => part.Target == target).Select(part => part.State).SingleOrDefault(WoundableSeverity.Healthy);
                    Assert.That(status[target], Is.EqualTo(state), $"{context}: {target}");
                }
            }

            Check("new");
            // Too weak for bones and nerves. A limb that feels nothing shows as badly wounded.
            Hit(body, TargetBodyPart.LeftArm, "Blunt", 7);
            Check("arm hit", (TargetBodyPart.LeftArm, WoundableSeverity.Minor));
            Hit(body, TargetBodyPart.LeftArm, "Blunt", -7);
            Check("arm healed");

            Wounds.AmputateWoundableSafely(Limb(body, TargetBodyPart.Groin), Limb(body, TargetBodyPart.RightLeg), amputateChildrenSafely: true);
            Hit(body, TargetBodyPart.RightArm, "Blunt", 7);
            Check("leg lost", (TargetBodyPart.RightArm, WoundableSeverity.Minor), (TargetBodyPart.RightLeg, WoundableSeverity.Severed), (TargetBodyPart.RightFoot, WoundableSeverity.Severed));
        }));
    }

    [Test]
    [Description("The state of a limb follows what is left of it.")]
    [TestCase(TargetBodyPart.LeftArm, "80 Healthy, 76 Minor, 68 Moderate, 48 Severe, 24 Critical, 8 Mangled")]
    [TestCase(TargetBodyPart.Chest, "600 Healthy, 570 Minor, 150 Moderate, 90 Severe, 30 Critical, 0 Mangled")]
    public async Task States(TargetBodyPart target, string expected)
    {
        await Prepare();
        await Server.WaitAssertion(() =>
        {
            var body = SpawnMob(Human);
            var limb = Limb(body, target);
            var changes = new List<string>();
            WoundableSeverity? last = null;
            for (var i = 0; i <= 20; i++)
            {
                var state = Wounds.GetWoundableStatesOnBody(body)[target];
                if (state != last)
                    changes.Add($"{Woundable(limb).WoundableIntegrity} {state}");

                last = state;
                // This kind of wound neither bleeds nor breaks or severs anything.
                Wounds.TryInduceWound(limb, "Caustic", Woundable(limb).IntegrityCap / 20, out _);
            }

            Assert.That(string.Join(", ", changes), Is.EqualTo(expected));
        });
    }

    [Test]
    [Description("A cut bleeds until it is treated and only heals after that. Cuts on every limb cost more blood than the body makes.")]
    public async Task Bleeding()
    {
        await Prepare();
        EntityUid body = default, left = default, right = default;
        var level = 0f;
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            body = SpawnMob(Human);
            left = Limb(body, TargetBodyPart.LeftArm);
            right = Limb(body, TargetBodyPart.RightArm);
            Hit(body, TargetBodyPart.LeftArm, "Slash", 8);
            foreach (var target in AllTargets)
            {
                var limb = Limb(body, target);
                Assert.That(Bleeds(limb), Is.EqualTo(limb == left), $"{target}: only one arm is cut");
            }

            foreach (var target in AllTargets.Where(target => target != TargetBodyPart.LeftArm))
            {
                Hit(body, target, "Slash", 8);
                Assert.That(Bleeds(Limb(body, target)), Is.True, $"{target}: cut");
            }

            Assert.That(Wounds.TryHealWoundsOnWoundable(left, 8, out _), Is.False, "Healed a bleeding wound.");
            Assert.That(Woundable(left).WoundableIntegrity, Is.EqualTo(Woundable(left).IntegrityCap - 8));
            level = _blood.GetBloodLevel(body);
        }));
        // Blood is counted every three seconds.
        await RunSeconds(6.5f);
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(_blood.GetBloodLevel(body), Is.LessThan(level), "The cuts cost no blood.");
            Assert.That(AllTargets.All(target => Bleeds(Limb(body, target))), Is.True, "A cut stopped by itself.");

            Assert.That(Wounds.TryHealBleedingWounds(right, -100, out var stopped), Is.True);
            Assert.That(stopped, Is.GreaterThan(FixedPoint2.Zero));
            Assert.That(Bleeds(right), Is.False);
            Assert.That(Bleeds(left), Is.True, "Treating one arm stopped the other.");
            foreach (var target in AllTargets)
            {
                Wounds.TryHaltAllBleeding(Limb(body, target));
            }
        }));
        await RunSeconds(3);
        await Server.WaitPost(() => level = _blood.GetBloodLevel(body));
        await RunSeconds(3);
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(AllTargets.Any(target => Bleeds(Limb(body, target))), Is.False, "Bleeds again.");
            Assert.That(_blood.GetBloodLevel(body), Is.GreaterThanOrEqualTo(level), "Still loses blood.");
            var before = Woundable(left).WoundableIntegrity;
            Assert.That(Wounds.TryHealWoundsOnWoundable(left, 4, out var healed), Is.True, "Can't heal after the bleeding.");
            Assert.That(healed, Is.GreaterThan(FixedPoint2.Zero));
            Assert.That(Woundable(left).WoundableIntegrity, Is.EqualTo(before + healed));
        }));
    }

    [Test]
    [Description("What stops bleeding goes to the limb that bleeds worst first.")]
    public async Task WorstBleedingFirst()
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            var body = SpawnMob(Human);
            Hit(body, TargetBodyPart.LeftArm, "Slash", 4);
            Hit(body, TargetBodyPart.RightLeg, "Slash", 8);
            Hit(body, TargetBodyPart.RightArm, "Slash", 3);
            var worst = Wounds.GetWoundableWounds(Limb(body, TargetBodyPart.RightLeg)).Select(wound => SEntMan.GetComponent<BleedInflicterComponent>(wound).BleedingAmount).Single();
            Assert.That(Wounds.TryHealMostSevereBleedingWoundables(body, worst.Float(), out var healed), Is.True);
            Assert.That(healed, Is.EqualTo(worst));
            Assert.That(Bleeds(Limb(body, TargetBodyPart.RightLeg)), Is.False);
            Assert.That(Bleeds(Limb(body, TargetBodyPart.LeftArm)), Is.True);
            Assert.That(Bleeds(Limb(body, TargetBodyPart.RightArm)), Is.True);
        }));
    }

    [Test]
    [Description("Every bone can break and be mended. A broken one shows the alert.")]
    public async Task Bones()
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            var body = SpawnMob(Human);
            foreach (var target in AllTargets)
            {
                var limb = Limb(body, target);
                var bone = LimbTestAccess.BoneOf(SEntMan, limb);
                var cap = bone.Comp.IntegrityCap;
                Assert.That(bone.Comp.BoneIntegrity, Is.EqualTo(cap), $"{target}: new");
                Assert.That(bone.Comp.BoneSeverity, Is.EqualTo(BoneSeverity.Normal), $"{target}: new");
                Assert.That(Traumas.HasWoundableTrauma(limb), Is.False, $"{target}: new");

                Assert.That(Traumas.TryInflictTrauma((limb, Woundable(limb)), TraumaSystem.BoneDamage, cap), Is.True, $"{target}: breaking");
                Assert.That(bone.Comp.BoneSeverity, Is.EqualTo(BoneSeverity.Broken), $"{target}: broken");
                Assert.That(Traumas.HasWoundableTrauma(limb, TraumaSystem.BoneDamage), Is.True, $"{target}: broken");
                Assert.That(Traumas.HasBodyTrauma(body, TraumaSystem.BoneDamage), Is.True, $"{target}: broken");
                Assert.That(_alerts.IsShowingAlert(body, BrokenBones), Is.True, $"{target}: alert");

                Assert.That(Traumas.ApplyDamageToBone(bone, -20), Is.True, $"{target}: mending");
                Assert.That(bone.Comp.BoneSeverity, Is.EqualTo(BoneSeverity.Cracked), $"{target}: mended a little");
                Assert.That(_alerts.IsShowingAlert(body, BrokenBones), Is.False, $"{target}: alert of a cracked bone");
                Traumas.SetBoneIntegrity(bone, 30);
                Assert.That(bone.Comp.BoneSeverity, Is.EqualTo(BoneSeverity.Damaged), $"{target}: mended more");
                Assert.That(Traumas.HasWoundableTrauma(limb, TraumaSystem.BoneDamage), Is.True, $"{target}: mended more");
                Traumas.SetBoneIntegrity(bone, cap);
                Assert.That(bone.Comp.BoneSeverity, Is.EqualTo(BoneSeverity.Normal), $"{target}: mended");
                Assert.That(Traumas.HasWoundableTrauma(limb, TraumaSystem.BoneDamage), Is.False, $"{target}: mended");
            }

            // The alert goes and returns with the limb.
            foreach (var target in new[] { TargetBodyPart.RightHand, TargetBodyPart.LeftLeg })
            {
                var limb = Limb(body, target);
                var place = Bodies.GetParentPartAndSlotOrNull(limb)!.Value;
                Traumas.SetBoneIntegrity(LimbTestAccess.BoneOf(SEntMan, limb), 0);
                Assert.That(_alerts.IsShowingAlert(body, BrokenBones), Is.True, $"{target}: broken");
                Assert.That(Bodies.TryDetachPart(limb), Is.True, $"{target}");
                Assert.That(_alerts.IsShowingAlert(body, BrokenBones), Is.False, $"{target}: alert for a lost limb");
                Assert.That(Bodies.AttachPart(place.Parent, place.Slot, limb), Is.True, $"{target}");
                Assert.That(_alerts.IsShowingAlert(body, BrokenBones), Is.True, $"{target}: no alert for the limb back on");
                Traumas.SetBoneIntegrity(LimbTestAccess.BoneOf(SEntMan, limb), 50);
                Assert.That(_alerts.IsShowingAlert(body, BrokenBones), Is.False, $"{target}: mended");
            }
        }));
    }
}
