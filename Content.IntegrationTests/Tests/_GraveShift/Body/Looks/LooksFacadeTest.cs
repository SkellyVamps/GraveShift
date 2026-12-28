// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Humanoid.Systems;
using Content.Server.RandomMetadata;
using Content.Server.Zombies;
using Content.Shared._Goobstation.Wizard.Mutate;
using Content.Shared._GraveShift.Humanoid;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Zombies;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Body.Looks;

/// <summary>
/// The functions of <see cref="SharedHumanoidAppearanceSystem"/> with looks that are stored on the organs.
/// </summary>
[TestOf(typeof(SharedHumanoidAppearanceSystem))]
public sealed class LooksFacadeTest : LooksTest
{
    private static readonly ProtoId<SpeciesPrototype> Human = "Human";
    private static readonly ProtoId<SpeciesPrototype> Harpy = "Harpy";
    private static readonly ProtoId<SpeciesPrototype> Reptilian = "Reptilian";
    private static readonly Color OtherSkin = Color.FromHex("#884422");

    [SidedDependency(Side.Server)] private readonly InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private readonly RandomHumanoidSystem _random = default!;
    [SidedDependency(Side.Server)] private readonly SharedVisualBodySystem _visual = default!;
    [SidedDependency(Side.Server)] private readonly ZombieSystem _zombies = default!;

    private EntityUid Dressed(ProtoId<SpeciesPrototype> id)
    {
        var species = SProtoMan.Index(id);
        return SpawnCharacter(DressedProfile(species, ChooseMarkings(species)));
    }

    /// <summary>
    /// The looks of every organ as text.
    /// </summary>
    private List<string> Describe(EntityUid body)
    {
        var lines = new List<string>();
        foreach (var (category, organ) in _visual.GetOrgans<VisualOrganComponent>(body))
        {
            lines.Add($"{category}: {organ.Comp.Data.State} {organ.Comp.Data.Color?.ToHex()} {organ.Comp.Profile}");
            if (!SEntMan.TryGetComponent(organ, out VisualOrganMarkingsComponent? markings))
                continue;

            foreach (var (layer, list) in markings.Markings)
                lines.Add($"{category} {layer}: {string.Join(' ', list.Select(marking => $"{marking.ToLegacyDbString()} {marking.Forced}"))}");
        }

        return lines.Order(StringComparer.Ordinal).ToList();
    }

    private Color SkinOf(EntityUid limb)
    {
        return SEntMan.GetComponent<VisualOrganComponent>(limb).Profile.SkinColor;
    }

    private EntityUid OrganOf(EntityUid body, string category)
    {
        return _visual.GetOrgans<VisualOrganComponent>(body).Single(organ => organ.Category == category).Organ;
    }

    [Test]
    [Description("Reading all markings and writing them back changes nothing, for every species.")]
    public async Task MarkingsSurviveBeingReadAndWritten()
    {
        await Server.WaitAssertion(() =>
        {
            using var scope = Assert.EnterMultipleScope();
            foreach (var species in AllSpecies().Where(HasLooks))
            {
                var body = Dressed(species);
                var before = Describe(body);
                var set = Humanoids.CopyMarkings(body);
                Humanoids.SetMarkings(body, new());
                Assert.That(Humanoids.CopyMarkings(body), Is.Empty, species.ID);
                Humanoids.SetMarkings(body, set);
                Assert.That(Describe(body), Is.EqualTo(before), species.ID);
                SEntMan.DeleteEntity(body);
            }
        });
    }

    [Test]
    [Description("The hitbox for fire is made at map start. It is only as small as the character, not smaller still.")]
    public async Task TheSizeIsLoadedOnce()
    {
        await Server.WaitAssertion(() =>
        {
            var species = SProtoMan.Index(Harpy);
            var usual = SEntMan.SpawnAtPosition(species.Prototype, Coords);
            var body = SpawnCharacter(BareProfile(species, Sex.Male).WithHeight(species.MaxHeight).WithWidth(species.MaxWidth));
            Assert.That(Radius(body), Is.EqualTo(Radius(usual) * (species.MaxHeight + species.MaxWidth) / 2).Within(0.001f));
        });

        float Radius(EntityUid uid) => SEntMan.GetComponent<FixturesComponent>(uid).Fixtures["flammable"].Shape.Radius;
    }

    [Test]
    public async Task ACloneIsNotTheOriginal()
    {
        await Server.WaitAssertion(() =>
        {
            var original = Dressed(Human);
            var copy = SpawnCharacter(BareProfile(SProtoMan.Index(Human), Sex.Female));
            Humanoids.CloneAppearance(original, copy);
            var before = Describe(original);
            Assert.That(Describe(copy), Is.EqualTo(before));

            Humanoids.SetSkinColor(copy, OtherSkin);
            Humanoids.SetEyeColor(copy, Color.Lime);
            Humanoids.SetMarkingsColor(copy, Color.Lime);
            Humanoids.SetSex(copy, Sex.Female);
            Assert.That(Describe(original), Is.EqualTo(before));
        });
    }

    [Test]
    [Description("Random looks aren't overwritten at map start. Without the component for them, a random humanoid has the usual looks of the species.")]
    public async Task RandomLooksStay()
    {
        await Server.WaitAssertion(() =>
        {
            var skins = new HashSet<Color>();
            var random = new HashSet<Color>();
            var usual = Describe(SEntMan.SpawnAtPosition(SProtoMan.Index(Human).Prototype, Coords));
            for (var i = 0; i < 10; i++)
            {
                Assert.That(Humanoids.TryGetColors(SEntMan.SpawnAtPosition("RandomHumanoidLooksTest", Coords), out var skin, out _), Is.True);
                skins.Add(skin);

                var body = _random.SpawnRandomHumanoid("LooksFacadeTestHumans", Coords, "test");
                Assert.That(Humanoids.TryGetColors(body, out skin, out _), Is.True);
                random.Add(skin);

                Assert.That(Describe(_random.SpawnRandomHumanoid("LooksFacadeTestUsual", Coords, "test")), Is.EqualTo(usual));
            }

            Assert.That((skins.Count, random.Count), Is.EqualTo((10, 10)).Using<(int, int)>((a, b) => a.Item1 > 5 && a.Item2 > 5));
        });
    }

    [Test]
    [Description("The alien tourist and the lost cargo technician had the usual looks of their species. Now they are random, without markings but for hair and beard, and the settings still choose the name.")]
    public async Task GhostRolesHaveRandomLooks([Values("VisitorAlien", "ChallengeCargoTechnician")] string settings)
    {
        await Server.WaitAssertion(() =>
        {
            var looks = new HashSet<(string, Sex, int, Color, Color)>();
            for (var i = 0; i < 10; i++)
            {
                var body = _random.SpawnRandomHumanoid(settings, Coords, "test");
                Assert.That(Humanoids.TryGetTraits(body, out var traits), Is.True);
                Assert.That(Humanoids.TryGetColors(body, out var skin, out var eyes), Is.True);
                looks.Add((traits.Species, traits.Sex, traits.Age, skin, eyes));

                var usual = SEntMan.SpawnAtPosition(SProtoMan.Index(traits.Species).Prototype, Coords);
                var given = Looks.Markings(usual).Select(marking => marking.MarkingId).ToHashSet();
                Assert.That(Looks.Markings(body)
                        .Where(marking => !given.Contains(marking.MarkingId))
                        .Select(marking => MarkingMan.Markings[marking.MarkingId].BodyPart),
                    Is.All.EqualTo(HumanoidVisualLayers.Hair).Or.EqualTo(HumanoidVisualLayers.FacialHair));
                Assert.That(SEntMan.HasComponent<RandomMetadataComponent>(body), Is.True);
            }

            Assert.That(looks, Has.Count.GreaterThan(5));
        });
    }

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobHuman
  id: RandomHumanoidLooksTest
  components:
  - type: RandomHumanoidAppearance

- type: randomHumanoidSettings
  id: LooksFacadeTestHumans
  speciesWhitelist: Human
  components:
  - type: RandomHumanoidAppearance

- type: randomHumanoidSettings
  id: LooksFacadeTestUsual
  speciesWhitelist: Human
";

    [Test]
    public async Task AFormerHulkLooksAsBefore()
    {
        await Server.WaitAssertion(() =>
        {
            var body = Dressed(Reptilian);
            var before = Describe(body);
            SEntMan.AddComponent<HulkComponent>(body);
            Assert.That(Describe(body), Is.Not.EqualTo(before));
            SEntMan.RemoveComponent<HulkComponent>(body);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Describe(body), Is.EqualTo(before));
                Assert.That(Humanoids.CopyCustomBaseLayers(body), Is.Empty);
            }
        });
    }

    [Test]
    [Description("The tail, ears and snout of a zombie are as green as its skin, and get their colours back.")]
    public async Task AZombieIsGreenAllOver()
    {
        await Server.WaitAssertion(() =>
        {
            // The zombie is a new body.
            _zombies.ZombifyEntity(Dressed(Reptilian));
            var query = SEntMan.EntityQueryEnumerator<ZombieComponent>();
            Assert.That(query.MoveNext(out var body, out var zombie), Is.True);
            var markings = OuterMarkings(body);
            var skin = zombie!.BeforeZombifiedLooks!.Profiles["ArmLeft"].SkinColor;
            using (Assert.EnterMultipleScope())
            {
                Assert.That(markings, Is.Not.Empty);
                Assert.That(markings.SelectMany(marking => marking.MarkingColors), Is.All.EqualTo(zombie.SkinColor));
                Assert.That(SkinOf(OrganOf(body, "ArmLeft")), Is.EqualTo(zombie.SkinColor));
                Assert.That(skin, Is.Not.EqualTo(zombie.SkinColor));
            }

            Assert.That(_zombies.UnZombify(body, body, zombie), Is.True);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(OuterMarkings(body).SelectMany(marking => marking.MarkingColors), Has.None.EqualTo(zombie.SkinColor));
                Assert.That(SkinOf(OrganOf(body, "ArmLeft")), Is.EqualTo(skin));
            }
        });

        List<Marking> OuterMarkings(EntityUid body)
        {
            return LooksConverter.Flatten(Humanoids.CopyMarkings(body))
                .Where(marking => MarkingMan.Markings[marking.MarkingId].BodyPart is HumanoidVisualLayers.Tail or HumanoidVisualLayers.Snout
                    or HumanoidVisualLayers.HeadSide or HumanoidVisualLayers.HeadTop)
                .ToList();
        }
    }

    [Test]
    [Description("A new arm and new eyes take the colours of the body. An arm of somebody else keeps its own, also if the body changes colour.")]
    public async Task NewLimbsFitTheBody()
    {
        await Server.WaitAssertion(() =>
        {
            var human = SProtoMan.Index(Human);
            var body = SpawnCharacter(BareProfile(human, Sex.Male));
            var donor = SpawnCharacter(BareProfile(human, Sex.Male));
            Humanoids.SetSkinColor(donor, OtherSkin, verify: false);
            Humanoids.TryGetColors(body, out var skin, out var eyes);
            Assert.That(skin, Is.Not.EqualTo(OtherSkin));

            var foreign = Limbs(donor).First(limb => limb.Name == "left arm").Id;
            TakeOff(foreign);
            var (_, parent, slot) = TakeOff(Limbs(body).First(limb => limb.Name == "left arm").Id)[0];
            Assert.That(Body.AttachPart(parent, slot, foreign), Is.True);
            (_, parent, slot) = TakeOff(Limbs(body).First(limb => limb.Name == "right arm").Id)[0];
            var made = SEntMan.SpawnAtPosition("RightArmHuman", Coords);
            Assert.That(Body.AttachPart(parent, slot, made), Is.True);

            var head = Limbs(body).First(limb => limb.Name == "head").Id;
            Assert.That(Body.RemoveOrgan(OrganOf(body, "Eyes")), Is.True);
            var newEyes = SEntMan.SpawnAtPosition("OrganHumanEyes", Coords);
            Assert.That(Body.InsertOrgan(head, newEyes, "eyes"), Is.True);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(SkinOf(foreign), Is.EqualTo(OtherSkin));
                Assert.That(SkinOf(made), Is.EqualTo(skin));
                Assert.That(SEntMan.GetComponent<VisualOrganComponent>(made).Data.Color, Is.EqualTo(skin));
                Assert.That(SEntMan.GetComponent<VisualOrganComponent>(newEyes).Data.Color, Is.EqualTo(eyes));
            }

            Humanoids.SetSkinColor(body, Color.Lime, verify: false);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(SkinOf(foreign), Is.EqualTo(OtherSkin));
                Assert.That(SkinOf(made), Is.EqualTo(Color.Lime));
            }
        });
    }

    [Test]
    [Description("Clothes hide only what the species lets them hide, and give it back even if the head is gone by then.")]
    public async Task ClothesHideHair()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnCharacter(BareProfile(SProtoMan.Index(Human), Sex.Male));
            var hidden = SEntMan.GetComponent<HideableHumanoidLayersComponent>(body);
            var hat = SEntMan.SpawnAtPosition("LooksFacadeTestHat", Coords);
            Assert.That(_inventory.TryEquip(body, hat, "head", silent: true, force: true), Is.True);
            Assert.That(hidden.HiddenLayers.Keys, Is.EquivalentTo(new[] { HumanoidVisualLayers.Hair }));

            TakeOff(Limbs(body).First(limb => limb.Name == "head").Id);
            _inventory.TryUnequip(body, "head", silent: true, force: true);
            Assert.That(hidden.HiddenLayers, Is.Empty);
        });
    }

    [TestPrototypes]
    private const string HatPrototype = @"
- type: entity
  parent: ClothingHeadHatGreysoft
  id: LooksFacadeTestHat
  components:
  - type: HideLayerClothing
    layers:
      Hair: HEAD
      Chest: HEAD
";
}
