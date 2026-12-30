// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Shitmed.Medical.Surgery.Pain.Systems;
using Content.Shared._Shitmed.Medical.Surgery.Traumas;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Components;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Systems;
using Content.Shared._Shitmed.Targeting;
using Content.Shared._Shitmed.Tourniquet;
using Content.Shared.Body.Components;
using Content.Shared.DoAfter;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// Tourniquets and operations on limbs, the way a player does them.
/// </summary>
[TestOf(typeof(SharedSurgerySystem))]
public sealed class LimbTreatmentTest : LimbGameTest
{
    private static readonly EntProtoId Tourniquet = "Tourniquet";
    private static readonly EntProtoId Scalpel = "Scalpel";
    private static readonly EntProtoId Retractor = "Retractor";
    private static readonly EntProtoId Hemostat = "Hemostat";
    private static readonly EntProtoId Saw = "Saw";
    private static readonly EntProtoId Cautery = "Cautery";
    private static readonly EntProtoId BoneGel = "BoneGel";
    private static readonly EntProtoId Stitches = "MedicalStitches";

    [SidedDependency(Side.Server)] private readonly PainSystem _pain = default!;
    [SidedDependency(Side.Server)] private readonly SharedSurgerySystem _surgery = default!;

    private EntityUid _patient;
    private EntityUid _surgeon;

    [Test]
    [Description("A tourniquet stops the bleeding of the limb and of what hangs on it, elsewhere nothing changes, and it all bleeds again without it.")]
    [TestCase(TargetBodyPart.LeftArm, TargetBodyPart.LeftHand, TargetBodyPart.RightArm)]
    [TestCase(TargetBodyPart.RightLeg, TargetBodyPart.RightFoot, TargetBodyPart.LeftLeg)]
    public async Task Tourniquets(TargetBodyPart limb, TargetBodyPart child, TargetBodyPart other)
    {
        await Prepare();
        EntityUid tourniquet = default;
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            _patient = SpawnMob(Human);
            _surgeon = SpawnMob(Human);
            foreach (var target in new[] { limb, child, other })
            {
                Hit(_patient, target, "Slash", 8);
            }

            tourniquet = SEntMan.SpawnAtPosition(Tourniquet, Coords);
            Assert.That(Hands.TryPickupAnyHand(_surgeon, tourniquet, animate: false), Is.True);

            SEntMan.GetComponent<TargetingComponent>(_surgeon).Target = limb;
            Finish(new TourniquetDoAfterEvent(), tourniquet);
            Assert.That(Hands.IsHolding(_surgeon, tourniquet), Is.False);
        }));
        await RunSeconds(1.2f);
        await AssertBleeding((limb, false), (child, false), (other, true));
        await AssertNumb(tourniquet, (limb, true), (child, true), (other, false));

        await Server.WaitAssertion(() =>
        {
            Finish(new RemoveTourniquetDoAfterEvent(), tourniquet);
            Assert.That(Hands.IsHolding(_surgeon, tourniquet), Is.True);
        });
        await RunSeconds(1.2f);
        await AssertBleeding((limb, true), (child, true), (other, true));
        await AssertNumb(tourniquet, (limb, false), (child, false), (other, false));
    }

    [Test]
    [Description("A tourniquet goes on arms, hands, legs and feet, not on the head, chest or groin.")]
    public async Task TourniquetPlaces()
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            _surgeon = SpawnMob(Human);
            var tourniquet = SEntMan.SpawnAtPosition(Tourniquet, Coords);
            Assert.That(Hands.TryPickupAnyHand(_surgeon, tourniquet, animate: false), Is.True);
            foreach (var target in AllTargets)
            {
                SEntMan.GetComponent<TargetingComponent>(_surgeon).Target = target;
                var ev = new UseInHandEvent(_surgeon);
                SEntMan.EventBus.RaiseLocalEvent(tourniquet, ev);
                Assert.That(ev.Handled, Is.EqualTo(target is not (TargetBodyPart.Head or TargetBodyPart.Chest or TargetBodyPart.Groin)), $"{target}");
            }
        }));
    }

    /// <summary>
    /// The limb under a tourniquet hardly hurts.
    /// </summary>
    private async Task AssertNumb(EntityUid tourniquet, params (TargetBodyPart Target, bool Numb)[] limbs)
    {
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var (target, numb) in limbs)
            {
                Assert.That(_pain.TryGetPainFeelsModifier(Limb(_patient, target), tourniquet, "Tourniquet", out _), Is.EqualTo(numb), $"{target}: numb");
            }
        }));
    }

    private async Task AssertBleeding(params (TargetBodyPart Target, bool Bleeds)[] limbs)
    {
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var (target, bleeds) in limbs)
            {
                var wound = Wounds.GetWoundableWounds(Limb(_patient, target)).Single();
                Assert.That(SEntMan.GetComponent<BleedInflicterComponent>(wound).IsBleeding, Is.EqualTo(bleeds), $"{target}");
            }
        }));
    }

    /// <summary>
    /// The end of an action on the patient that takes some seconds.
    /// </summary>
    private void Finish<T>(T ev, EntityUid used) where T : SimpleDoAfterEvent
    {
        var args = new DoAfterArgs(SEntMan, _surgeon, 1f, ev, _patient, _patient, used);
        ev.DoAfter = new Content.Shared.DoAfter.DoAfter(0, args, TimeSpan.Zero);
        SEntMan.EventBus.RaiseLocalEvent(_patient, ev);
    }

    private async Task PrepareOperation()
    {
        await Prepare();
        await Server.WaitAssertion(() =>
        {
            _patient = SpawnMob(Human);
            _surgeon = SpawnMob(Human);
            Standing.Down(_patient);
            // Nobody has to wait for the seconds of each step.
            SEntMan.EnsureComponent<SurgerySpeedModifierComponent>(_surgeon).SpeedModifier = 1000;
        });
    }

    /// <summary>
    /// Does one step with a new tool, or with something that is there already.
    /// </summary>
    private async Task Step(Func<EntityUid> part, EntProtoId surgery, EntProtoId step, EntProtoId? tool, EntityUid? used = null, int ticks = 3)
    {
        EntityUid held = default;
        await Server.WaitAssertion(() =>
        {
            held = used ?? SEntMan.SpawnAtPosition(tool, Coords);
            if (!Hands.IsHolding(_surgeon, held))
            {
                foreach (var hand in Hands.EnumerateHands(_surgeon).ToList())
                {
                    Hands.TryDrop(_surgeon, hand);
                }

                Assert.That(Hands.TryForcePickupAnyHand(_surgeon, held, false), Is.True, $"{surgery} {step}: tool");
            }

            Assert.That(Hands.TrySelect(_surgeon, held), Is.True, $"{surgery} {step}: tool");
            Assert.That(_surgery.TryDoSurgeryStep(_patient, part(), _surgeon, surgery, step, out var error), Is.True, $"{surgery} {step}: {error}");
        });
        await RunTicksSync(ticks);
        await Server.WaitAssertion(() =>
        {
            if (used == null)
                SEntMan.DeleteEntity(held);
        });
    }

    private async Task Open(Func<EntityUid> part)
    {
        await Step(part, "SurgeryOpenIncision", "SurgeryStepOpenIncisionScalpel", Scalpel);
        await Step(part, "SurgeryOpenIncision", "SurgeryStepRetractSkin", Retractor);
    }

    [Test]
    [Description("A whole operation: a limb comes off with what hangs on it and goes back on.")]
    [TestCase(TargetBodyPart.LeftArm, TargetBodyPart.Chest, "SurgeryAttachLeftArm")]
    [TestCase(TargetBodyPart.RightHand, TargetBodyPart.RightArm, "SurgeryAttachRightHand")]
    [TestCase(TargetBodyPart.RightLeg, TargetBodyPart.Groin, "SurgeryAttachRightLeg")]
    [TestCase(TargetBodyPart.Head, TargetBodyPart.Chest, "SurgeryAttachHead")]
    public async Task AmputateAndAttach(TargetBodyPart target, TargetBodyPart parent, string attach)
    {
        await PrepareOperation();
        EntityUid limb = default;
        await Server.WaitAssertion(() => limb = Limb(_patient, target));
        EntityUid Limbless() => Limb(_patient, parent);

        await Open(() => limb);
        await Step(() => limb, "SurgeryRemovePart", "SurgeryStepSawFeature", Saw);
        await Step(() => limb, "SurgeryRemovePart", "SurgeryStepClampInternalBleeders", Hemostat);
        await Step(() => limb, "SurgeryRemovePart", "SurgeryStepRemoveFeature", Saw);
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(FindLimb(_patient, target), Is.Null, "The limb is still on.");
            Assert.That(LimbTestAccess.BodyOf(SEntMan, limb), Is.Null);
            Assert.That(Hands.IsHolding(_surgeon, limb), Is.True, "The surgeon has no limb in the hand.");
            AssertWoundLinks(_patient, $"{target} cut off");
            AssertNerves(_patient, $"{target} cut off");
            if (HandSide(target) is { } side)
                Assert.That(FindHand(_patient, side), Is.Null);
        }));

        await Open(Limbless);
        await Step(Limbless, attach, "SurgeryStepInsertFeature", null, limb);
        await Server.WaitAssertion(() => Assert.That(FindLimb(_patient, target), Is.EqualTo(limb), "The limb is not on."));
        await Step(Limbless, attach, "SurgeryStepSealWounds", Cautery);
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(Bodies.GetParentPartOrNull(limb), Is.EqualTo(Limbless()));
            AssertWoundLinks(_patient, $"{target} back on");
            AssertNerves(_patient, $"{target} back on");
            if (target == TargetBodyPart.RightHand)
            {
                Standing.Stand(_patient, force: true);
                Hold(_patient, HandLocation.Right);
            }
        }));
    }

    [Test]
    [Description("The stump of an arm that was hacked off has to be treated before the arm can go back on.")]
    public async Task HackedOffArm()
    {
        await PrepareOperation();
        EntityUid arm = default;
        EntityUid Chest() => Limb(_patient, TargetBodyPart.Chest);
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            arm = Limb(_patient, TargetBodyPart.LeftArm);
            Cut(_patient, TargetBodyPart.LeftArm);
            Assert.That(Traumas.HasWoundableTrauma(Chest(), TraumaSystem.Dismemberment), Is.True);
            Assert.That(Wounds.GetWoundableWounds(Chest()).Any(wound => SEntMan.TryGetComponent<BleedInflicterComponent>(wound, out var bleeds) && bleeds.IsBleeding), Is.True, "The stump doesn't bleed.");
            Wounds.TryHaltAllBleeding(Chest());
        }));
        await Open(Chest);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_surgery.TryDoSurgeryStep(_patient, Chest(), _surgeon, "SurgeryAttachLeftArm", "SurgeryStepInsertFeature", out var error), Is.False);
            Assert.That(error, Is.EqualTo(StepInvalidReason.SurgeryInvalid));
        });
        await Step(Chest, "SurgeryFixDismemberment", "SurgeryStepRemoveSeveredSkin", Scalpel);
        await Step(Chest, "SurgeryFixDismemberment", "SurgeryStepRemoveLeftoverBones", Saw);
        await Step(Chest, "SurgeryFixDismemberment", "SurgeryStepSealDismembermentWound", Stitches);
        await Server.WaitAssertion(() => Assert.That(Traumas.HasWoundableTrauma(Chest(), TraumaSystem.Dismemberment), Is.False));
        // The skin is still held back.
        await Step(Chest, "SurgeryOpenIncision", "SurgeryStepOpenIncisionScalpel", Scalpel);
        await Step(Chest, "SurgeryAttachLeftArm", "SurgeryStepInsertFeature", null, arm);
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(FindLimb(_patient, TargetBodyPart.LeftArm), Is.EqualTo(arm));
            AssertWoundLinks(_patient, "hacked off and attached");
        }));
    }

    [Test]
    [Description("A whole operation: the liver comes out of the groin and goes back in.")]
    public async Task OrganOutAndIn()
    {
        await PrepareOperation();
        EntityUid liver = default;
        EntityUid Groin() => Limb(_patient, TargetBodyPart.Groin);
        await Server.WaitAssertion(() =>
        {
            liver = Bodies.GetPartOrgans(Groin()).Single(organ => SEntMan.HasComponent<LiverComponent>(organ.Id)).Id;
        });

        await Open(Groin);
        await Step(Groin, "SurgeryRemoveLiver", "SurgeryStepClampBleeders", Hemostat);
        await Step(Groin, "SurgeryRemoveLiver", "SurgeryStepRemoveOrgan", Hemostat);
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(Bodies.GetBodyOrgans(_patient).Select(organ => organ.Id), Does.Not.Contain(liver));
            Assert.That(SEntMan.EntityExists(liver), Is.True);
        }));

        await Step(Groin, "SurgeryInsertLiver", "SurgeryStepInsertLiver", null, liver);
        await Server.WaitAssertion(() => Assert.That(Bodies.GetPartOrgans(Groin()).Select(organ => organ.Id), Does.Contain(liver)));
        await Step(Groin, "SurgeryInsertLiver", "SurgeryStepSealOrganWound", Cautery);
        await Server.WaitAssertion(() => Assert.That(Bodies.GetBodyOrgans(_patient).Select(organ => organ.Id), Does.Contain(liver)));
    }

    [Test]
    [Description("A whole operation: bone gel mends a broken arm.")]
    public async Task MendBones()
    {
        await PrepareOperation();
        EntityUid Arm() => Limb(_patient, TargetBodyPart.LeftArm);
        await Server.WaitAssertion(() =>
            Assert.That(Traumas.TryInflictTrauma((Arm(), Woundable(Arm())), TraumaSystem.BoneDamage, 60), Is.True));
        await Open(Arm);
        await Step(Arm, "SurgeryMendBones", "SurgeryStepSawBones", Saw);
        await Step(Arm, "SurgeryMendBones", "SurgeryStepClampInternalBleeders", Hemostat);
        // This step repeats itself until the bone is whole.
        await Step(Arm, "SurgeryMendBones", "SurgeryStepMendBones", BoneGel, ticks: 20);
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            var bone = LimbTestAccess.BoneOf(SEntMan, Arm()).Comp;
            Assert.That(bone.BoneIntegrity, Is.EqualTo(bone.IntegrityCap));
            Assert.That(bone.BoneSeverity, Is.EqualTo(BoneSeverity.Normal));
            Assert.That(Traumas.HasWoundableTrauma(Arm(), TraumaSystem.BoneDamage), Is.False);
        }));
    }
}
