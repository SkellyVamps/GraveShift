// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Shared.Autosurgeon;
using Content.Goobstation.Shared.Changeling.Actions;
using Content.Goobstation.Shared.Changeling.Components;
using Content.Goobstation.Shared.Devil;
using Content.Goobstation.Shared.Emoting;
using Content.Goobstation.Shared.LimbGnawing;
using Content.Goobstation.Shared.MantisBlades;
using Content.Goobstation.Shared.Shadowling;
using Content.Goobstation.Shared.Shadowling.Components.Abilities.Ascension;
using Content.Goobstation.Shared.Slasher.Components;
using Content.Goobstation.Shared.SlimeRegrowth;
using Content.Goobstation.Shared.SmartLinkImplant;
using Content.Goobstation.Shared.Xenobiology;
using Content.Goobstation.Server.Changeling;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._White.Xenomorphs.FaceHugger;
using Content.Server._White.Xenomorphs.Infection;
using Content.Server.Cloning;
using Content.Server.Zombies;
using Content.Shared._Goobstation.Wizard;
using Content.Shared._Shitcode.Heretic.Components;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._White.Xenomorphs;
using Content.Shared._White.Xenomorphs.Infection;
using Content.Shared._White.Xenomorphs.Larva;
using Content.Shared.Actions.Components;
using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Cloning;
using Content.Shared.Damage;
using Content.Shared.EntityEffects;
using Content.Shared.EntityEffects.Effects.Body;
using Content.Shared.FixedPoint;
using Content.Shared.Heretic;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Magic.Events;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Zombies;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// What antagonists, spells and devices do to limbs and organs. Only that part of them is checked here.
/// </summary>
[TestOf(typeof(SharedBodySystem))]
public sealed class AntagonistBodyTest : BodyFeatureTest
{
    private static readonly ProtoId<CloningSettingsPrototype> CloneSettings = "CloningPod";

    private const string Alcohol = "Ethanol";
    private const string Slime = "MobSlimePerson";
    private const string PlainAction = "ActionBodyPartBurst";

    [SidedDependency(Side.Server)] private readonly BloodstreamSystem _bloodstream = default!;
    [SidedDependency(Side.Server)] private readonly ChangelingEggSystem _eggs = default!;
    [SidedDependency(Side.Server)] private readonly CloningSystem _cloning = default!;
    [SidedDependency(Side.Server)] private readonly FaceHuggerSystem _faceHuggers = default!;
    [SidedDependency(Side.Server)] private readonly MobStateSystem _mobStates = default!;
    [SidedDependency(Side.Server)] private readonly SharedEntityEffectsSystem _effects = default!;
    [SidedDependency(Side.Server)] private readonly SharedInteractionSystem _interactions = default!;
    [SidedDependency(Side.Server)] private readonly SharedMindSystem _minds = default!;
    [SidedDependency(Side.Server)] private readonly SharedSolutionContainerSystem _solutions = default!;
    [SidedDependency(Side.Server)] private readonly ZombieSystem _zombies = default!;

    private string?[] LimbNames(EntityUid body)
    {
        return Body.GetBodyChildren(body).Select(p => Prototype(p.Id)).Order().ToArray();
    }

    private void Raise<T>(EntityUid on, T ev) where T : notnull
    {
        SEntMan.EventBus.RaiseLocalEvent(on, (object) ev);
    }

    private Entity<ActionComponent> Action()
    {
        var action = SpawnHere(PlainAction);
        return (action, SEntMan.GetComponent<ActionComponent>(action));
    }

    [Test]
    public async Task SlasherThinksWithItsChest()
    {
        await Server.WaitAssertion(() =>
        {
            var slasher = SpawnHere(Human);
            SEntMan.EnsureComponent<SlasherComponent>(slasher);
            var chest = Limb(slasher, BodyPartType.Chest);
            var brain = Organ<BrainComponent>(slasher);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Body.GetPartOrgans(chest).Select(o => o.Id), Does.Contain(brain));
                var mind = _minds.CreateMind(null);
                _minds.TransferTo(mind, slasher);
                Sever(Limb(slasher, BodyPartType.Head));
                Assert.That(Count(slasher, BodyPartType.Head), Is.Zero);
                Assert.That(SEntMan.HasComponent<DebrainedComponent>(slasher), Is.False);
                Assert.That(SEntMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(slasher));
            }
        });
    }

    /// <summary>
    /// Every fourth hit takes an arm or a leg, the thirteenth the head.
    /// </summary>
    [Test]
    public async Task SlasherMassacre()
    {
        await Server.WaitAssertion(() =>
        {
            var slasher = SpawnHere(Human);
            var victim = SpawnHere(Human);
            var machete = SpawnHere("SlasherMachete");
            SEntMan.EnsureComponent<SlasherMassacreUserComponent>(slasher).Active = true;
            using (Assert.EnterMultipleScope())
            {
                for (var hit = 1; hit <= 13; hit++)
                {
                    Raise(machete, new MeleeHitEvent([victim], slasher, machete, new DamageSpecifier(), null, Coords));
                    Assert.That(Count(victim, BodyPartType.Arm) + Count(victim, BodyPartType.Leg), Is.EqualTo(4 - hit / 4), $"hit {hit}");
                    Assert.That(Count(victim, BodyPartType.Head), Is.EqualTo(hit < 13 ? 1 : 0), $"hit {hit}");
                }

                Assert.That(Count(victim, BodyPartType.Hand), Is.EqualTo(Count(victim, BodyPartType.Arm)));
                Assert.That(Count(victim, BodyPartType.Foot), Is.EqualTo(Count(victim, BodyPartType.Leg)));
            }
        });
    }

    [Test]
    [Description("Today the foot of a leg that the devil takes is left on the floor, which may be a fault. Only the loss of the leg is checked.")]
    public async Task DevilContractsTakeParts()
    {
        var body = EntityUid.Invalid;
        var brain = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            body = SpawnHere(Human);
            brain = Organ<BrainComponent>(body);
            var organs = Body.GetBodyOrgans(body).Count();
            using (Assert.EnterMultipleScope())
            {
                for (var left = 1; left >= 0; left--)
                {
                    SEntMan.EventBus.RaiseEvent(EventSource.Local, new DevilContractLoseHandEvent { Target = body });
                    Assert.That(Count(body, BodyPartType.Hand), Is.EqualTo(left));
                    Assert.That(Count(body, BodyPartType.Arm), Is.EqualTo(2));
                    SEntMan.EventBus.RaiseEvent(EventSource.Local, new DevilContractLoseLegEvent { Target = body });
                    Assert.That(Count(body, BodyPartType.Leg), Is.EqualTo(left));
                    Assert.That(Count(body, BodyPartType.Foot), Is.EqualTo(left));
                }

                // The brain is never taken.
                for (var left = organs - 1; left >= 1; left--)
                {
                    SEntMan.EventBus.RaiseEvent(EventSource.Local, new DevilContractLoseOrganEvent { Target = body });
                    Assert.That(Body.GetBodyOrgans(body).Count(), Is.EqualTo(left));
                }

                SEntMan.EventBus.RaiseEvent(EventSource.Local, new DevilContractLoseOrganEvent { Target = body });
                Assert.That(Body.GetBodyOrgans(body).Select(o => o.Id), Is.EqualTo(new[] { brain }));
            }
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(OnMap<SurgicalOrganComponent>(), Is.EqualTo(new[] { brain }), "The devil keeps what he takes.");
            var limbs = OnMap<BodyPartComponent>().Except(Body.GetBodyChildren(body).Select(p => p.Id));
            Assert.That(limbs.Select(l => SEntMan.GetComponent<BodyPartComponent>(l).PartType),
                Is.All.EqualTo(BodyPartType.Foot),
                "The devil keeps what he takes.");
        });
    }

    [Test]
    [Description("Today a leg from an autosurgeon comes without a foot, which may be a fault. What matters is that the old foot goes with the old leg.")]
    public async Task Autosurgeons()
    {
        var body = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            body = SpawnHere(Human);

            void Use(string autosurgeon)
            {
                var device = SpawnHere(autosurgeon);
                RaiseDoAfter(device, device, body, new AutoSurgeonDoAfterEvent());
            }

            using (Assert.EnterMultipleScope())
            {
                var oldLeg = Limb(body, BodyPartType.Leg, BodyPartSymmetry.Right);
                Use("AutosurgeonRightSpeedLeg");
                var legs = Body.GetBodyChildrenOfType(body, BodyPartType.Leg).Select(l => Prototype(l.Id));
                Assert.That(legs, Is.EquivalentTo(new[] { "SpeedRightLeg", "LeftLegHuman" }));
                Assert.That(BodyLayoutAccess.Legs(SEntMan, body).Legs, Is.EqualTo(2));
                Assert.That(SEntMan.EntityExists(oldLeg), "The old leg is gone.");
                Assert.That(Body.GetBodyPartChildren(oldLeg).Select(p => Prototype(p.Id)),
                    Is.EqualTo(new[] { "RightLegHuman", "RightFootHuman" }));
                Assert.That(Body.GetBodyChildrenOfType(body, BodyPartType.Foot).Select(f => Prototype(f.Id)), Is.EqualTo(new[] { "LeftFootHuman" }));

                var oldHeart = Organ<HeartComponent>(body);
                Use("AutosurgeonBerserker");
                Assert.That(Prototype(Organ<HeartComponent>(body)), Is.EqualTo("SyndicateBerserkerHeart"));
                Assert.That(SEntMan.EntityExists(oldHeart), "The old heart is gone.");
                Assert.That(BodyLayoutAccess.BodyOf(SEntMan, oldHeart), Is.Null);

                var arm = Limb(body, BodyPartType.Arm, BodyPartSymmetry.Right);
                Use("AutosurgeonRightMantisBlade");
                Assert.That(Limb(body, BodyPartType.Arm, BodyPartSymmetry.Right), Is.EqualTo(arm));
                Assert.That(SEntMan.HasComponent<MantisBladeArmComponent>(arm));
                Assert.That(SEntMan.HasComponent<MantisBladeUserComponent>(body));
                Assert.That(SEntMan.HasComponent<MantisBladeArmComponent>(Limb(body, BodyPartType.Arm, BodyPartSymmetry.Left)), Is.False);

                Use("AutosurgeonSmartLink");
                var hands = Body.GetBodyChildrenOfType(body, BodyPartType.Hand).Select(h => Prototype(h.Id));
                Assert.That(hands, Is.EquivalentTo(new[] { "SmartlinkRightHand", "SmartlinkLeftHand" }));
                foreach (var (id, _) in Body.GetBodyChildrenOfType(body, BodyPartType.Arm))
                {
                    Assert.That(SEntMan.HasComponent<SmartLinkArmComponent>(id));
                }

                Assert.That(SEntMan.HasComponent<SmartLinkComponent>(body));
                Assert.That(Body.GetBodyChildren(body).Count(), Is.EqualTo(10));
                Sever(arm);
            }
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<MantisBladeUserComponent>(body), Is.False, "The blade is still there without its arm."));
    }

    /// <summary>
    /// Someone who uses the heart of a demon gets it in the place of the own one, and can't get rid of it.
    /// </summary>
    [Test]
    public async Task DemonHeart()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnHere(Human);
            var oldHeart = Organ<HeartComponent>(body);
            var heart = SpawnHere("OrganMagicSlaughterHeart");
            Raise(heart, new UseInHandEvent(body));
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Organ<HeartComponent>(body), Is.EqualTo(heart));
                Assert.That(BodyLayoutAccess.BodyOf(SEntMan, heart), Is.EqualTo(body));
                Assert.That(BodyLayoutAccess.BodyOf(SEntMan, oldHeart), Is.Null);
                Assert.That(Body.TryRemoveOrgan(heart), Is.False);
                Assert.That(Organ<HeartComponent>(body), Is.EqualTo(heart));
            }
        });
    }

    /// <summary>
    /// Slimes tear a corpse apart piece by piece from its far ends until no body is left. The pieces lie around.
    /// </summary>
    [Test]
    public async Task EatenCorpse()
    {
        await Server.WaitAssertion(() =>
        {
            var slime = SpawnHere("MobSlimeXenobioBaby");
            var body = SpawnHere(Human);
            _mobStates.ChangeMobState(body, MobState.Dead);
            var all = Pieces();
            var head = Limb(body, BodyPartType.Head);
            var brain = Organ<BrainComponent>(body);
            var ears = Organ<EarsComponent>(body);
            using (Assert.EnterMultipleScope())
            {
                var bites = new List<string>();
                for (var pieces = Pieces(); pieces.Count > 1 && bites.Count < 20; pieces = Pieces())
                {
                    RaiseDoAfter(slime, slime, body, new EatCorpseDoAfterEvent());
                    bites.Add(string.Join('+', pieces.Except(Pieces()).Select(Prototype)));
                }

                Assert.That(bites,
                    Is.EqualTo(new[]
                    {
                        // They don't want the brain, the ears and the appendix, so that those go with the limb.
                        "OrganHumanTongue", "OrganHumanEyes", "HeadHuman+OrganHumanBrain+OrganHumanEars",
                        "LeftHandHuman", "LeftArmHuman", "RightHandHuman", "RightArmHuman",
                        "LeftFootHuman", "LeftLegHuman", "RightFootHuman", "RightLegHuman",
                        "Butt", "OrganHumanKidneys", "OrganHumanLiver", "OrganHumanStomach", "GroinHuman+OrganHumanAppendix",
                        "OrganHumanLungs", "OrganHumanHeart",
                    }));
                Assert.That(Body.GetBodyChildren(body).Select(p => p.Component.PartType), Is.EqualTo(new[] { BodyPartType.Chest }));
                RaiseDoAfter(slime, slime, body, new EatCorpseDoAfterEvent());
                Assert.That(!SEntMan.EntityExists(body) || SEntMan.IsQueuedForDeletion(body), "The corpse is still there.");
                Assert.That(all.Where(p => Prototype(p) != "ChestHuman").Where(p => !SEntMan.EntityExists(p) || SEntMan.IsQueuedForDeletion(p)),
                    Is.Empty,
                    "Pieces are gone.");
                Assert.That(Body.GetPartOrgans(head).Select(o => o.Id), Is.EqualTo(new[] { brain, ears }));
            }

            List<EntityUid> Pieces()
            {
                return Body.GetBodyChildren(body).Select(p => p.Id).Concat(Body.GetBodyOrgans(body).Select(o => o.Id)).ToList();
            }
        });
    }

    [Test]
    public async Task GnawedCorpse()
    {
        await Server.WaitAssertion(() =>
        {
            var mouse = SpawnHere("MobMouse");
            var body = SpawnHere(Human);
            RaiseDoAfter(mouse, mouse, body, new LimbGnawDoAfterEvent());
            Assert.That(Body.GetBodyChildren(body).Count(), Is.EqualTo(11), "A mouse gnaws the living.");

            _mobStates.ChangeMobState(body, MobState.Dead);
            using (Assert.EnterMultipleScope())
            {
                foreach (var type in new[] { BodyPartType.Hand, BodyPartType.Foot, BodyPartType.Arm, BodyPartType.Leg })
                {
                    for (var left = 1; left >= 0; left--)
                    {
                        RaiseDoAfter(mouse, mouse, body, new LimbGnawDoAfterEvent());
                        Assert.That(Count(body, type), Is.EqualTo(left), $"{type}");
                    }
                }

                Assert.That(Body.GetBodyChildren(body).Count(), Is.EqualTo(3));
                Assert.That(OnMap<BodyPartComponent>().Count(), Is.GreaterThanOrEqualTo(11), "Gnawed limbs are left on the floor.");
            }
        });
    }

    [Test]
    public async Task SlimeRegrowth()
    {
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var type in new[] { BodyPartType.Arm, BodyPartType.Hand, BodyPartType.Leg, BodyPartType.Foot })
                {
                    var slime = SpawnHere(Slime);
                    var limbs = LimbNames(slime);
                    var organs = OrganNames(slime);
                    var blood = _bloodstream.GetBloodLevel(slime);
                    RaiseDoAfter(slime, slime, slime, new SlimeRegrowLimbDoAfterEvent());
                    Assert.That(_bloodstream.GetBloodLevel(slime), Is.EqualTo(blood), "Growing nothing costs blood.");

                    // It grows one limb at a time, with what belongs on it.
                    Sever(Limb(slime, type, BodyPartSymmetry.Left));
                    Sever(Limb(slime, type, BodyPartSymmetry.Right));
                    var lost = limbs.Length - LimbNames(slime).Length;
                    Assert.That(lost, Is.EqualTo(type is BodyPartType.Arm or BodyPartType.Leg ? 4 : 2), $"{type}");
                    RaiseDoAfter(slime, slime, slime, new SlimeRegrowLimbDoAfterEvent());
                    Assert.That(LimbNames(slime), Has.Length.EqualTo(limbs.Length - lost / 2), $"{type}");
                    Assert.That(Count(slime, type), Is.EqualTo(1), $"{type}");
                    Assert.That(OrganNames(slime), Is.EqualTo(organs), $"{type}");
                    Assert.That(_bloodstream.GetBloodLevel(slime), Is.LessThan(blood), $"{type}");
                }
            }
        });
    }

    /// <summary>
    /// The face hugger leaves an embryo in the chest, which becomes a larva that breaks out.
    /// </summary>
    [Test]
    public async Task XenomorphLarva()
    {
        var body = EntityUid.Invalid;
        var chest = EntityUid.Invalid;
        var cured = EntityUid.Invalid;
        var organs = 0;
        await Server.WaitAssertion(() =>
        {
            body = SpawnHere(Human);
            chest = Limb(body, BodyPartType.Chest);
            organs = Body.GetBodyOrgans(body).Count();
            cured = SpawnHere(Human);
            foreach (var victim in new[] { body, cured })
            {
                var hugger = SpawnHere("MobXenomorphFaceHugger");
                var comp = SEntMan.GetComponent<FaceHuggerComponent>(hugger);
                comp.Active = true;
                Assert.That(_faceHuggers.TryEquipFaceHugger(hugger, victim, comp));
                comp.InfectIn = TimeSpan.FromTicks(1);
            }
        });
        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Body.GetBodyOrgans(body).Count(), Is.EqualTo(organs + 1));
                Assert.That(Body.GetPartOrgans(chest).Select(o => Prototype(o.Id)), Does.Contain("XenomorphInfection"));
                Assert.That(SEntMan.HasComponent<XenomorphInfectedComponent>(body));

                // A surgeon can take it out.
                Assert.That(SEntMan.HasComponent<XenomorphInfectedComponent>(cured));
                Assert.That(Body.RemoveOrgan(Organ<XenomorphInfectionComponent>(cured)));
                Assert.That(SEntMan.HasComponent<XenomorphInfectedComponent>(cured), Is.False);
            }

            var infection = SEntMan.GetComponent<XenomorphInfectionComponent>(Organ<XenomorphInfectionComponent>(body));
            infection.GrowthStage = infection.MaxGrowthStage - 1;
            infection.GrowProb = 1;
            infection.NextPointsAt = TimeSpan.Zero;
        });
        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            var larva = OnMap<XenomorphLarvaComponent>().Single();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(OrganNames(body), Does.Not.Contain("XenomorphInfection"), "The embryo is still there.");
                Assert.That(Body.GetParentPartOrNull(larva), Is.EqualTo(chest));
                Assert.That(_interactions.CanAccess(larva, chest));
                foreach (var other in new[] { body, Limb(body, BodyPartType.Arm), Organ<HeartComponent>(body) })
                {
                    Assert.That(_interactions.CanAccess(larva, other), Is.False, $"The larva reaches {Prototype(other)}.");
                    Assert.That(other == body || !_interactions.CanAccess(body, other), $"The body reaches into itself for {Prototype(other)}.");
                }

                RaiseDoAfter(larva, larva, body, new LarvaBurstDoAfterEvent());
                Assert.That(Body.GetParentPartOrNull(larva), Is.Null);
                Assert.That(SEntMan.GetComponent<TransformComponent>(larva).ParentUid, Is.EqualTo(SEntMan.GetComponent<TransformComponent>(body).ParentUid), "The larva is still in the body.");
                Assert.That(SEntMan.HasComponent<XenomorphLarvaVictimComponent>(body), Is.False);
                Assert.That(Body.GetBodyChildren(body).Count(), Is.EqualTo(11));
            }
        });
    }

    /// <summary>
    /// Regeneration brings limbs and organs back, stasis only organs.
    /// </summary>
    [Test]
    public async Task ChangelingHealing()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var regenerate in new[] { true, false })
            {
                var body = SpawnHere(Human);
                var limbs = LimbNames(body);
                var organs = OrganNames(body);
                if (regenerate)
                    SEntMan.EnsureComponent<ChangelingRegenerateComponent>(body);
                else
                    SEntMan.EnsureComponent<ChangelingStasisComponent>(body);

                Sever(Limb(body, BodyPartType.Arm, BodyPartSymmetry.Left));
                Assert.That(Body.RemoveOrgan(Organ<LungComponent>(body)));
                Assert.That(Body.RemoveOrgan(Organ<TongueComponent>(body)));
                if (regenerate)
                    Raise(body, new ChangelingRegenerateEvent());
                else
                {
                    Raise(body, new ChangelingStasisEvent());
                    Assert.That(_mobStates.IsDead(body));
                    Raise(body, new ChangelingStasisEvent());
                    Assert.That(_mobStates.IsAlive(body));
                }

                var name = regenerate ? "regeneration" : "stasis";
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(OrganNames(body), Is.EqualTo(organs), name);
                    Assert.That(LimbNames(body),
                        Is.EqualTo(regenerate ? limbs : limbs.Except(["LeftArmHuman", "LeftHandHuman"]).ToArray()),
                        name);
                }
            }
        });
    }

    /// <summary>
    /// The ways to gib someone that an antagonist has: organs are left except from the voiceless.
    /// </summary>
    [Test]
    public async Task GibbedByAntagonists()
    {
        await Server.WaitAssertion(() =>
        {
            void Check(string by, bool leavesOrgans, Action<EntityUid> gib)
            {
                var body = SpawnHere(Human);
                var organs = Body.GetBodyOrgans(body).Select(o => o.Id).ToArray();
                gib(body);
                Assert.That(!SEntMan.EntityExists(body) || SEntMan.IsQueuedForDeletion(body), $"{by} doesn't gib.");
                var left = organs.Count(o => SEntMan.EntityExists(o)
                    && !SEntMan.IsQueuedForDeletion(o)
                    && SEntMan.GetComponent<TransformComponent>(o).ParentUid == Coords.EntityId);
                Assert.That(left, Is.EqualTo(leavesOrgans ? organs.Length : 0), by);
            }

            using (Assert.EnterMultipleScope())
            {
                Check("changeling egg",
                    true,
                    body => _eggs.Cycle(body, new ChangelingEggComponent { active = true, lingMind = EntityUid.Invalid }));
                Check("wizard's smite",
                    true,
                    body => SEntMan.EventBus.RaiseEvent(EventSource.Local,
                        new SmiteSpellEvent { Performer = SpawnHere(Human), Target = body, Action = Action() }));
                Check("death of a ghoul", true, body => KillGhoul(body, true));
                Check("death of a voiceless ghoul", false, body => KillGhoul(body, false));
                Check("shadowling",
                    true,
                    body =>
                    {
                        var shadowling = SpawnHere(Human);
                        SEntMan.EnsureComponent<ShadowlingAnnihilateComponent>(shadowling);
                        Raise(shadowling, new AnnihilateEvent { Performer = shadowling, Target = body });
                    });
            }

            void KillGhoul(EntityUid body, bool drop)
            {
                SEntMan.EnsureComponent<GhoulComponent>(body).DropOrgansOnDeath = drop;
                _mobStates.ChangeMobState(body, MobState.Dead);
            }
        });
    }

    [Test]
    public async Task HereticBodies()
    {
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                // On the path of blades nobody takes your limbs.
                var body = SpawnHere(Human);
                var arm = Limb(body, BodyPartType.Arm);
                SEntMan.EventBus.RaiseEvent(EventSource.Local, new HereticChampionStanceEvent { Heretic = body });
                Sever(arm);
                Assert.That(Count(body, BodyPartType.Arm), Is.EqualTo(2));
                SEntMan.EventBus.RaiseEvent(EventSource.Local, new HereticChampionStanceEvent { Heretic = body, Negative = true });
                Sever(arm);
                Assert.That(Count(body, BodyPartType.Arm), Is.EqualTo(1));

                // The flesh heretic has another stomach, which doesn't need the own one.
                var stomach = Organ<StomachComponent>(body);
                Assert.That(Body.GetBodyOrganEntityComps<StomachComponent>(body).Single().Owner, Is.EqualTo(stomach));
                SEntMan.EnsureComponent<FleshPassiveComponent>(body);
                Assert.That(Body.RemoveOrgan(stomach));
                var other = Body.GetBodyOrganEntityComps<StomachComponent>(body).Single().Owner;
                Assert.That(other, Is.Not.EqualTo(stomach));
                Assert.That(Body.GetBodyOrgans(body).Select(o => o.Id), Does.Not.Contain(other), "The other stomach is no organ of the body.");
            }
        });
    }

    [Test]
    public async Task ZombieKeepsItsBodyButDigestsNothing()
    {
        var zombie = EntityUid.Invalid;
        var human = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            var body = SpawnHere(Human);
            var limbs = LimbNames(body);
            var organs = OrganNames(body);
            Sever(Limb(body, BodyPartType.Arm, BodyPartSymmetry.Left));
            _zombies.ZombifyEntity(body);
            zombie = OnMap<ZombieComponent>().Single();
            human = SpawnHere(Human);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(LimbNames(zombie), Is.EqualTo(limbs));
                Assert.That(OrganNames(zombie), Is.EqualTo(organs));
                Assert.That(_bloodstream.TryAddToBloodstream(zombie, new Solution(Alcohol, 20)));
                Assert.That(_bloodstream.TryAddToBloodstream(human, new Solution(Alcohol, 20)));
            }
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            FixedPoint2 Left(EntityUid body)
            {
                Assert.That(_solutions.TryGetSolution(body, BloodstreamComponent.DefaultBloodSolutionName, out _, out var blood));
                return blood!.GetTotalPrototypeQuantity(Alcohol);
            }

            Assert.That(Left(zombie), Is.EqualTo(FixedPoint2.New(20)));
            Assert.That(Left(human), Is.LessThan(FixedPoint2.New(20)));
        });
    }

    /// <summary>
    /// A clone has the body of its species, whatever the original has lost.
    /// </summary>
    [Test]
    public async Task ClonesAreWhole()
    {
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var species in new[] { Human, "MobReptilian", Slime })
                {
                    var body = SpawnHere(species);
                    var limbs = LimbNames(body);
                    var organs = OrganNames(body);
                    Sever(Limb(body, BodyPartType.Leg, BodyPartSymmetry.Left));
                    Assert.That(Body.RemoveOrgan(Organ<StomachComponent>(body)), species);
                    var coords = SEntMan.System<SharedTransformSystem>().ToMapCoordinates(Coords);
                    Assert.That(_cloning.TryCloning(body, coords, CloneSettings, out var clone), species);
                    Assert.That(LimbNames(clone!.Value), Is.EqualTo(limbs), species);
                    Assert.That(OrganNames(clone.Value), Is.EqualTo(organs), species);
                }
            }
        });
    }

    /// <summary>
    /// The wizard's fart spell tears arms and legs off those who have nothing to answer it with.
    /// </summary>
    [Test]
    public async Task SpellThatTearsLimbs()
    {
        await Server.WaitAssertion(() =>
        {
            var wizard = SpawnHere(Human);
            var prepared = SpawnHere(Human);
            var body = SpawnHere(Human);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Body.RemoveOrgan(Organ<ButtComponent>(body)));
                SEntMan.EventBus.RaiseEvent(EventSource.Local,
                    new RathenEvent { Performer = wizard, Action = Action(), LimbTearChance = 1f });
                Assert.That(Body.GetBodyChildren(wizard).Count(), Is.EqualTo(11));
                Assert.That(Body.GetBodyChildren(prepared).Count(), Is.EqualTo(11));
                Assert.That(Body.GetBodyChildren(body).Select(p => p.Component.PartType),
                    Is.EquivalentTo(new[] { BodyPartType.Chest, BodyPartType.Groin, BodyPartType.Head }));
            }
        });
    }

    /// <summary>
    /// The effect that chemicals and smites use to take organs or limbs.
    /// </summary>
    [Test]
    public async Task EffectThatTakesOrgans()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnHere(Human);
            var organs = OrganNames(body);
            using (Assert.EnterMultipleScope())
            {
                _effects.TryApplyEffect(body, new RemoveOrgans { Categories = ["Lungs", "heart"], ExcludedCategories = ["heart"] });
                Assert.That(OrganNames(body), Is.EqualTo(organs.Except(["OrganHumanLungs"])));
                _effects.TryApplyEffect(body, new RemoveOrgans { PartTypes = [BodyPartType.Hand], MaxCount = 1 });
                Assert.That(Count(body, BodyPartType.Hand), Is.EqualTo(1));
                _effects.TryApplyEffect(body, new RemoveOrgans { PartTypes = [BodyPartType.Hand] });
                Assert.That(Count(body, BodyPartType.Hand), Is.Zero);
                Assert.That(Count(body, BodyPartType.Arm), Is.EqualTo(2));
            }
        });
    }
}
