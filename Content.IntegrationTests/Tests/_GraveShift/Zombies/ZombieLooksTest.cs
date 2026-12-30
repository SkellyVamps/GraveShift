// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Common.Zombies;
using Content.Goobstation.Shared.Sprinting;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._GraveShift.Body.Looks;
using Content.Server.Cloning;
using Content.Server.NPC.HTN;
using Content.Server.Zombies;
using Content.Shared._EinsteinEngines.Flight;
using Content.Shared._Goobstation.Wizard.Mutate;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Cloning;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Rejuvenate;
using Content.Shared.Zombies;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Zombies;

/// <summary>
/// A zombie looks like the person it was, in the colours of a zombie. A cure and a clone have the person's own look.
/// </summary>
[TestOf(typeof(ZombieSystem))]
public sealed class ZombieLooksTest : LooksTest
{
    private static readonly ProtoId<SpeciesPrototype> Human = "Human";
    private static readonly ProtoId<SpeciesPrototype> Reptilian = "Reptilian";
    private static readonly ProtoId<CloningSettingsPrototype> CloningPod = "CloningPod";
    private static readonly ProtoId<CloningSettingsPrototype> Illusion = "Illusion";
    private static readonly ProtoId<SpeciesPrototype> Harpy = "Harpy";
    private static readonly EntProtoId Mouse = "MobMouse";
    private static readonly EntProtoId Prosthetic = "LeftArmCybernetic";

    /// <summary>
    /// Bodies that never got a character profile, and at the end two with a random one.
    /// </summary>
    private static readonly EntProtoId[] WithoutProfile = ["MobHuman", "MobDwarf", "MobOni", "MobHarpy", "MobHumanSyndicateAgent", "MobHumanNukeOp"];

    private static readonly Color OtherSkin = Color.FromHex("#884422");

    [SidedDependency(Side.Server)] private readonly CloningSystem _cloning = default!;
    [SidedDependency(Side.Server)] private readonly MobStateSystem _mobState = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;
    [SidedDependency(Side.Server)] private readonly SharedVisualBodySystem _visual = default!;
    [SidedDependency(Side.Server)] private readonly ZombieSystem _zombies = default!;

    private EntityUid Person(ProtoId<SpeciesPrototype> id)
    {
        var species = SProtoMan.Index(id);
        return SpawnCharacter(DressedProfile(species, ChooseMarkings(species))
            .WithAge(species.MaxAge - 1)
            .WithHeight(species.MaxHeight)
            .WithWidth(species.MinWidth));
    }

    private Entity<ZombieComponent> Infect(EntityUid person)
    {
        var before = Zombies();
        _zombies.ZombifyEntity(person);
        var zombie = Zombies().Single(zombie => before.All(old => old.Owner != zombie.Owner));
        // It would attack those who stand next to it.
        SEntMan.RemoveComponent<HTNComponent>(zombie);
        return zombie;
    }

    private void Cure(EntityUid zombie)
    {
        var cured = new EntityUnZombifiedEvent(false);
        SEntMan.EventBus.RaiseLocalEvent(zombie, ref cured);
    }

    private List<Entity<ZombieComponent>> Zombies()
    {
        var found = new List<Entity<ZombieComponent>>();
        var query = SEntMan.AllEntityQueryEnumerator<ZombieComponent>();
        while (query.MoveNext(out var uid, out var zombie))
            found.Add((uid, zombie));
        return found;
    }

    private EntityUid Clone(EntityUid original, ProtoId<CloningSettingsPrototype> settings)
    {
        Assert.That(_cloning.TryCloning(original, _transform.GetMapCoordinates(original), settings, out var clone));
        return clone!.Value;
    }

    private EntityUid OrganOf(EntityUid body, string category)
    {
        return _visual.GetOrgans<VisualOrganComponent>(body).Single(organ => organ.Category == category).Organ;
    }

    private Color SkinOf(EntityUid body, string category)
    {
        return Humanoids.TakeLooks(body)!.Profiles[category].SkinColor;
    }

    /// <summary>
    /// Everything about the looks as text.
    /// </summary>
    private List<string> Describe(EntityUid body)
    {
        var looks = Humanoids.TakeLooks(body)!;
        List<string> lines = [$"{looks.Species} {looks.Sex} {looks.Gender} {looks.Age} {looks.Voice} {looks.Height} {looks.Width}"];
        lines.AddRange(Humanoids.CopyCustomBaseLayers(body).Select(layer => $"{layer.Key}: {layer.Value.Id} {layer.Value.Color}"));
        foreach (var (category, profile) in looks.Profiles)
        {
            var picture = looks.Pictures[category];
            lines.Add($"{category}: {profile} {picture.Data.RsiPath} {picture.Data.State} {picture.Data.Color?.ToHex()}");
        }

        foreach (var (category, layers) in looks.Markings)
        {
            lines.AddRange(layers.Where(layer => layer.Value.Count > 0)
                .Select(layer => $"{category} {layer.Key}: {string.Join(' ', layer.Value.Select(marking => $"{marking.ToLegacyDbString()} {marking.Forced}"))}"));
        }

        return lines.Order(StringComparer.Ordinal).ToList();
    }

    private static bool IsHair(MarkingPrototype marking)
    {
        return marking.MarkingCategory is MarkingCategories.Hair or MarkingCategories.FacialHair;
    }

    [Test]
    [Description("Zombies of every species keep hair, beard, markings, sex, gender, age and size. Skin and outer parts are green, hair and beard are not. A cure brings the person back.")]
    public async Task EverySpeciesKeepsItsLooks()
    {
        await Server.WaitAssertion(() =>
        {
            var tried = 0;
            foreach (var species in AllSpecies().Where(HasLooks))
            {
                var person = Person(species.ID);
                // Turning a creature without blood into a zombie logs errors.
                if (!SEntMan.HasComponent<BloodstreamComponent>(person) || SEntMan.HasComponent<ZombieImmuneComponent>(person))
                    continue;

                tried++;
                var own = Describe(person);
                var looks = Humanoids.TakeLooks(person)!;
                var body = Looks.Body(person);
                var worn = Looks.Markings(person).ToList();
                var isSilicon = SEntMan.HasComponent<SiliconZombieComponent>(person);
                var zombie = Infect(person);
                var now = Humanoids.TakeLooks(zombie)!;
                var kept = Looks.Markings(zombie).ToList();
                using (Assert.EnterMultipleScope())
                {
                    Assert.That((now.Species, now.Sex, now.Gender, now.Age), Is.EqualTo((looks.Species, looks.Sex, looks.Gender, looks.Age)), species.ID);
                    Assert.That((now.Height, now.Width), Is.EqualTo((looks.Height, looks.Width)), species.ID);
                    Assert.That(Looks.Body(zombie).Hitbox, Is.EqualTo(body.Hitbox).Within(0.0001f), species.ID);
                    Assert.That(kept.Select(marking => marking.MarkingId), Is.EqualTo(worn.Select(marking => marking.MarkingId)), species.ID);
                    Assert.That(now.Profiles.Values.Select(profile => profile.SkinColor), Is.All.EqualTo(zombie.Comp.SkinColor), species.ID);
                    Assert.That(now.Profiles.Values.Select(profile => profile.EyeColor), Is.All.EqualTo(zombie.Comp.EyeColor), species.ID);
                    foreach (var (marking, before) in kept.Zip(worn))
                    {
                        var prototype = MarkingMan.Markings[marking.MarkingId];
                        if (IsHair(prototype))
                            Assert.That(marking.MarkingColors, Is.EqualTo(before.MarkingColors), $"{species.ID} {prototype.ID}");
                        // Zombies of synths and IPCs are green all over, whatever they wear.
                        else if (isSilicon || prototype.BodyPart is HumanoidVisualLayers.Tail or HumanoidVisualLayers.HeadSide or HumanoidVisualLayers.HeadTop or HumanoidVisualLayers.Snout)
                            Assert.That(marking.MarkingColors, Is.All.EqualTo(zombie.Comp.SkinColor), $"{species.ID} {prototype.ID}");
                        else if (!prototype.ForcedColoring && !prototype.ID.StartsWith("HarpyEar", StringComparison.Ordinal))
                            Assert.That(marking.MarkingColors, Is.EqualTo(before.MarkingColors), $"{species.ID} {prototype.ID}");
                    }
                }

                Cure(zombie);
                Assert.That(Describe(person), Is.EqualTo(own), $"{species.ID} after the cure");
            }

            Assert.That(tried, Is.GreaterThan(20));
        });
    }

    /// <summary>
    /// What depends on the size of a body, and the running speed.
    /// </summary>
    private List<string> Size(EntityUid body, float sprintFactor = 1f)
    {
        var (width, height) = Looks.Size(body);
        List<string> lines =
        [
            $"{width} x {height}, sees {Looks.Body(body).Zoom}",
            $"runs {SEntMan.GetComponent<SprinterComponent>(body).SprintSpeedMultiplier * sprintFactor:F4}",
        ];
        lines.AddRange(SEntMan.GetComponent<FixturesComponent>(body).Fixtures
            .Select(fixture => $"{fixture.Key}: {fixture.Value.Shape.Radius:F4}").Order(StringComparer.Ordinal));
        if (SEntMan.TryGetComponent<FlightComponent>(body, out var flight))
            lines.Add($"flies {flight.SpeedModifier:F4}, {flight.StaminaDrainMultiplier:F4}");
        return lines;
    }

    [Test]
    [Description("Hitbox, flight and speed of a zombie fit the person, however they got their size: from the prototype, by chance, from a character or from the looks of somebody else.")]
    public async Task EveryBodyKeepsItsSize()
    {
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var prototype in WithoutProfile)
                    Check(SEntMan.SpawnAtPosition(prototype, Coords), prototype);

                var species = SProtoMan.Index(Harpy);
                var small = SpawnCharacter(BareProfile(species, species.Sexes[0]).WithHeight(species.MinHeight).WithWidth(species.MinWidth));
                var usual = SEntMan.GetComponent<FlightComponent>(SEntMan.SpawnAtPosition(species.Prototype, Coords)).SpeedModifier;
                Assert.That(SEntMan.GetComponent<FlightComponent>(small).SpeedModifier, Is.LessThan(usual));
                Check(small, "a small harpy");

                var copy = SEntMan.SpawnAtPosition(SProtoMan.Index(Human).Prototype, Coords);
                Humanoids.CloneAppearance(Person(Human), copy);
                Check(copy, "somebody with the looks of another");

                var hulk = Person(Human);
                var before = Size(hulk);
                SEntMan.AddComponent<HulkComponent>(hulk);
                Assert.That(Size(hulk), Is.Not.EqualTo(before));
                Assert.That(Size(Infect(hulk), 2f), Is.EqualTo(before), "a hulk");
            }
        });
        return;

        void Check(EntityUid person, string name)
        {
            var size = Size(person);
            // Zombies run at half the speed.
            Assert.That(Size(Infect(person), 2f), Is.EqualTo(size), name);
        }
    }

    [Test]
    [Description("Copying only components of a zombie, as an admin command and changelings do, leaves the looks alone.")]
    public async Task CopiedComponentsBringNoLooks()
    {
        await Server.WaitAssertion(() =>
        {
            var zombie = Infect(Person(Human));
            var target = Person(Reptilian);
            var own = Describe(target);
            _cloning.CloneComponents(zombie, target, CloningPod);
            Assert.That(Describe(target), Is.EqualTo(own));
        });
    }

    [Test]
    [Description("The clone of a zombie looks like the person, just like a clone of the person itself. An illusion shows the zombie.")]
    public async Task AClonedZombieLooksLikeThePerson()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var species in new[] { Human, Reptilian })
            {
                var person = Person(species);
                var expected = Describe(Clone(person, CloningPod));
                var zombie = Infect(person);
                Assert.That(Describe(Clone(zombie, CloningPod)), Is.EqualTo(expected));
                Assert.That(Describe(Clone(zombie, Illusion)), Is.EqualTo(Describe(zombie)));
            }
        });
    }

    [Test]
    [Description("A hulk or somebody with coloured limbs turns into an ordinary zombie, and the clone has the colours from before the hulk.")]
    public async Task AHulkIsNoHulkAnyMore()
    {
        await Server.WaitAssertion(() =>
        {
            var expected = Describe(Infect(Person(Reptilian)));
            var clone = Describe(Clone(Person(Reptilian), CloningPod));

            var hulk = Person(Reptilian);
            SEntMan.AddComponent(hulk, new HulkComponent { LaserEyes = true });
            var zombie = Infect(hulk);
            Assert.That(Describe(zombie), Is.EqualTo(expected));
            Assert.That(Describe(Clone(zombie, CloningPod)), Is.EqualTo(clone));

            var painted = Person(Reptilian);
            Looks.SetCustomLayer(painted, HumanoidVisualLayers.Chest, Color.Blue, null);
            zombie = Infect(painted);
            Assert.That(Humanoids.CopyCustomBaseLayers(zombie)[HumanoidVisualLayers.Chest].Color, Is.Null);
        });
    }

    [Test]
    [Description("The new body has all limbs, as before. One that the person had lost is bare, one instead of a prosthetic looks natural, and one of somebody else is as green as the rest.")]
    public async Task LimbsOfAZombie()
    {
        await Server.WaitAssertion(() =>
        {
            const string arm = "ArmLeft";
            var naturalArm = Picture(Infect(Person(Human)));

            var oneArmed = Person(Human);
            TakeOff(Limbs(oneArmed).First(limb => limb.Name == "left arm").Id);
            Check(Infect(oneArmed));

            var withProsthetic = Person(Human);
            var (_, parent, slot) = TakeOff(Limbs(withProsthetic).First(limb => limb.Name == "left arm").Id)[0];
            Assert.That(Body.AttachPart(parent, slot, SEntMan.SpawnAtPosition(Prosthetic, Coords)));
            // The infection heals first, which brings the missing hand back.
            SEntMan.EventBus.RaiseLocalEvent(withProsthetic, new RejuvenateEvent(false, false));
            var before = Describe(withProsthetic);
            Assert.That(Picture(withProsthetic), Is.Not.EqualTo(naturalArm));
            var zombie = Infect(withProsthetic);
            Check(zombie);
            Cure(zombie);
            Assert.That(Describe(withProsthetic), Is.EqualTo(before), "The cured person has the prosthetic again.");

            var donor = Person(Human);
            Humanoids.SetSkinColor(donor, OtherSkin, verify: false);
            var foreign = Limbs(donor).First(limb => limb.Name == "left arm").Id;
            TakeOff(foreign);
            var patient = Person(Human);
            (_, parent, slot) = TakeOff(Limbs(patient).First(limb => limb.Name == "left arm").Id)[0];
            Assert.That(Body.AttachPart(parent, slot, foreign));
            Assert.That(SkinOf(patient, arm), Is.EqualTo(OtherSkin));
            Check(Infect(patient));

            var blind = Person(Human);
            Assert.That(Body.RemoveOrgan(OrganOf(blind, "Eyes")));
            zombie = Infect(blind);
            Assert.That(Humanoids.TakeLooks(zombie)!.Profiles["Eyes"].EyeColor, Is.EqualTo(zombie.Comp.EyeColor));
            return;

            string Picture(EntityUid body)
            {
                var data = Humanoids.TakeLooks(body)!.Pictures[arm].Data;
                return $"{data.RsiPath} {data.State} {data.Color?.ToHex()}";
            }

            void Check(Entity<ZombieComponent> body)
            {
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(SkinOf(body, arm), Is.EqualTo(body.Comp.SkinColor));
                    Assert.That(Picture(body), Is.EqualTo(naturalArm));
                }
            }
        });
    }

    [Test]
    [Description("The dead can turn, too, and an animal has no looks to keep.")]
    public async Task TheDeadAndAnimals()
    {
        await Server.WaitAssertion(() =>
        {
            var expected = Describe(Infect(Person(Human)));
            var dead = Person(Human);
            _mobState.ChangeMobState(dead, MobState.Dead);
            Assert.That(Describe(Infect(dead)), Is.EqualTo(expected));

            Assert.That(Infect(SEntMan.SpawnAtPosition(Mouse, Coords)).Comp.BeforeZombifiedLooks, Is.Null);
        });
    }
}
