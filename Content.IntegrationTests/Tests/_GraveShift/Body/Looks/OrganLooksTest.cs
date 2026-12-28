// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Client.GameObjects;
using Robust.Client.GameStates;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using ClientVisualBody = Content.Client.Body.VisualBodySystem;

namespace Content.IntegrationTests.Tests._GraveShift.Body.Looks;

/// <summary>
/// The parts that looks stored on organs are built from.
/// </summary>
[TestOf(typeof(SharedVisualBodySystem))]
public sealed class OrganLooksTest : LooksTest
{
    private const string TestBody = "OrganLooksTestBody";
    private const string TestGroup = "OrganLooksTestGroup";
    private const string DefaultMarking = "ScarEyeLeft";
    private static readonly ProtoId<OrganCategoryPrototype> Torso = "Torso";
    private static readonly ProtoId<SpeciesPrototype> Human = "Human";

    [SidedDependency(Side.Server)] private readonly SharedVisualBodySystem _visual = default!;
    [SidedDependency(Side.Client)] private readonly ClientVisualBody _clientVisual = default!;
    [SidedDependency(Side.Client)] private readonly IClientGameStateManager _states = default!;

    [TestPrototypes]
    private const string Prototypes = $@"
- type: markingsGroup
  id: {TestGroup}
  limits:
    enum.HumanoidVisualLayers.Chest:
      limit: 2
      required: false
    enum.HumanoidVisualLayers.Head:
      limit: 1
      required: true
      default: [ {DefaultMarking} ]

- type: entity
  id: OrganLooksTestTorso
  components:
  - type: Organ
    category: Torso
  - type: VisualOrgan
    layer: enum.HumanoidVisualLayers.Chest
    data:
      sprite: Mobs/Species/Human/parts.rsi
      state: chest_m
    sexStateOverrides:
      Female: chest_f
  - type: VisualOrganMarkings
    markingData:
      group: {TestGroup}
      layers: [ Chest ]

- type: entity
  id: {TestBody}
  components:
  - type: Sprite
    layers:
    - map: [ enum.HumanoidVisualLayers.Chest ]
  - type: Body
  - type: VisualBody
  - type: InitialBody
    organs:
      Torso: OrganLooksTestTorso
";

    private List<Marking> ChestMarkings(int count)
    {
        return MarkingMan.MarkingsByLayer(HumanoidVisualLayers.Chest).Values
            .Where(m => m.Sprites is [{ Layer: null, ColorLink: null, Shader: null }])
            .OrderBy(m => m.ID, StringComparer.Ordinal)
            .Take(count)
            .Select((m, i) => new Marking(m.ID, [PictureColors[i]]))
            .ToList();
    }

    private EntityUid TorsoOf(EntityUid body)
    {
        return SEntMan.GetComponent<BodyComponent>(body).Organs!.ContainedEntities.Single();
    }

    private SpriteComponent.Layer DrawnTorso(EntityUid body)
    {
        var client = ToClientUid(body);
        var sprite = CEntMan.GetComponent<SpriteComponent>(client);
        return sprite.LayerData[Sprites.LayerMapGet((client, sprite), HumanoidVisualLayers.Chest)];
    }

    [Test]
    [Description("A copied body has the same looks, and colouring the original afterwards leaves the copy alone.")]
    public async Task ACopyKeepsItsLooks()
    {
        EntityUid original = default, copy = default;
        var markings = ChestMarkings(1);
        await Server.WaitPost(() =>
        {
            original = SEntMan.SpawnAtPosition(TestBody, Coords);
            copy = SEntMan.SpawnAtPosition(TestBody, Coords);
            _visual.ApplyProfile(original, new OrganProfileData { SkinColor = Color.Red });
            _visual.ApplyMarkings(original, new() { [Torso] = new() { [HumanoidVisualLayers.Chest] = markings } });
            _visual.CopyAppearanceFrom(original, copy);
            _visual.ApplyProfile(original, new OrganProfileData { SkinColor = Color.Blue });
            _visual.SetFinishedMarkings(TorsoOf(original), []);
        });
        await LetClientSee();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(SEntMan.GetComponent<VisualOrganComponent>(TorsoOf(original)).Data.Color, Is.EqualTo(Color.Blue));
            Assert.That(SEntMan.GetComponent<VisualOrganComponent>(TorsoOf(copy)).Data.Color, Is.EqualTo(Color.Red));
            Assert.That(SEntMan.GetComponent<VisualOrganMarkingsComponent>(TorsoOf(copy)).Markings[HumanoidVisualLayers.Chest], Is.EqualTo(markings));
        }

        await Client.WaitAssertion(() =>
        {
            var client = ToClientUid(copy);
            var sprite = CEntMan.GetComponent<SpriteComponent>(client);
            var prototype = MarkingMan.Markings[markings[0].MarkingId];
            var layer = prototype.Sprites[0].GetLayerID(prototype.ID);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(DrawnTorso(original).Color, Is.EqualTo(Color.Blue));
                Assert.That(DrawnTorso(copy).Color, Is.EqualTo(Color.Red));
                Assert.That(Sprites.LayerMapTryGet((client, sprite), layer, out var index, false), Is.True, "The marking is drawn.");
                Assert.That(sprite.LayerData[index].Color, Is.EqualTo(PictureColors[0]));
                Assert.That(Sprites.LayerMapTryGet((ToClientUid(original), null), layer, out _, false), Is.False, "The marking was taken away.");
                Assert.That(_clientVisual.IsMarkingShown(client, prototype), Is.True);
            }
        });
    }

    [Test]
    [Description("If the client wrongly predicts a colour and a sex, the looks from the server come back.")]
    public async Task AWrongPredictionIsTakenBack()
    {
        EntityUid body = default;
        await Server.WaitPost(() =>
        {
            body = SEntMan.SpawnAtPosition(TestBody, Coords);
            _visual.ApplyProfile(body, new OrganProfileData { Sex = Sex.Male, SkinColor = Color.Red });
        });
        await LetClientSee();

        await Client.WaitAssertion(() =>
        {
            var client = ToClientUid(body);
            _clientVisual.ApplyProfile(client, new OrganProfileData { Sex = Sex.Female, SkinColor = Color.Blue });
            Assert.That((DrawnTorso(body).Color, DrawnTorso(body).State.Name), Is.EqualTo((Color.Blue, "chest_f")));

            _states.ResetPredictedEntities();
            Assert.That((DrawnTorso(body).Color, DrawnTorso(body).State.Name), Is.EqualTo((Color.Red, "chest_m")));
        });
    }

    [Test]
    public async Task TheFirstMarkingsStayIfThereAreTooMany()
    {
        await Server.WaitAssertion(() =>
        {
            var markings = ChestMarkings(4);
            var sets = new Dictionary<HumanoidVisualLayers, List<Marking>> { [HumanoidVisualLayers.Chest] = markings.ToList() };
            MarkingMan.EnsureValidLimits(sets, TestGroup, [HumanoidVisualLayers.Chest, HumanoidVisualLayers.Head], null, null);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(sets[HumanoidVisualLayers.Chest], Is.EqualTo(markings.Take(2)));
                Assert.That(sets[HumanoidVisualLayers.Head].Select(m => m.MarkingId.Id), Is.EqualTo(new[] { DefaultMarking }));
            }
        });
    }

    [Test]
    [Description("Looks that were taken stay as they were, and somebody else gets all of them.")]
    public async Task TakenLooksCanBeGivenToAnother()
    {
        await Server.WaitAssertion(() =>
        {
            var human = SProtoMan.Index(Human);
            var source = SpawnCharacter(DressedProfile(human, ChooseMarkings(human)).WithAge(44));
            var target = SpawnCharacter(BareProfile(human, Sex.Female));
            Assert.That(Humanoids.TryGetTraits(source, out var traits) && Humanoids.TryGetColors(source, out _, out _), Is.True);
            Humanoids.TryGetColors(source, out var skin, out var eyes);
            var markings = Looks.Markings(source).Select(m => m.ToLegacyDbString()).ToList();
            var looks = Humanoids.TakeLooks(source);
            Assert.That(looks, Is.Not.Null);
            Assert.That(markings, Has.Count.GreaterThan(5));

            Humanoids.SetMarkingsColor(source, Color.Lime);
            Humanoids.SetEyeColor(source, Color.Lime);
            SEntMan.DeleteEntity(source);
            Humanoids.LoadLooks(target, looks!);

            Assert.That(Humanoids.TryGetTraits(target, out var newTraits), Is.True);
            Humanoids.TryGetColors(target, out var newSkin, out var newEyes);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(newTraits, Is.EqualTo(traits));
                Assert.That((newSkin, newEyes), Is.EqualTo((skin, eyes)));
                Assert.That(Looks.Markings(target).Select(m => m.ToLegacyDbString()), Is.EquivalentTo(markings));
            }
        });
    }

    [Test]
    public async Task OnlyALostGroinCounts()
    {
        await Server.WaitAssertion(() =>
        {
            var human = SEntMan.SpawnAtPosition("MobHuman", Coords);
            var rat = SEntMan.SpawnAtPosition("MobRatKing", Coords);
            Assert.That((Body.HasGroin(human), Body.HasGroin(rat)), Is.EqualTo((true, true)));

            TakeOff(Body.GetBodyChildrenOfType(human, BodyPartType.Groin).Single().Id);
            Assert.That(Body.HasGroin(human), Is.False);
        });
    }
}
