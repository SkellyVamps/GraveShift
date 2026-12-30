// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server.Changeling;
using Content.Goobstation.Server.StationEvents.Metric.Components;
using Content.Goobstation.Shared.Changeling.Actions;
using Content.Goobstation.Shared.Changeling.Components;
using Content.Goobstation.Shared.SlaughterDemon;
using Content.Goobstation.Shared.SlaughterDemon.Systems;
using Content.Goobstation.Shared.Wraith.Components.Mobs;
using Content.Goobstation.Shared.Wraith.Events;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._GraveShift.Body;
using Content.Server._Goobstation.Wizard.Systems;
using Content.Server.Fluids.EntitySystems;
using Content.Server.Heretic.Ritual;
using Content.Server.NPC.HTN;
using Content.Server.Zombies;
using Content.Client._Shitmed.Medical.Surgery.Wounds;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Events;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.Forensics.Components;
using Content.Shared.Forensics.Systems;
using Content.Shared.Heretic.Prototypes;
using Content.Shared.Interaction.Events;
using Content.Shared.Kitchen.Components;
using Content.Shared.Medical;
using Content.Shared.Mobs.Systems;
using Content.Shared.Zombies;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Species;

/// <summary>
/// Vulpkanin have sulfur blood. Medicine and everybody who lives on blood deal with it like with that of a human.
/// </summary>
[TestOf(typeof(BloodstreamSystem))]
public sealed class VulpkaninBloodTest : BodyFeatureTest
{
    private static readonly ProtoId<ReagentPrototype> Sulfur = "SulfurBlood";
    private static readonly ProtoId<ReagentPrototype> HumanBlood = "Blood";
    private static readonly ProtoId<ReagentPrototype> ZombieBlood = "ZombieBlood";
    private static readonly ProtoId<ReagentPrototype> ChangelingBlood = "BloodChangeling";
    private static readonly ProtoId<ReagentPrototype> Drink = "BeastBlood";
    private static readonly EntProtoId Vulpkanin = "MobVulpkanin";

    [SidedDependency(Side.Server)] private readonly BloodstreamSystem _blood = default!;
    [SidedDependency(Side.Server)] private readonly ForensicsSystem _forensics = default!;
    [SidedDependency(Side.Server)] private readonly MobStateSystem _mobStates = default!;
    [SidedDependency(Side.Server)] private readonly PuddleSystem _puddles = default!;
    [SidedDependency(Side.Server)] private readonly SanguineStrikeSystem _sanguine = default!;
    [SidedDependency(Side.Server)] private readonly SharedBloodCrawlSystem _crawl = default!;
    [SidedDependency(Side.Server)] private readonly SharedSolutionContainerSystem _solutions = default!;
    [SidedDependency(Side.Server)] private readonly ZombieSystem _zombies = default!;

    private float InBlood(EntityUid uid, ProtoId<ReagentPrototype> reagent)
    {
        return MedicinePatients.GetInBlood(SEntMan, uid, reagent);
    }

    /// <summary>
    /// How much of its own blood a body has.
    /// </summary>
    private float OwnBlood(EntityUid uid)
    {
        var own = SEntMan.GetComponent<BloodstreamComponent>(uid).BloodReferenceSolution.Contents[0];
        return InBlood(uid, own.Reagent.Prototype);
    }

    private EntityUid SpawnWithout(string prototype, float blood)
    {
        var uid = SpawnHere(prototype);
        Assert.That(_blood.TryModifyBloodLevel(uid, -FixedPoint2.New(blood)));
        return uid;
    }

    private void Raise<T>(EntityUid on, T ev) where T : notnull
    {
        SEntMan.EventBus.RaiseLocalEvent(on, (object) ev);
    }

    /// <summary>
    /// Ends the use of an item on somebody, without the wait.
    /// </summary>
    private void Use<T>(EntityUid item, EntityUid user, EntityUid target, EntityUid raiseOn, T ev) where T : SimpleDoAfterEvent
    {
        ev.DoAfter = new Content.Shared.DoAfter.DoAfter(0, new DoAfterArgs(SEntMan, user, TimeSpan.Zero, ev, raiseOn, target, item), TimeSpan.Zero);
        SEntMan.EventBus.RaiseLocalEvent(raiseOn, ev);
    }

    private EntityUid[] Puddles()
    {
        return OnMap<PuddleComponent>().Where(p => !SEntMan.IsQueuedForDeletion(p)).ToArray();
    }

    /// <summary>
    /// A puddle that a hurt Vulpkanin leaves.
    /// </summary>
    private EntityUid BleedPuddle()
    {
        var hurt = SpawnHere(Vulpkanin);
        Assert.That(_blood.TryBleedOut(hurt, 20));
        SEntMan.DeleteEntity(hurt);
        return Puddles().Single();
    }

    private bool OnBlood(EntityUid crawler)
    {
        return _crawl.IsStandingOnBlood((crawler, SEntMan.GetComponent<BloodCrawlComponent>(crawler)));
    }

    private EntityUid Spill(ProtoId<ReagentPrototype> reagent)
    {
        Assert.That(_puddles.TrySpillAt(Coords, new Solution(reagent, 20), out var puddle, sound: false));
        return puddle;
    }

    [Test]
    [Description("Blood, limbs and organs hold sulfur blood and nothing of a human's.")]
    public async Task WholeBody()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnHere(Vulpkanin);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(InBlood(body, Sulfur), Is.EqualTo(600));
                Assert.That(InBlood(body, HumanBlood), Is.Zero);
                Assert.That(_blood.GetBloodLevel(body), Is.EqualTo(1));

                var limbs = Body.GetBodyChildren(body).Select(p => p.Id).ToArray();
                Assert.That(limbs, Has.Length.EqualTo(11));
                foreach (var limb in limbs)
                {
                    var name = Prototype(limb);
                    Assert.That(SEntMan.GetComponent<ExtractableComponent>(limb).JuiceSolution!.GetTotalPrototypeQuantity(Sulfur).Float(), Is.EqualTo(10), name);
                }

                foreach (var piece in limbs.Concat(Body.GetBodyOrgans(body).Select(o => o.Id)))
                {
                    var name = Prototype(piece);
                    if (SEntMan.TryGetComponent(piece, out ExtractableComponent? extractable) && extractable.JuiceSolution is { } juice)
                        Assert.That(juice.ContainsPrototype(HumanBlood), Is.False, name);

                    foreach (var (_, solution) in _solutions.EnumerateSolutions(piece))
                    {
                        Assert.That(solution.Comp.Solution.ContainsPrototype(HumanBlood), Is.False, name);
                    }
                }
            }
        });
    }

    [Test]
    [RunOnSide(Side.Client)]
    [Description("The wounds of a Vulpkanin have the colour of its blood.")]
    public void WoundColour()
    {
        var colour = CProtoMan.Index(Sulfur).SubstanceColor;
        var limbs = CProtoMan.EnumeratePrototypes<EntityPrototype>()
            .Where(p => !p.Abstract && p.TryComp<BodyPartComponent>(out var part, CEntMan.ComponentFactory) && part.Species == "Vulpkanin")
            .ToArray();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(limbs, Has.Length.EqualTo(11));
            foreach (var limb in limbs)
            {
                Assert.That(limb.TryComp<WoundableVisualsComponent>(out var visuals, CEntMan.ComponentFactory), limb.ID);
                Assert.That(Color.FromHex(visuals!.DamageOverlayGroups!["Brute"].Color), Is.EqualTo(colour), limb.ID);
            }
        }
    }

    [Test]
    [Description("A blood pack gives a Vulpkanin as much blood as a human.")]
    public async Task BloodPack()
    {
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var prototype in new[] { Vulpkanin.Id, Human })
                {
                    var patient = SpawnWithout(prototype, 100);
                    var pack = SpawnHere("Bloodpack");
                    Use(pack, patient, patient, patient, new HealingDoAfterEvent());
                    Assert.That(OwnBlood(patient), Is.EqualTo(530).Within(0.1), prototype);
                }
            }
        });
    }

    [TestCase("Saline")]
    [TestCase("Iron")]
    [Description("What makes the body form blood makes a Vulpkanin form its own.")]
    public async Task BloodFromMedicine(string medicine)
    {
        MedicinePatients patients = default!;
        var gained = new Dictionary<(string, bool), float>();
        var bodies = new Dictionary<(string, bool), EntityUid>();
        await Server.WaitAssertion(() =>
        {
            patients = MedicinePatients.CreateMap(SEntMan);
            foreach (var prototype in new[] { Vulpkanin.Id, Human })
            {
                foreach (var treated in new[] { true, false })
                {
                    var patient = patients.Spawn(prototype, 0);
                    _blood.TryModifyBloodLevel(patient, -200);
                    Assert.That(OwnBlood(patient), Is.EqualTo(400).Within(0.1));
                    if (treated)
                        Assert.That(patients.AddToBlood(patient, medicine, 10));
                    bodies[(prototype, treated)] = patient;
                }
            }
        });
        await RunSeconds(10);
        await Server.WaitAssertion(() =>
        {
            foreach (var (key, patient) in bodies)
            {
                gained[key] = OwnBlood(patient) - 400;
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(gained[(Vulpkanin, false)], Is.GreaterThan(0), "Blood doesn't come back on its own.");
                Assert.That(gained[(Vulpkanin, true)], Is.GreaterThan(gained[(Vulpkanin, false)] + 1), "The medicine does nothing.");
                Assert.That(gained[(Vulpkanin, true)], Is.EqualTo(gained[(Human, true)]).Within(20).Percent);
                Assert.That(InBlood(bodies[(Vulpkanin, true)], HumanBlood), Is.Zero);
            }

            patients.Clear();
        });
    }

    [Test]
    [Description("Blood drawn with a syringe helps somebody with the same blood and nobody else.")]
    public async Task Syringe()
    {
        await Server.WaitAssertion(() =>
        {
            var doctor = SpawnHere(Human);
            using (Assert.EnterMultipleScope())
            {
                foreach (var donorId in new[] { Vulpkanin.Id, Human })
                {
                    foreach (var patientId in new[] { Vulpkanin.Id, Human })
                    {
                        var donor = SpawnHere(donorId);
                        var patient = SpawnWithout(patientId, 100);
                        var syringe = SpawnHere("Syringe");

                        // A full syringe injects next.
                        Use(syringe, doctor, donor, syringe, new InjectorDoAfterEvent());
                        Assert.That(OwnBlood(donor), Is.EqualTo(585).Within(0.1));
                        Use(syringe, doctor, patient, syringe, new InjectorDoAfterEvent());
                        Assert.That(OwnBlood(patient), Is.EqualTo(donorId == patientId ? 515 : 500).Within(0.1), $"from {donorId} to {patientId}");
                    }
                }
            }
        });
    }

    [Test]
    [Description("The slaughter demon dives into the blood of a Vulpkanin and comes out of it, also a wizard who ate a heart.")]
    public async Task SlaughterDemon()
    {
        var demon = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            // The puddle covers the middle of its tile.
            var place = SEntMan.GetComponent<TransformComponent>(BleedPuddle()).Coordinates;
            demon = SEntMan.SpawnAtPosition("MobLesserSlaughterDemon", place);
            var wizard = SEntMan.SpawnAtPosition(Human, place);
            Raise(SpawnHere("OrganMagicSlaughterHeart"), new UseInHandEvent(wizard));
            using (Assert.EnterMultipleScope())
            {
                Assert.That(OnBlood(demon));
                Assert.That(OnBlood(wizard));
                SEntMan.DeleteEntity(Puddles().Single());
                var water = Spill("Water");
                Assert.That(OnBlood(demon), Is.False);
                Assert.That(OnBlood(wizard), Is.False);
                SEntMan.DeleteEntity(water);
                BleedPuddle();
            }

            Raise(demon, new BloodCrawlEvent());
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            var jaunt = OnMap<BloodCrawlComponent>().Single(uid => Prototype(uid) == "PolymorphBloodCrawlJaunt");
            Assert.That(SEntMan.GetComponent<TransformComponent>(demon).MapID, Is.Not.EqualTo(Map));
            Raise(jaunt, new BloodCrawlEvent());
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(demon).MapID, Is.EqualTo(Map), "The demon doesn't come out.");
        });
    }

    [Test]
    [Description("The plague rat eats the blood of a Vulpkanin.")]
    public async Task PlagueRat()
    {
        await Server.WaitAssertion(() =>
        {
            var puddle = BleedPuddle();
            var rat = SpawnHere("MobPlagueRatSmall");
            RaiseDoAfter(rat, rat, puddle, new EatFilthDoAfterEvent());
            using (Assert.EnterMultipleScope())
            {
                Assert.That(SEntMan.GetComponent<EatFilthComponent>(rat).FilthConsumed, Is.EqualTo(1));
                Assert.That(SEntMan.IsQueuedForDeletion(puddle));
                foreach (var prototype in SProtoMan.EnumeratePrototypes<EntityPrototype>())
                {
                    if (prototype.TryComp<EatFilthComponent>(out var eater, SEntMan.ComponentFactory)
                        && eater.AllowedReagents!.Contains(HumanBlood))
                        Assert.That(eater.AllowedReagents, Does.Contain(Sulfur), prototype.ID);
                }
            }
        });
    }

    [TestCase("BladeFlesh")]
    [TestCase("RawRitual")]
    [TestCase("LonelyRitual")]
    [Description("The rituals of flesh take the blood of a Vulpkanin like that of a human, but no other puddle.")]
    public async Task FleshRitual(string ritual)
    {
        await Server.WaitAssertion(() =>
        {
            var behavior = SProtoMan.Index<HereticRitualPrototype>(ritual).CustomBehaviors!.OfType<RitualReagentPuddleBehavior>().Single();
            var rune = SpawnHere("Crowbar");
            var args = new RitualData(rune, rune, default, ritual, SEntMan, null, 0);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(behavior.Execute(args, out var problem), Is.False);
                Assert.That(problem, Is.EqualTo("There is no Blood present."));

                var water = Spill("Water");
                Assert.That(behavior.Execute(args, out _), Is.False);
                SEntMan.DeleteEntity(water);

                foreach (var puddle in new Func<EntityUid>[] { BleedPuddle, () => Spill(HumanBlood) })
                {
                    var blood = puddle();
                    Assert.That(behavior.Execute(args, out problem), Is.True, problem);
                    behavior.Finalize(args);
                    Assert.That(SEntMan.IsQueuedForDeletion(blood));
                    SEntMan.DeleteEntity(blood);
                }
            }
        });
    }

    [Test]
    [Description("The sanguine strike of a wizard turns stolen blood into the own one, both ways.")]
    public async Task SanguineStrike()
    {
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var (wizardId, victimId) in new[] { (Human, Vulpkanin.Id), (Vulpkanin.Id, Human) })
                {
                    var wizard = SpawnWithout(wizardId, 100);
                    var victim = SpawnHere(victimId);
                    var foreign = victimId == Human ? HumanBlood : Sulfur;
                    _sanguine.BloodSteal(wizard, [victim], 50, null);
                    Assert.That(OwnBlood(victim), Is.EqualTo(550).Within(0.1), victimId);
                    Assert.That(OwnBlood(wizard), Is.EqualTo(550).Within(0.1), wizardId);
                    Assert.That(InBlood(wizard, foreign), Is.Zero, wizardId);
                }
            }
        });
    }

    [Test]
    [Description("A Vulpkanin that is a changeling has the blood of one, and gets it back by regeneration and stasis.")]
    public async Task Changeling()
    {
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var regenerate in new[] { true, false })
                {
                    var changeling = SpawnHere(Vulpkanin);
                    SEntMan.EnsureComponent<ChangelingIdentityComponent>(changeling);
                    if (regenerate)
                        SEntMan.EnsureComponent<ChangelingRegenerateComponent>(changeling);
                    else
                        SEntMan.EnsureComponent<ChangelingStasisComponent>(changeling);

                    Assert.That(InBlood(changeling, Sulfur), Is.Zero);
                    Assert.That(OwnBlood(changeling), Is.EqualTo(600).Within(0.1));

                    _blood.TryModifyBloodLevel(changeling, -200);
                    Assert.That(OwnBlood(changeling), Is.EqualTo(400).Within(0.1));
                    if (regenerate)
                        Raise(changeling, new ChangelingRegenerateEvent());
                    else
                    {
                        Raise(changeling, new ChangelingStasisEvent());
                        Assert.That(_mobStates.IsDead(changeling));
                        Raise(changeling, new ChangelingStasisEvent());
                        Assert.That(_mobStates.IsAlive(changeling));
                    }

                    Assert.That(InBlood(changeling, ChangelingBlood), Is.EqualTo(600).Within(0.1), regenerate ? "regeneration" : "stasis");
                    Assert.That(InBlood(changeling, Sulfur), Is.Zero);
                }
            }
        });
    }

    [Test]
    [Description("A Vulpkanin that is cured of being a zombie has its own blood again.")]
    public async Task Zombie()
    {
        await Server.WaitAssertion(() =>
        {
            _zombies.ZombifyEntity(SpawnHere(Vulpkanin));
            var zombie = OnMap<ZombieComponent>().Single();
            // It would attack those who stand next to it.
            SEntMan.RemoveComponent<HTNComponent>(zombie);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(InBlood(zombie, Sulfur), Is.Zero);
                Assert.That(InBlood(zombie, ZombieBlood), Is.EqualTo(600).Within(0.1));

                Assert.That(_zombies.UnZombify(zombie, zombie, null));
                Assert.That(InBlood(zombie, ZombieBlood), Is.Zero);
                Assert.That(InBlood(zombie, Sulfur), Is.EqualTo(600).Within(0.1));
                Assert.That(_blood.TryModifyBloodLevel(zombie, -100));
                Assert.That(_blood.TryModifyBloodLevel(zombie, 100));
                Assert.That(OwnBlood(zombie), Is.EqualTo(600).Within(0.1), "The blood doesn't grow back.");
            }
        });
    }

    [Test]
    [Description("A puddle of sulfur blood tells whose it is, and counts as a mess like that of other blood.")]
    public async Task Puddle()
    {
        await Server.WaitAssertion(() =>
        {
            var hurt = SpawnHere(Vulpkanin);
            var dna = SEntMan.GetComponent<DnaComponent>(hurt).DNA;
            Assert.That(dna, Is.Not.Null);
            Assert.That(_blood.TryBleedOut(hurt, 20));
            var puddle = Puddles().Single();
            Assert.That(_solutions.TryGetSolution(puddle, SEntMan.GetComponent<PuddleComponent>(puddle).SolutionName, out _, out var solution));
            var metric = new PuddleMetricComponent();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(solution!.Contents.Select(r => r.Reagent.Prototype).Distinct(), Is.EqualTo(new[] { Sulfur.Id }));
                Assert.That(_forensics.GetSolutionsDNA(puddle).Select(found => found.Item1), Does.Contain(dna));
                Assert.That(metric.Puddles[Sulfur], Is.EqualTo(metric.Puddles[HumanBlood]));
            }
        });
    }

    [Test]
    [Description("The drink that can be mixed from any blood can be mixed from this one.")]
    public async Task BeastBlood()
    {
        await Server.WaitAssertion(() =>
        {
            var beaker = SpawnHere("LargeBeaker");
            Assert.That(_solutions.TryGetSolution(beaker, "beaker", out var solution, out _));
            Assert.That(_solutions.TryAddSolution(solution!.Value, new Solution([new("Sake", 10), new("Stimulants", 10), new(Sulfur, 10)])));
            Assert.That(solution.Value.Comp.Solution.GetTotalPrototypeQuantity(Drink).Float(), Is.EqualTo(20));
        });
    }

    [Test]
    [Description("Only these things react to the blood of a human and not to that of a Vulpkanin. For anything new, decide which bloods it takes.")]
    public async Task HumanBloodOnly()
    {
        await Server.WaitAssertion(() =>
        {
            var things = SProtoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(p => p.TryComp<ReactiveComponent>(out var reactive, SEntMan.ComponentFactory)
                    && reactive.Reactions is { } reactions
                    && reactions.Any(r => r.Reagents is { } reagents && reagents.Contains(HumanBlood) && !reagents.Contains(Sulfur)))
                .Select(p => p.ID)
                .ToArray();
            var extracts = things.Where(id => id.EndsWith("SlimeExtract")).ToArray();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(extracts, Has.Length.EqualTo(21));
                Assert.That(things.Except(extracts), Is.EquivalentTo(new[] { "AbominationCube", "MobTomatoKiller" }));
            }
        });
    }
}
