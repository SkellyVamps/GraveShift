// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._GraveShift.Body;
using Content.Shared._Goobstation.Wizard.Mutate;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;
using Robust.Shared;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using ClientVisualBody = Content.Client.Body.VisualBodySystem;

namespace Content.IntegrationTests.Tests._GraveShift.Body.Looks;

/// <summary>
/// What our drawing of limbs does and official's doesn't.
/// </summary>
[TestOf(typeof(ClientVisualBody))]
public sealed class OrganDrawingTest : LooksTest
{
    private const string TestBody = "OrganDrawingTestBody";
    private const string NoPicture = "OrganDrawingTestNoPicture";
    private const string RealEyes = "OrganDrawingTestEyes";
    private const string TestGroup = "OrganDrawingTestGroup";
    private static readonly ProtoId<SpeciesPrototype> Human = "Human";
    private static readonly ProtoId<SpeciesPrototype> Reptilian = "Reptilian";
    private static readonly Color Skin = Color.FromHex("#AA3355");

    [SidedDependency(Side.Server)] private readonly SharedVisualBodySystem _visual = default!;
    [SidedDependency(Side.Server)] private readonly SharedContainerSystem _containers = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;

    [TestPrototypes]
    private const string Prototypes = $@"
- type: markingsGroup
  id: {TestGroup}

- type: entity
  id: OrganDrawingTestHead
  components:
  - type: Sprite
    sprite: Mobs/Species/Human/parts.rsi
    layers:
    - state: head_m
  - type: Organ
    category: Head
  - type: BodyPart
    partType: Head
  - type: VisualOrgan
    layer: enum.HumanoidVisualLayers.Head
    data:
      sprite: Mobs/Species/Human/parts.rsi
      state: head_m
    sexStateOverrides:
      Male: head_m
      Female: head_f
      Unsexed: head_m
  - type: VisualOrganMarkings
    markingData:
      group: {TestGroup}
      layers: [ Head, HeadTop ]
    hideableLayers: [ enum.HumanoidVisualLayers.Head ]
  - type: ExtraVisualLayers
    layers:
      Eyes:
        useEyeColor: true
        data:
          sprite: Mobs/Customization/eyes.rsi
          state: diona

- type: entity
  id: {RealEyes}
  components:
  - type: Organ
    category: Eyes
  - type: VisualOrgan
    layer: enum.HumanoidVisualLayers.Eyes
    data:
      sprite: Mobs/Customization/eyes.rsi
      state: eyes

- type: entity
  id: OrganDrawingTestArm
  components:
  - type: Organ
    category: ArmLeft
  - type: OwnColor
    color: ""#00FF00""
  - type: VisualOrgan
    layer: enum.HumanoidVisualLayers.LArm
    data:
      sprite: Mobs/Species/Human/parts.rsi
      state: l_arm

- type: entity
  id: {NoPicture}
  parent: InitialBodyHuman
  components:
  - type: SurgicalBody
    requiredLegs: 2

- type: entity
  id: {TestBody}
  components:
  - type: Sprite
    layers:
    - map: [ enum.HumanoidVisualLayers.Head ]
    - map: [ enum.HumanoidVisualLayers.Eyes ]
    - map: [ enum.HumanoidVisualLayers.LArm ]
    - map: [ enum.HumanoidVisualLayers.HeadTop ]
  - type: Body
  - type: VisualBody
  - type: HideableHumanoidLayers
  - type: InitialBody
    organs:
      Head: OrganDrawingTestHead
      ArmLeft: OrganDrawingTestArm
";

    private async Task<EntityUid> Spawn()
    {
        EntityUid body = default;
        await Server.WaitPost(() =>
        {
            body = SEntMan.SpawnAtPosition(TestBody, Coords);
            _visual.ApplyProfile(body, new OrganProfileData { Sex = Sex.Female, SkinColor = Skin, EyeColor = EyeColor });
        });
        await LetClientSee();
        return body;
    }

    private EntityUid OrganOn(EntityUid body, string category)
    {
        return Organs(body).ContainedEntities.Single(organ => SEntMan.GetComponent<OrganComponent>(organ).Category == category);
    }

    private BaseContainer Organs(EntityUid body) => SEntMan.GetComponent<BodyComponent>(body).Organs!;

    private SpriteComponent.Layer Drawn(EntityUid uid, HumanoidVisualLayers layer)
    {
        var client = ToClientUid(uid);
        var sprite = CEntMan.GetComponent<SpriteComponent>(client);
        return sprite.LayerData[Sprites.LayerMapGet((client, sprite), layer)];
    }

    private static bool IsSeen(SpriteComponent.Layer layer) => layer is { Visible: true, Blank: false } && layer.State.IsValid;

    [Test]
    [Description("Eyes painted on a head have the colour of the eyes, make room for real ones, come back, and go with the head.")]
    public async Task PaintedEyes()
    {
        var body = await Spawn();
        EntityUid eyes = default;
        await Check("on the head", "diona", EyeColor);

        await Server.WaitPost(() =>
        {
            eyes = SEntMan.SpawnAtPosition(RealEyes, Coords);
            _containers.Insert(eyes, Organs(body));
            _visual.ApplyProfile(body, new OrganProfileData { SkinColor = Skin, EyeColor = HairColor });
        });
        await Check("real ones", "eyes", HairColor);

        await Server.WaitAssertion(() => _containers.Remove(eyes, Organs(body)));
        await Check("without the real ones", "diona", HairColor);

        await Server.WaitAssertion(() => _containers.Remove(OrganOn(body, "Head"), Organs(body)));
        await LetClientSee();
        await Client.WaitAssertion(() => Assert.That(IsSeen(Drawn(body, HumanoidVisualLayers.Eyes)), Is.False, "without a head"));
        return;

        async Task Check(string name, string state, Color color)
        {
            await LetClientSee();
            await Client.WaitAssertion(() =>
            {
                var layer = Drawn(body, HumanoidVisualLayers.Eyes);
                Assert.That(IsSeen(layer), Is.True, name);
                Assert.That((layer.State.Name, layer.Color), Is.EqualTo((state, color)), name);
            });
        }
    }

    [Test]
    public async Task AProstheticKeepsItsColor()
    {
        var body = await Spawn();
        await Client.WaitAssertion(() =>
        {
            Assert.That(Drawn(body, HumanoidVisualLayers.Head).Color, Is.EqualTo(Skin));
            Assert.That(Drawn(body, HumanoidVisualLayers.LArm).Color, Is.EqualTo(Color.Lime));
        });
    }

    [Test]
    [Description("The markings on a limb lie over it when it comes off, and it keeps the picture and colour it had.")]
    public async Task ALooseHeadLooksLikeBefore()
    {
        var body = await Spawn();
        var marking = MarkingMan.MarkingsByLayer(HumanoidVisualLayers.HeadTop).Values
            .Where(m => m.Sprites is [{ Layer: null, ColorLink: null, Shader: null }])
            .MinBy(m => m.ID, StringComparer.Ordinal)!;
        EntityUid head = default;
        await Server.WaitPost(() =>
        {
            head = OrganOn(body, "Head");
            _visual.SetFinishedMarkings(head, new() { [HumanoidVisualLayers.HeadTop] = [new Marking(marking.ID, [PictureColors[0]])] });
        });
        var key = marking.Sprites[0].GetLayerID(marking.ID);
        await Check(body, true);

        await Server.WaitAssertion(() => _containers.Remove(head, Organs(body)));
        await Check(body, false);
        await Check(head, true);
        await Client.WaitAssertion(() =>
        {
            var sprite = CEntMan.GetComponent<SpriteComponent>(ToClientUid(head));
            Assert.That((sprite.LayerData[0].State.Name, sprite.LayerData[0].Color), Is.EqualTo(("head_f", Skin)));
            Assert.That(Sprites.LayerMapGet((ToClientUid(head), sprite), key), Is.EqualTo(1));
        });

        await Server.WaitPost(() => _containers.Insert(head, Organs(body)));
        await Check(body, true);
        return;

        async Task Check(EntityUid uid, bool drawn)
        {
            await LetClientSee();
            await Client.WaitAssertion(() =>
            {
                var client = ToClientUid(uid);
                var sprite = CEntMan.GetComponent<SpriteComponent>(client);
                Assert.That(Sprites.LayerMapTryGet((client, sprite), key, out var index, false), Is.EqualTo(drawn));
                if (drawn)
                    Assert.That(sprite.LayerData[index].Color, Is.EqualTo(PictureColors[0]));
            });
        }
    }

    [Test]
    [Description("What clothes hide stays hidden when the limb is drawn anew.")]
    public async Task HiddenLayersStayHidden()
    {
        var body = await Spawn();
        await Hide(true);
        await Server.WaitPost(() => _visual.ApplyProfile(body, new OrganProfileData { SkinColor = HairColor }));
        await LetClientSee();
        await Client.WaitAssertion(() =>
        {
            var head = Drawn(body, HumanoidVisualLayers.Head);
            Assert.That((IsSeen(head), head.Color), Is.EqualTo((false, HairColor)));
        });

        await Hide(false);
        await Client.WaitAssertion(() => Assert.That(IsSeen(Drawn(body, HumanoidVisualLayers.Head)), Is.True));
        return;

        async Task Hide(bool hide)
        {
            await Server.WaitPost(() => SEntMan.System<SharedHideableHumanoidLayersSystem>()
                .SetLayerOcclusion(body, HumanoidVisualLayers.Head, hide, SlotFlags.HEAD));
            await LetClientSee();
        }
    }

    [Test]
    [Description("The torso has the markings of the tail, but they are seen where the groin is.")]
    public async Task TheTailGoesWithTheGroin()
    {
        EntityUid body = default, groin = default;
        (EntityUid Parent, string Slot) place = (default, string.Empty);
        var tail = MarkingMan.MarkingsByLayer(HumanoidVisualLayers.Tail).Values
            .Where(m => m.GroupWhitelist?.Contains("Reptilian") == true && m.Sprites is [{ Layer: null }])
            .MinBy(m => m.ID, StringComparer.Ordinal)!;
        await Server.WaitAssertion(() =>
        {
            var profile = BareProfile(SProtoMan.Index(Reptilian), Sex.Male);
            body = SpawnCharacter(WithMarkings(profile, [tail.ID]));
            groin = Body.GetBodyChildrenOfType(body, BodyPartType.Groin).Single().Id;
            place = Body.GetParentPartAndSlotOrNull(groin)!.Value;
        });
        await Check("at first", true, false);

        await Server.WaitAssertion(() => Assert.That(Body.DetachPart(place.Parent, place.Slot, groin), Is.True));
        await Check("without the groin", false, true);

        await Server.WaitAssertion(() => Assert.That(Body.AttachPart(place.Parent, place.Slot, groin), Is.True));
        await Check("with the groin again", true, false);
        await Server.WaitAssertion(() => Assert.That(Looks.Markings(body).Count(m => m.MarkingId == tail.ID), Is.EqualTo(1)));
        return;

        async Task Check(string name, bool onBody, bool onGroin)
        {
            await LetClientSee();
            await Client.WaitAssertion(() =>
            {
                Assert.That(IsTailSeen(body), Is.EqualTo(onBody), $"{name}, body");
                if (!onBody)
                    Assert.That(IsTailSeen(groin), Is.EqualTo(onGroin), $"{name}, groin");
            });
        }

        bool IsTailSeen(EntityUid uid)
        {
            var client = ToClientUid(uid);
            var sprite = CEntMan.GetComponent<SpriteComponent>(client);
            return Sprites.LayerMapTryGet((client, sprite), tail.Sprites[0].GetLayerID(tail.ID), out var index, false) && sprite.LayerData[index].Visible;
        }
    }

    [Test]
    [Description("A tail that is no marking goes with the groin, too. It comes back with it, and after a hulk has calmed down.")]
    public async Task AnOwnTailComesBack([Values("Kobold", "Monkey", "Scurret")] string species)
    {
        EntityUid body = default, hulk = default;
        List<(EntityUid Part, EntityUid Parent, string Slot)> lost = [];
        await Server.WaitPost(() =>
        {
            var profile = BareProfile(SProtoMan.Index<SpeciesPrototype>(species), Sex.Male);
            body = SpawnCharacter(profile);
            hulk = SpawnCharacter(profile);
        });
        var before = await Look(body);
        var calm = await Look(hulk);
        Assert.That(before.Any(IsTail), Is.True);

        await Server.WaitPost(() =>
        {
            lost = TakeOff(Body.GetBodyChildrenOfType(body, BodyPartType.Groin).Single().Id);
            SEntMan.AddComponent<HulkComponent>(hulk);
        });
        Assert.That((await Look(body)).Any(IsTail), Is.False, "without the groin");
        Assert.That(await Look(hulk), Is.Not.EqualTo(calm), "as a hulk");

        await Server.WaitAssertion(() =>
        {
            foreach (var (part, parent, slot) in lost)
                Assert.That(Body.AttachPart(parent, slot, part), Is.True);
            SEntMan.RemoveComponent<HulkComponent>(hulk);
        });
        Assert.That(await Look(body), Is.EqualTo(before), "with the groin again");
        Assert.That(await Look(hulk), Is.EqualTo(calm), "after being a hulk");
        return;

        static bool IsTail(string line) => line.StartsWith("Tail:", StringComparison.Ordinal) && !line.EndsWith(Empty, StringComparison.Ordinal);
    }

    [Test]
    [Description("Somebody who was out of sight for a while looks as before, also if a limb was lost or came back meanwhile.")]
    public async Task LooksComeBackIntoSight()
    {
        await OverrideCVar(Side.Server, CVars.NetPVS, true);
        EntityUid body = default;
        EntityCoordinates away = default;
        List<(EntityUid Part, EntityUid Parent, string Slot)> lost = [];
        await Server.WaitPost(() =>
        {
            var species = SProtoMan.Index(Reptilian);
            var tail = MarkingMan.MarkingsByLayer(HumanoidVisualLayers.Tail).Values
                .Where(m => m.GroupWhitelist?.Contains("Reptilian") == true)
                .MinBy(m => m.ID, StringComparer.Ordinal)!;
            var profile = BareProfile(species, Sex.Female);
            body = SpawnCharacter(WithMarkings(profile, [tail.ID]));
            Server.PlayerMan.SetAttachedEntity(ServerSession!, SEntMan.SpawnAtPosition("MobObserver", Coords), true);
        });
        away = (await Pair.CreateTestMap()).GridCoords;
        await RunTicksSync(10);
        var whole = await Look(body);

        // Lost out of sight.
        await Move(away, false);
        await Server.WaitPost(() => lost = TakeOff(Limbs(body).Single(l => l.Name == "left arm").Id));
        await RunTicksSync(5);
        await Move(Coords, true);
        var hurt = await Look(body);
        Assert.That(hurt, Is.Not.EqualTo(whole), "after losing an arm");

        // Back again out of sight.
        await Move(away, false);
        await Server.WaitAssertion(() =>
        {
            foreach (var (part, parent, slot) in lost)
                Assert.That(Body.AttachPart(parent, slot, part), Is.True);
        });
        await RunTicksSync(5);
        await Move(Coords, true);
        Assert.That(await Look(body), Is.EqualTo(whole), "with the arm again");

        // Nothing happened out of sight.
        await Move(away, false);
        await Move(Coords, true);
        Assert.That(await Look(body), Is.EqualTo(whole), "unchanged");
        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession!, null, true));
        return;

        async Task Move(EntityCoordinates place, bool inSight)
        {
            await Server.WaitPost(() => _transform.SetCoordinates(body, place));
            await RunTicksSync(20);
            await Client.WaitAssertion(() =>
            {
                var gone = (CEntMan.GetComponent<MetaDataComponent>(ToClientUid(body)).Flags & MetaDataFlags.Detached) != 0;
                Assert.That(gone, Is.EqualTo(!inSight), "whether the client sees the body");
            });
        }
    }

    [Test]
    [Description("A body without a sprite can lose its limbs and be deleted. An error in the client's log fails the test.")]
    public async Task ABodyWithoutAPicture()
    {
        EntityUid body = default;
        await Server.WaitPost(() => body = SEntMan.SpawnAtPosition(NoPicture, Coords));
        await LetClientSee();
        await Client.WaitAssertion(() => Assert.That(CEntMan.HasComponent<SpriteComponent>(ToClientUid(body)), Is.False));

        await Server.WaitPost(() => TakeOff(Limbs(body).Single(l => l.Name == "left arm").Id));
        await LetClientSee();
        await Server.WaitPost(() => SEntMan.DeleteEntity(body));
        await LetClientSee();
    }

    [Test]
    [Description("A new bio-synthetic arm turns into one of the species. An arm of somebody else stays what it is.")]
    public async Task ANewLimbAdapts()
    {
        EntityUid lizard = default, usual = default, made = default, given = default;
        var place = (Parent: EntityUid.Invalid, Slot: string.Empty);
        await Server.WaitAssertion(() =>
        {
            lizard = SpawnCharacter(BareProfile(SProtoMan.Index(Reptilian), Sex.Male));
            var human = SpawnCharacter(BareProfile(SProtoMan.Index(Human), Sex.Male));
            usual = Body.GetBodyChildrenOfType(lizard, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).Single().Id;
            given = Body.GetBodyChildrenOfType(human, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).Single().Id;
            made = SEntMan.SpawnAtPosition("BioSynthLeftArm", Coords);
            place = Body.GetParentPartAndSlotOrNull(usual)!.Value;
            var givenPlace = Body.GetParentPartAndSlotOrNull(given)!.Value;
            Body.DetachPart(givenPlace.Parent, givenPlace.Slot, given);
        });
        var before = await Picture();
        var arm = usual;

        await Change(made);
        Assert.That(await Picture(), Is.EqualTo(before), "new");

        await Change(given);
        Assert.That(await Picture(), Is.EqualTo("/Textures/Mobs/Species/Human/parts.rsi l_arm"), "of a human");
        return;

        async Task Change(EntityUid next)
        {
            await Server.WaitAssertion(() =>
            {
                Body.DetachPart(place.Parent, place.Slot, arm);
                Assert.That(Body.AttachPart(place.Parent, place.Slot, next), Is.True);
                arm = next;
            });
        }

        async Task<string> Picture()
        {
            await LetClientSee();
            var picture = string.Empty;
            await Client.WaitAssertion(() =>
            {
                var layer = Drawn(lizard, HumanoidVisualLayers.LArm);
                Assert.That(IsSeen(layer), Is.True);
                picture = $"{layer.ActualRsi?.Path} {layer.State}";
            });
            return picture;
        }
    }
}
