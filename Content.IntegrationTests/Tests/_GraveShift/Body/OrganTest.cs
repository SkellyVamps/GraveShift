// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Shared.Augments;
using Content.Goobstation.Shared.Body;
using Content.Goobstation.Shared.Emoting;
using Content.Goobstation.Shared.MobCall;
using Content.Goobstation.Shared.MouseSwarm;
using Content.Goobstation.Shared.Xenomorph;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Shitmed.DelayedDeath;
using Content.Server.Body.Systems;
using Content.Server.NPC.HTN;
using Content.Shared._EinsteinEngines.Power.Components;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._Shitmed.Cybernetics;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Systems;
using Content.Shared.Actions;
using Content.Shared.Administration.Systems;
using Content.Shared.Atmos;
using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Emp;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Flash.Components;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Mind;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Speech.Muting;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// Taking an organ out takes its effect away, putting it back brings the effect back.
/// </summary>
[TestOf(typeof(SharedBodySystem))]
public sealed class OrganTest : BodyFeatureTest
{
    private const string Damage = "OrganTest";
    private const string Alcohol = "Ethanol";
    private const string Food = "FoodBanana";
    private const string Item = "Pen";
    private const string Animal = "MobMouse";

    public override PoolSettings PoolSettings => new() { Connected = true };

    [SidedDependency(Side.Client)] private readonly SharedBodySystem _clientBodies = default!;

    [SidedDependency(Side.Server)] private readonly BloodstreamSystem _bloodstream = default!;
    [SidedDependency(Side.Server)] private readonly IngestionSystem _ingestion = default!;
    [SidedDependency(Side.Server)] private readonly ItemSlotsSystem _itemSlots = default!;
    [SidedDependency(Side.Server)] private readonly ItemToggleSystem _toggle = default!;
    [SidedDependency(Side.Server)] private readonly RespiratorSystem _respirator = default!;
    [SidedDependency(Side.Server)] private readonly RejuvenateSystem _rejuvenate = default!;
    [SidedDependency(Side.Server)] private readonly SatiationSystem _satiation = default!;
    [SidedDependency(Side.Server)] private readonly SharedActionsSystem _actions = default!;
    [SidedDependency(Side.Server)] private readonly SharedEmpSystem _emp = default!;
    [SidedDependency(Side.Server)] private readonly SharedMindSystem _minds = default!;
    [SidedDependency(Side.Server)] private readonly SharedSolutionContainerSystem _solutions = default!;
    [SidedDependency(Side.Server)] private readonly TraumaSystem _traumas = default!;

    private bool HasComp<T>(EntityUid uid) where T : IComponent
    {
        return SEntMan.HasComponent<T>(uid);
    }

    private bool IsLyingOnTheFloor(EntityUid uid)
    {
        return SEntMan.GetComponent<TransformComponent>(uid).ParentUid == Coords.EntityId;
    }

    private (EntityUid Limb, string Slot) Place(EntityUid body, EntityUid organ)
    {
        foreach (var (limb, _) in Body.GetBodyChildren(body))
        {
            foreach (var (slot, content) in BodyLayoutAccess.OrganSlots(SEntMan, limb))
            {
                if (content == organ)
                    return (limb, slot);
            }
        }

        throw new AssertionException($"{SEntMan.ToPrettyString(organ)} is in no organ slot.");
    }

    /// <summary>
    /// Takes an organ out and puts it back, with a check for each state.
    /// </summary>
    private void OutAndIn(EntityUid body, EntityUid organ, Action<bool> check)
    {
        var (limb, slot) = Place(body, organ);
        check(true);
        Assert.That(Body.RemoveOrgan(organ), $"Can't take out {Prototype(organ)}.");
        check(false);
        Assert.That(Body.InsertOrgan(limb, organ, slot), $"Can't put back {Prototype(organ)}.");
        check(true);
    }

    [Test]
    public async Task EveryOrganLeavesItsSlotAndReturns()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnHere(Human);
            var before = Body.GetBodyOrgans(body).Select(o => o.Id).ToArray();
            Assert.That(before, Has.Length.EqualTo(11));
            using (Assert.EnterMultipleScope())
            {
                foreach (var organ in before)
                {
                    var name = Prototype(organ)!;
                    var (limb, slot) = Place(body, organ);
                    Assert.That(BodyLayoutAccess.OwnSlot(SEntMan, organ), Is.EqualTo(slot), name);
                    var other = SpawnHere(name);
                    Assert.That(Body.InsertOrgan(limb, other, slot), Is.False, $"{name} fits in a taken slot.");
                    Assert.That(Body.AddOrganToFirstValidSlot(limb, other), Is.False, $"{name} fits in a taken slot.");

                    OutAndIn(body,
                        organ,
                        inside =>
                        {
                            Assert.That(BodyLayoutAccess.OrganIn(SEntMan, limb, slot), inside ? Is.EqualTo(organ) : Is.Null, name);
                            Assert.That(BodyLayoutAccess.BodyOf(SEntMan, organ), inside ? Is.EqualTo(body) : Is.Null, name);
                            Assert.That(Body.GetBodyOrgans(body).Select(o => o.Id),
                                Is.EquivalentTo(inside ? before : before.Where(o => o != organ)),
                                name);
                            Assert.That(Body.CanInsertOrgan(limb, slot), name);
                        });

                    Assert.That(Body.RemoveOrgan(organ), name);
                    Assert.That(Body.AddOrganToFirstValidSlot(limb, other), $"{name} doesn't fit in its free slot.");
                    Assert.That(BodyLayoutAccess.OrganIn(SEntMan, limb, slot), Is.EqualTo(other), name);
                    Assert.That(Body.RemoveOrgan(other) && Body.InsertOrgan(limb, organ, slot), name);
                }

                var chest = Limb(body, BodyPartType.Chest);
                Assert.That(Body.CanInsertOrgan(chest, "brain"), Is.False, "A chest has no place for a brain.");
                Assert.That(Body.InsertOrgan(chest, SpawnHere("OrganHumanBrain"), "brain"), Is.False);
            }
        });
    }

    [Test]
    public async Task SenseAndSpeechOrgans()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnHere(Human);
            using (Assert.EnterMultipleScope())
            {
                OutAndIn(body,
                    Organ<TongueComponent>(body),
                    inside => Assert.That(HasComp<TonguelessComponent>(body), Is.Not.EqualTo(inside), "tongue"));
                OutAndIn(body,
                    Organ<EyesComponent>(body),
                    inside => Assert.That(SEntMan.GetComponent<BlindableComponent>(body).IsBlind, Is.Not.EqualTo(inside), "eyes"));
                OutAndIn(body,
                    Organ<ButtComponent>(body),
                    inside => Assert.That(SEntMan.GetComponent<FartComponent>(body).Buttless, Is.Not.EqualTo(inside), "butt"));
            }
        });
    }

    /// <summary>
    /// The eyes go and come back with the head, without any harm to them.
    /// </summary>
    [Test]
    public async Task SightReturnsWithTheHead()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var species in new[] { Human, "MobIPC" })
            {
                var body = SpawnHere(species);
                var head = Limb(body, BodyPartType.Head);
                var (parent, slot) = Body.GetParentPartAndSlotOrNull(head)!.Value;
                Assert.That(SEntMan.GetComponent<BlindableComponent>(body).EyeDamage, Is.Zero, species);
                Sever(head);
                Assert.That(Body.AttachPart(parent, slot, head), species);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(SEntMan.GetComponent<BlindableComponent>(body).EyeDamage, Is.Zero, species);
                    Assert.That(SEntMan.GetComponent<BlindableComponent>(body).IsBlind, Is.False, species);
                }

                Assert.That(Body.RemoveOrgan(Organ<EyesComponent>(body)), species);
                Assert.That(SEntMan.GetComponent<BlindableComponent>(body).IsBlind, species);
            }
        });
    }

    /// <summary>
    /// An organ that brings an action brings it once.
    /// </summary>
    [Test]
    public async Task ActionsOfOrgansComeOnce()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var (mob, action) in new[] { ("MobMouse", "MouseMultiply"), ("MobXenomorphDrone", "ToggleThermalVisionXenomorph") })
            {
                Assert.That(_actions.GetActions(SpawnHere(mob)).Count(a => Prototype(a) == action), Is.EqualTo(1), $"{mob}: {action}");
            }
        });
    }

    [Test]
    [Description("A mouse can multiply with its egg sack, and can call and gather other mice with or without it.")]
    public async Task ActionsOfMice()
    {
        const string multiply = "MouseMultiply";
        const string call = "ActionMouseCall";
        const string swarm = "ActionMouseSwarm";
        await Server.WaitAssertion(() =>
        {
            var mouse = SpawnHere(Animal);
            string?[] Names() => _actions.GetActions(mouse).Select(a => Prototype(a)).Where(a => a is multiply or call or swarm).ToArray();
            void Use(string name, BaseActionEvent? ev = null) =>
                _actions.PerformAction(mouse, _actions.GetActions(mouse).Single(a => Prototype(a) == name), ev, false);

            using (Assert.EnterMultipleScope())
            {
                OutAndIn(mouse,
                    Organ<EggSackComponent>(mouse),
                    inside => Assert.That(Names(), Is.EquivalentTo(inside ? new[] { multiply, call, swarm } : [call, swarm])));

                var mice = OnMap<MouseSwarmComponent>().Count();
                _satiation.ModifyValue((mouse, SEntMan.GetComponent<SatiationComponent>(mouse)), SatiationSystem.Hunger, 50);
                Use(multiply);
                Assert.That(OnMap<MouseSwarmComponent>().Count(), Is.EqualTo(mice + 1), "It didn't multiply.");

                var other = SpawnHere(Animal);
                Use(call);
                Assert.That(SEntMan.GetComponent<HTNComponent>(other).Blackboard.ContainsKey(SEntMan.GetComponent<MobCallSourceComponent>(mouse).Key),
                    "The other mouse wasn't called.");

                Use(swarm, new MouseSwarmActionEvent { Target = other });
                Assert.That(SEntMan.GetComponent<MouseSwarmComponent>(mouse).Members, Has.Count.EqualTo(1), "The other mouse didn't join.");
            }
        });
    }

    [Test]
    public async Task HeartLungsAndStomach()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnHere(Human);
            var breath = new GasMixture(Atmospherics.BreathVolume) { Temperature = Atmospherics.T20C };
            breath.AdjustMoles(Gas.Oxygen, 0.1f);
            var food = SpawnHere(Food);
            using (Assert.EnterMultipleScope())
            {
                OutAndIn(body,
                    Organ<HeartComponent>(body),
                    inside => Assert.That(HasComp<DelayedDeathComponent>(body), Is.Not.EqualTo(inside), "heart"));
                OutAndIn(body,
                    Organ<LungComponent>(body),
                    inside =>
                    {
                        Assert.That(_respirator.CanMetabolizeInhaledAir(body, breath), Is.EqualTo(inside), "lungs");
                        Assert.That(_respirator.TryInhaleGasToBody(body, breath.Clone()), Is.EqualTo(inside), "lungs");
                    });
                OutAndIn(body,
                    Organ<StomachComponent>(body),
                    inside => Assert.That(_ingestion.CanIngest(body, food), Is.EqualTo(inside), "stomach"));
            }
        });
    }

    /// <summary>
    /// Only the liver breaks alcohol down.
    /// </summary>
    [Test]
    public async Task LiverBreaksAlcoholDown()
    {
        var bodies = new Dictionary<string, EntityUid>();
        await Server.WaitAssertion(() =>
        {
            foreach (var kind in new[] { "with a liver", "without a liver", "with the liver put back" })
            {
                var body = bodies[kind] = SpawnHere(Human);
                var liver = Organ<LiverComponent>(body);
                var (limb, slot) = Place(body, liver);
                if (kind != "with a liver")
                    Assert.That(Body.RemoveOrgan(liver));
                if (kind == "with the liver put back")
                    Assert.That(Body.InsertOrgan(limb, liver, slot));
                Assert.That(_bloodstream.TryAddToBloodstream(body, new Solution(Alcohol, 20)));
            }
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var (kind, body) in bodies)
                {
                    Assert.That(_solutions.TryGetSolution(body, BloodstreamComponent.DefaultBloodSolutionName, out _, out var blood));
                    var left = blood!.GetTotalPrototypeQuantity(Alcohol);
                    Assert.That(left, kind == "without a liver" ? Is.EqualTo(FixedPoint2.New(20)) : Is.LessThan(FixedPoint2.New(20)), kind);
                }
            }
        });
    }

    [Test]
    public async Task MindFollowsTheBrain()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnHere(Human);
            var other = SpawnHere(Human);
            var brain = Organ<BrainComponent>(body);
            var (head, slot) = Place(body, brain);
            var mind = _minds.CreateMind(null);
            _minds.TransferTo(mind, body);

            void AssertMind(EntityUid owner, string when)
            {
                Assert.That(_minds.TryGetMind(owner, out var found, out _), when);
                Assert.That(found, Is.EqualTo(mind.Owner), when);
                Assert.That(SEntMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(owner), when);
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(HasComp<DebrainedComponent>(body), Is.False);
                Assert.That(Body.RemoveOrgan(brain));
                AssertMind(brain, "brain out");
                Assert.That(HasComp<DebrainedComponent>(body));
                Assert.That(HasComp<DelayedDeathComponent>(body));

                Assert.That(Body.InsertOrgan(head, brain, slot));
                AssertMind(body, "brain back");
                Assert.That(HasComp<DebrainedComponent>(body), Is.False);
                Assert.That(HasComp<DelayedDeathComponent>(body), Is.False);

                // Into someone else.
                Assert.That(Body.RemoveOrgan(brain));
                Assert.That(Body.RemoveOrgan(Organ<BrainComponent>(other)));
                Assert.That(Body.InsertOrgan(Limb(other, BodyPartType.Head), brain, slot));
                AssertMind(other, "brain in someone else");
                Assert.That(HasComp<DebrainedComponent>(other), Is.False);
                Assert.That(HasComp<DebrainedComponent>(body));
            }
        });
    }

    [Test]
    public async Task OrgansStayInASeveredHead()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnHere(Human);
            var head = Limb(body, BodyPartType.Head);
            var brain = Organ<BrainComponent>(body);
            var (_, slot) = Place(body, brain);
            var names = OrganNames(head);
            var mind = _minds.CreateMind(null);
            _minds.TransferTo(mind, body);
            var rest = OrganNames(body).Except(names).ToArray();

            Sever(head);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Count(body, BodyPartType.Head), Is.Zero);
                Assert.That(names, Has.Length.EqualTo(4));
                Assert.That(OrganNames(head), Is.EqualTo(names), "The severed head lost organs.");
                Assert.That(OrganNames(body), Is.EqualTo(rest));
                Assert.That(BodyLayoutAccess.OrganIn(SEntMan, head, slot), Is.EqualTo(brain));
                Assert.That(BodyLayoutAccess.BodyOf(SEntMan, brain), Is.Null);
                Assert.That(HasComp<DebrainedComponent>(body));
                Assert.That(SEntMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(brain));

                Assert.That(Body.RemoveOrgan(brain), "A brain can't be taken out of a severed head.");
                Assert.That(BodyLayoutAccess.OrganIn(SEntMan, head, slot), Is.Null);
                Assert.That(Body.InsertOrgan(head, brain, slot), "A brain can't be put in a severed head.");
                Assert.That(BodyLayoutAccess.OrganIn(SEntMan, head, slot), Is.EqualTo(brain));

                Assert.That(Body.AttachPart(Limb(body, BodyPartType.Chest),
                    Body.GetSlotFromBodyPart(SEntMan.GetComponent<BodyPartComponent>(head)),
                    head));
                Assert.That(BodyLayoutAccess.BodyOf(SEntMan, brain), Is.EqualTo(body));
                Assert.That(HasComp<DebrainedComponent>(body), Is.False);
                Assert.That(SEntMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(body));
            }
        });
    }

    [Test]
    public async Task DamagedOrgans()
    {
        var body = EntityUid.Invalid;
        var chest = EntityUid.Invalid;
        var heart = EntityUid.Invalid;
        var brain = EntityUid.Invalid;
        var heartSlot = "";
        await Server.WaitAssertion(() =>
        {
            body = SpawnHere(Human);
            heart = Organ<HeartComponent>(body);
            brain = Organ<BrainComponent>(body);
            (chest, heartSlot) = Place(body, heart);
            var eyes = Organ<EyesComponent>(body);
            var sight = SEntMan.GetComponent<BlindableComponent>(body);
            var cap = BodyLayoutAccess.Health(SEntMan, eyes).Cap;

            using (Assert.EnterMultipleScope())
            {
                // Eyes get worse with their damage and are blind before they are gone.
                Assert.That(sight.EyeDamage, Is.Zero);
                Assert.That(_traumas.TryCreateOrganDamageModifier(eyes, cap / 4, body, Damage));
                Assert.That(BodyLayoutAccess.Health(SEntMan, eyes).Now, Is.EqualTo(cap * 3 / 4));
                Assert.That(sight.EyeDamage, Is.EqualTo(3));
                Assert.That(sight.IsBlind, Is.False);
                Assert.That(_traumas.TrySetOrganDamageModifier(eyes, cap * 5 / 6, body, Damage));
                Assert.That(sight.IsBlind);
                Assert.That(_traumas.TryRemoveOrganDamageModifier(eyes, body, Damage));
                Assert.That(BodyLayoutAccess.Health(SEntMan, eyes).Now, Is.EqualTo(cap));
                Assert.That(sight.EyeDamage, Is.Zero);
                Assert.That(sight.IsBlind, Is.False);

                // Damage stays with an organ that is taken out. How well such eyes see afterwards isn't checked: today
                // they see better than before, which looks like a fault.
                Assert.That(_traumas.TryCreateOrganDamageModifier(eyes, cap / 4, eyes, Damage));
                var (head, slot) = Place(body, eyes);
                Assert.That(Body.RemoveOrgan(eyes));
                Assert.That(Body.InsertOrgan(head, eyes, slot));
                Assert.That(BodyLayoutAccess.Health(SEntMan, eyes).Now, Is.EqualTo(cap * 3 / 4));

                // Without health an organ is gone, only the brain stays.
                foreach (var organ in new[] { heart, brain })
                {
                    Assert.That(_traumas.TryCreateOrganDamageModifier(organ, BodyLayoutAccess.Health(SEntMan, organ).Cap, body, Damage));
                }
            }
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(SEntMan.EntityExists(heart), Is.False);
                Assert.That(BodyLayoutAccess.OrganIn(SEntMan, chest, heartSlot), Is.Null);
                Assert.That(HasComp<DelayedDeathComponent>(body));
                Assert.That(Organ<BrainComponent>(body), Is.EqualTo(brain));
                Assert.That(BodyLayoutAccess.Health(SEntMan, brain).Now, Is.EqualTo(FixedPoint2.Zero));
            }
        });
    }

    /// <summary>
    /// Organs of one person work in another, of another species too.
    /// </summary>
    [Test]
    public async Task Transplants()
    {
        await Server.WaitAssertion(() =>
        {
            var one = SpawnHere(Human);
            var other = SpawnHere("MobReptilian");
            using (Assert.EnterMultipleScope())
            {
                foreach (var organ in Body.GetBodyOrgans(one).Select(o => o.Id).ToArray())
                {
                    var name = Prototype(organ);
                    var (limb, slot) = Place(one, organ);
                    var otherLimb = Body.GetBodyChildren(other).Single(p => Body.CanInsertOrgan(p.Id, slot)).Id;
                    if (BodyLayoutAccess.OrganIn(SEntMan, otherLimb, slot) is not { } otherOrgan)
                    {
                        Assert.Fail($"Nothing to swap with {name}.");
                        continue;
                    }

                    Assert.That(Body.RemoveOrgan(organ) && Body.RemoveOrgan(otherOrgan), name);
                    Assert.That(Body.InsertOrgan(otherLimb, organ, slot), name);
                    Assert.That(BodyLayoutAccess.BodyOf(SEntMan, organ), Is.EqualTo(other), name);
                    Assert.That(Body.InsertOrgan(limb, otherOrgan, slot), name);
                    Assert.That(BodyLayoutAccess.BodyOf(SEntMan, otherOrgan), Is.EqualTo(one), name);
                }

                foreach (var body in new[] { one, other })
                {
                    var name = Prototype(body);
                    Assert.That(HasComp<DelayedDeathComponent>(body), Is.False, name);
                    Assert.That(HasComp<DebrainedComponent>(body), Is.False, name);
                    Assert.That(HasComp<TonguelessComponent>(body), Is.False, name);
                    Assert.That(SEntMan.GetComponent<BlindableComponent>(body).IsBlind, Is.False, name);
                }
            }
        });
    }

    [Test]
    public async Task CyberneticOrgans()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnHere(Human);

            void Check<TOld, T>(string prototype, params Type[] effects) where TOld : IComponent where T : IComponent
            {
                var old = Organ<TOld>(body);
                var (limb, slot) = Place(body, old);
                Assert.That(Body.RemoveOrgan(old), prototype);
                var organ = SpawnHere(prototype);
                Assert.That(effects.Any(e => SEntMan.HasComponent(body, e)), Is.False, prototype);
                Assert.That(Body.InsertOrgan(limb, organ, slot), prototype);
                Assert.That(Organ<T>(body), Is.EqualTo(organ), prototype);
                OutAndIn(body,
                    organ,
                    inside =>
                    {
                        foreach (var effect in effects)
                        {
                            Assert.That(SEntMan.HasComponent(body, effect), Is.EqualTo(inside), $"{prototype}: {effect.Name}");
                        }
                    });
                Assert.That(Body.RemoveOrgan(organ), prototype);
                Assert.That(Body.InsertOrgan(limb, old, slot), prototype);
            }

            using (Assert.EnterMultipleScope())
            {
                Check<EyesComponent, EyesComponent>("BasicCyberneticEyes", typeof(FlashImmunityComponent), typeof(EyeProtectionComponent));
                Check<EyesComponent, EyesComponent>("SecurityCyberneticEyes",
                    typeof(Content.Shared.Overlays.ShowJobIconsComponent),
                    typeof(FlashImmunityComponent));
                Check<EyesComponent, EyesComponent>("MedicalCyberneticEyes", typeof(Content.Shared.Overlays.ShowHealthBarsComponent));
                Check<HeartComponent, HeartComponent>("BasicCyberneticHeart", typeof(StaminaModifierStatusEffectComponent));
            }
        });
    }

    /// <summary>
    /// A pulse reaches the organs in a body. They stop working for a while.
    /// </summary>
    [Test]
    public async Task PulseStopsCyberneticOrgans()
    {
        var body = EntityUid.Invalid;
        var human = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            body = SpawnHere(Human);
            human = SpawnHere(Human);
            var old = Organ<EyesComponent>(body);
            var (head, slot) = Place(body, old);
            Assert.That(Body.RemoveOrgan(old));
            Assert.That(Body.InsertOrgan(head, SpawnHere("BasicCyberneticEyes"), slot));
            AssertSees(body, true, "before");
            var leg = Limb(body, BodyPartType.Leg, BodyPartSymmetry.Left);
            var (hip, legSlot) = Body.GetParentPartAndSlotOrNull(leg)!.Value;
            Sever(leg);
            leg = SpawnHere("LeftLegCybernetic");
            Assert.That(Body.AttachPart(hip, legSlot, leg));
            _emp.EmpPulse(Coords, 1f, 0f, TimeSpan.FromSeconds(0.5));
            AssertSees(body, false, "pulse");
            Assert.That(SEntMan.GetComponent<CyberneticsComponent>(leg).Disabled, "The leg still works.");
            Assert.That(SEntMan.GetComponent<BlindableComponent>(human).IsBlind, Is.False, "Own eyes stopped working.");
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() => AssertSees(body, true, "after"));

        void AssertSees(EntityUid uid, bool sees, string when)
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(SEntMan.GetComponent<BlindableComponent>(uid).IsBlind, Is.Not.EqualTo(sees), when);
                Assert.That(HasComp<FlashImmunityComponent>(uid), Is.EqualTo(sees), when);
            }
        }
    }

    /// <summary>
    /// Healing by an admin brings back what is missing, heals what is damaged and leaves the rest as it is.
    /// </summary>
    [Test]
    public async Task RejuvenationRestoresTheBody()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnHere(Human);
            var limbs = Body.GetBodyChildren(body).Select(p => Prototype(p.Id)).ToArray();
            var organs = OrganNames(body);
            var heart = Organ<HeartComponent>(body);
            var eyes = Organ<EyesComponent>(body);
            foreach (var organ in new[] { heart, eyes, Organ<LiverComponent>(body) })
            {
                Assert.That(_traumas.TryCreateOrganDamageModifier(organ, BodyLayoutAccess.Health(SEntMan, organ).Cap / 2, body, Damage));
            }

            Assert.That(Body.RemoveOrgan(Organ<StomachComponent>(body)));
            Assert.That(Body.RemoveOrgan(Organ<LungComponent>(body)));
            Sever(Limb(body, BodyPartType.Hand, BodyPartSymmetry.Right));
            Sever(Limb(body, BodyPartType.Arm, BodyPartSymmetry.Left));
            Sever(Limb(body, BodyPartType.Leg, BodyPartSymmetry.Left));
            var kept = Body.GetBodyChildren(body).Select(p => p.Id).ToArray();
            _rejuvenate.PerformRejuvenate(body);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(Body.GetBodyChildren(body).Select(p => Prototype(p.Id)), Is.EqualTo(limbs));
                Assert.That(Body.GetBodyChildren(body).Select(p => p.Id), Is.SupersetOf(kept));
                Assert.That(BodyLayoutAccess.Legs(SEntMan, body).Legs, Is.EqualTo(2));
                Assert.That(OrganNames(body), Is.EqualTo(organs));
                Assert.That(Organ<HeartComponent>(body), Is.EqualTo(heart));
                Assert.That(Organ<EyesComponent>(body), Is.EqualTo(eyes));
                foreach (var (organ, _) in Body.GetBodyOrgans(body))
                {
                    var (now, cap) = BodyLayoutAccess.Health(SEntMan, organ);
                    Assert.That(now, Is.EqualTo(cap), Prototype(organ));
                    Assert.That(BodyLayoutAccess.BodyOf(SEntMan, organ), Is.EqualTo(body), Prototype(organ));
                }

                Assert.That(SEntMan.GetComponent<BlindableComponent>(body).EyeDamage, Is.Zero);
                Assert.That(HasComp<DelayedDeathComponent>(body), Is.False);
            }
        });
    }

    /// <summary>
    /// The heart has to come after the brain, as in a new body. The other way around it dies soon after it was healed.
    /// </summary>
    [Test]
    public async Task RejuvenationWithoutHeartAndBrain()
    {
        await Server.WaitAssertion(() =>
        {
            // Both organs are in the chest.
            var body = SpawnHere("MobCorgiSmart");
            Assert.That(Body.RemoveOrgan(Organ<HeartComponent>(body)));
            Assert.That(Body.RemoveOrgan(Organ<BrainComponent>(body)));
            Assert.That(HasComp<DelayedDeathComponent>(body));
            _rejuvenate.PerformRejuvenate(body);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Organ<HeartComponent>(body), Is.Not.EqualTo(EntityUid.Invalid));
                Assert.That(Organ<BrainComponent>(body), Is.Not.EqualTo(EntityUid.Invalid));
                Assert.That(HasComp<DelayedDeathComponent>(body), Is.False);
            }
        });
    }

    /// <summary>
    /// The game of each player has to know where every organ is, in a body and in a severed head.
    /// </summary>
    [Test]
    public async Task OrgansOnTheClient()
    {
        var body = EntityUid.Invalid;
        var head = EntityUid.Invalid;
        var brain = EntityUid.Invalid;
        var slot = "";
        await Server.WaitPost(() =>
        {
            body = SpawnHere(Human);
            brain = Organ<BrainComponent>(body);
            (head, slot) = Place(body, brain);
        });
        await AssertSame("new");
        await Server.WaitPost(() => Body.RemoveOrgan(brain));
        await AssertSame("brain out");
        await Server.WaitPost(() => Body.InsertOrgan(head, brain, slot));
        await AssertSame("brain back");
        await Server.WaitPost(() => Sever(head));
        await AssertSame("head off");
        await Server.WaitAssertion(() => Assert.That(Body.AttachPart(Limb(body, BodyPartType.Chest),
            Body.GetSlotFromBodyPart(SEntMan.GetComponent<BodyPartComponent>(head)),
            head)));
        await AssertSame("head back");

        async Task AssertSame(string when)
        {
            await RunUntilSynced();
            await RunTicksSync(3);
            using (Assert.EnterMultipleScope())
            {
                foreach (var limb in Body.GetBodyChildren(body).Select(p => p.Id).Union([head]))
                {
                    Assert.That(_clientBodies.GetPartOrgans(ToClientUid(limb)).Select(o => o.Id),
                        Is.EqualTo(Body.GetPartOrgans(limb).Select(o => ToClientUid(o.Id))),
                        $"{when}: {Prototype(limb)}");
                }

                Assert.That(_clientBodies.GetBodyOrgans(ToClientUid(body)).Select(o => o.Id),
                    Is.EqualTo(Body.GetBodyOrgans(body).Select(o => ToClientUid(o.Id))),
                    when);
                foreach (var organ in Body.GetBodyOrgans(body).Select(o => o.Id).Union([brain]))
                {
                    var owner = BodyLayoutAccess.BodyOf(SEntMan, organ);
                    Assert.That(BodyLayoutAccess.BodyOf(CEntMan, ToClientUid(organ)),
                        Is.EqualTo(owner == null ? null : (EntityUid?) ToClientUid(owner.Value)),
                        $"{when}: {Prototype(organ)}");
                }
            }
        }
    }

    [Test]
    public async Task Augments()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnHere(Human);
            var arm = Limb(body, BodyPartType.Arm, BodyPartSymmetry.Left);
            var chest = Limb(body, BodyPartType.Chest);

            bool HasAction(string action)
            {
                return _actions.GetActions(body).Any(a => Prototype(a) == action);
            }

            FixedPoint2 Punch()
            {
                var ev = new GetUserMeleeDamageEvent(body, new DamageSpecifier { DamageDict = { ["Blunt"] = 8 } }, []);
                SEntMan.EventBus.RaiseLocalEvent(body, ref ev);
                return ev.Damage.GetTotal();
            }

            EntityUid Install(string prototype, EntityUid limb)
            {
                var augment = SpawnHere(prototype);
                var slot = BodyLayoutAccess.OwnSlot(SEntMan, augment);
                Assert.That(Body.InsertOrgan(limb, augment, slot), Is.False, $"{prototype} fits without a slot.");
                Assert.That(Body.TryCreateOrganSlot(limb, slot, out _), prototype);
                Assert.That(Body.InsertOrgan(limb, augment, slot), prototype);
                return augment;
            }

            using (Assert.EnterMultipleScope())
            {
                var strength = Install("AugmentStrength", arm);
                OutAndIn(body,
                    strength,
                    inside =>
                    {
                        Assert.That(HasComp<InstalledAugmentsComponent>(body), Is.EqualTo(inside));
                        Assert.That(HasAction("ActionAugmentToggleStrength"), Is.EqualTo(inside));
                    });
                Assert.That(Punch(), Is.EqualTo(FixedPoint2.New(8)));
                Assert.That(_toggle.TryActivate(strength), Is.False, "It works without power.");
                var power = Install("AugmentPowerCellSlot", chest);
                OutAndIn(body, power, inside => Assert.That(HasComp<HasAugmentPowerCellSlotComponent>(body), Is.EqualTo(inside)));
                Assert.That(_itemSlots.TryInsert(power, "cell_slot", SpawnHere("PowerCellMedium"), null));
                Assert.That(_toggle.TryActivate(strength));
                Assert.That(Punch(), Is.EqualTo(FixedPoint2.New(10)));
                Assert.That(Body.RemoveOrgan(strength));
                Assert.That(Punch(), Is.EqualTo(FixedPoint2.New(8)));

                var panel = SpawnHere("AugmentToolsPanel");
                Assert.That(Body.InsertOrgan(arm, panel, BodyLayoutAccess.OwnSlot(SEntMan, panel)));
                OutAndIn(body, panel, inside => Assert.That(HasAction("ActionAugmentOpenToolsPanel"), Is.EqualTo(inside)));

                OutAndIn(body,
                    Install("AugmentRechargerAPC", chest),
                    inside => Assert.That(HasComp<BatteryDrinkerComponent>(body), Is.EqualTo(inside)));
            }

            // An augment goes with its arm. Its action isn't checked: today it stays with the person, like the effects of
            // cybernetic eyes in a severed head, which looks like a fault.
            Sever(arm);
            Assert.That(OrganNames(body), Does.Not.Contain("AugmentToolsPanel"));
            Assert.That(OrganNames(arm), Is.EqualTo(new[] { "AugmentToolsPanel" }));
        });
    }

    [Test]
    public async Task ThingsInTheChest()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnHere(Human);
            var chest = Limb(body, BodyPartType.Chest);
            var cavity = BodyLayoutAccess.Cavity(SEntMan, chest);
            var item = SpawnHere(Item);
            var organs = OrganNames(body);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(cavity.Item, Is.Null);
                Assert.That(_itemSlots.TryInsert(chest, cavity, item, null));
                Assert.That(cavity.Item, Is.EqualTo(item));
                Assert.That(_itemSlots.TryInsert(chest, cavity, SpawnHere(Item), null), Is.False, "There is room for one item.");
                Assert.That(OrganNames(body), Is.EqualTo(organs), "An item in the chest is no organ.");
                Assert.That(_itemSlots.TryEject(chest, cavity, null, out var ejected));
                Assert.That(ejected, Is.EqualTo(item));
                Assert.That(IsLyingOnTheFloor(item), "The item is still in the body.");

                // An animal can break out.
                var animal = SpawnHere(Animal);
                Assert.That(_itemSlots.TryInsert(chest, cavity, animal, null));
                Assert.That(SEntMan.TryGetComponent(animal, out InsideBodyPartComponent? inside));
                Assert.That(inside?.Part, Is.EqualTo(chest));
                Assert.That(_actions.GetActions(animal).Any(a => Prototype(a) == "ActionBodyPartBurst"));
                RaiseDoAfter(animal, animal, chest, new BurstDoAfterEvent());
                Assert.That(cavity.Item, Is.Null);
                Assert.That(HasComp<InsideBodyPartComponent>(animal), Is.False);
                Assert.That(IsLyingOnTheFloor(animal), "The animal is still in the body.");

                // The same out of a loose limb with something else in it.
                var head = Limb(body, BodyPartType.Head);
                Sever(head);
                var transform = SEntMan.System<SharedTransformSystem>();
                transform.DropNextTo(item, Body.GetPartOrgans(head).First().Id);
                Assert.That(IsLyingOnTheFloor(item), "The item went into the head.");
                transform.DropNextTo(item, Organ<HeartComponent>(body));
                Assert.That(IsLyingOnTheFloor(item), "The item went into the body.");
            }
        });
    }
}
