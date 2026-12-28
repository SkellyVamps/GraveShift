// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Shitmed.StatusEffects;
using Content.Server.Polymorph.Systems;
using Content.Shared._Goobstation.Wizard.Mutate;
using Content.Shared._GraveShift.Body;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Body.Looks;

/// <summary>
/// Looks on limbs that they weren't made for: copied onto a body of another species, or on a limb of another creature.
/// </summary>
[TestOf(typeof(SharedVisualBodySystem))]
public sealed class CopiedLooksTest : LooksTest
{
    private static readonly ProtoId<SpeciesPrototype> Human = "Human";
    private static readonly ProtoId<SpeciesPrototype> Ipc = "IPC";
    private static readonly Color OtherSkin = Color.FromHex("#884422");

    [SidedDependency(Side.Server)] private readonly PolymorphSystem _polymorph = default!;
    [SidedDependency(Side.Server)] private readonly ScrambleDnaEffectSystem _scramble = default!;
    [SidedDependency(Side.Server)] private readonly SharedVisualBodySystem _visual = default!;

    private Dictionary<string, string> Pictures(EntityUid body)
    {
        return _visual.GetOrgans<VisualOrganComponent>(body)
            .ToDictionary(organ => organ.Category.Id, organ => $"{organ.Organ.Comp.Data.RsiPath} {organ.Organ.Comp.Data.State}");
    }

    private EntityUid ArmOf(EntityUid body)
    {
        return Body.GetBodyChildrenOfType(body, BodyPartType.Arm, symmetry: BodyPartSymmetry.Left).Single().Id;
    }

    [Test]
    [Description("Whoever looks like somebody of another species still does after a change of colour and sex, for all pairs of species.")]
    public async Task ACopyKeepsThePicturesOfItsSpecies()
    {
        await Server.WaitAssertion(() =>
        {
            using var scope = Assert.EnterMultipleScope();
            var species = AllSpecies().Where(HasLooks).ToList();
            var originals = species.ToDictionary(s => s, s => SpawnCharacter(BareProfile(s, Sex.Male)));
            var looks = originals.ToDictionary(o => o.Key, o => Humanoids.TakeLooks(o.Value)!);
            foreach (var original in originals.Values)
                Humanoids.SetSex(original, Sex.Female);

            var expected = originals.ToDictionary(o => o.Key, o => Pictures(o.Value));
            foreach (var other in species)
            {
                foreach (var target in species)
                {
                    var body = SpawnCharacter(BareProfile(target, Sex.Unsexed));
                    Humanoids.LoadLooks(body, looks[other]);
                    var before = Pictures(body);
                    Humanoids.SetSkinColor(body, OtherSkin, verify: false);
                    Assert.That(Pictures(body), Is.EqualTo(before), $"{other.ID} on {target.ID}, new colour");
                    Humanoids.SetSex(body, Sex.Female);
                    foreach (var (category, picture) in Pictures(body))
                    {
                        if (expected[other].TryGetValue(category, out var usual))
                            Assert.That(picture, Is.EqualTo(usual), $"{other.ID} on {target.ID}, {category} of a woman");
                    }

                    SEntMan.DeleteEntity(body);
                }
            }
        });
    }

    [Test]
    [Description("A cluwne has a human body and the looks of the victim. It keeps them as a hulk and after a change of sex. A missing picture fails the test by the client's log.")]
    public async Task ACluwneLooksLikeTheVictim([Values("Human", "Vox", "Scurret", "Synth", "Hydrakin", "Skeleton")] string species)
    {
        EntityUid victim = default, cluwne = default;
        await Server.WaitPost(() =>
        {
            var profile = BareProfile(SProtoMan.Index<SpeciesPrototype>(species), Sex.Male);
            victim = SpawnCharacter(profile);
            cluwne = _polymorph.PolymorphEntity(SpawnCharacter(profile), "WizardForcedCluwne")!.Value;
        });
        await Compare("at first");

        await Server.WaitPost(() =>
        {
            SEntMan.AddComponent<HulkComponent>(victim);
            SEntMan.AddComponent<HulkComponent>(cluwne);
        });
        await Compare("as a hulk");

        await Server.WaitPost(() =>
        {
            Humanoids.SetSex(victim, Sex.Female);
            Humanoids.SetSex(cluwne, Sex.Female);
        });
        await Compare("as a woman");
        return;

        async Task Compare(string name)
        {
            var expected = Parts(await Look(victim));
            Assert.That(expected, Is.Not.Empty);
            Assert.That(Parts(await Look(cluwne)), Is.EqualTo(expected), name);
        }

        static List<string> Parts(List<string> look)
        {
            // The other body has its layers in an order of its own.
            string[] parts = ["Chest:", "Groin:", "Head:", "Eyes:", "LArm:", "RLeg:"];
            return OnlySeen(look).Where(line => parts.Any(part => line.StartsWith(part, StringComparison.Ordinal))).Order(StringComparer.Ordinal).ToList();
        }
    }

    [Test]
    [Description("The wings of an IPC stay on a human body that got its looks, also when a marking is added. They go when all markings are replaced.")]
    public async Task MarkingsWithoutAnOwnerStay()
    {
        const string wings = "WingsRoboticRGB";
        const string patch = "GauzeLefteyePatch";
        EntityUid body = default;
        await Server.WaitAssertion(() =>
        {
            var profile = BareProfile(SProtoMan.Index(Ipc), Sex.Unsexed);
            profile = WithMarkings(profile, [wings]);
            body = _polymorph.PolymorphEntity(SpawnCharacter(profile), "TestHumanMorph")!.Value;
            Assert.That(Worn(), Does.Contain(wings));
        });
        var before = Seen(await Look(body));
        Assert.That(before, Is.Not.Empty);

        await Server.WaitAssertion(() =>
        {
            Humanoids.AddMarking(body, patch, Color.White);
            Assert.That(Worn(), Does.Contain(wings).And.Contain(patch));
        });
        Assert.That(Seen(await Look(body)), Is.EqualTo(before));

        await Server.WaitAssertion(() =>
        {
            var human = SpawnCharacter(BareProfile(SProtoMan.Index(Human), Sex.Male));
            Humanoids.SetMarkings(body, Humanoids.CopyMarkings(human));
            Assert.That(Worn(), Does.Not.Contain(wings).And.Not.Contain(patch));
        });
        Assert.That(Seen(await Look(body)), Is.Empty);
        return;

        List<string> Worn() => Looks.Markings(body).Select(marking => marking.MarkingId.Id).ToList();
        static List<string> Seen(List<string> look) => look.Where(line => line.StartsWith(wings, StringComparison.Ordinal)).ToList();
    }

    [Test]
    [Description("Scrambled DNA and the wizard's mirror change the skin, but not an arm that came from somebody else.")]
    public async Task AForeignArmKeepsItsColor()
    {
        await Server.WaitAssertion(() =>
        {
            var human = SProtoMan.Index(Human);
            var body = SpawnCharacter(BareProfile(human, Sex.Male));
            var donor = SpawnCharacter(BareProfile(human, Sex.Male));
            Humanoids.SetSkinColor(donor, OtherSkin, verify: false);
            var foreign = ArmOf(donor);
            TakeOff(foreign);
            var (_, parent, slot) = TakeOff(ArmOf(body))[0];
            Assert.That(Body.AttachPart(parent, slot, foreign), Is.True);

            _scramble.Scramble(body);
            Check("scrambled");
            Humanoids.LoadLooksInAnyColor(body, BareProfile(human, Sex.Male));
            Check("mirror");
            return;

            void Check(string name)
            {
                Humanoids.TryGetColors(body, out var skin, out _);
                using var scope = Assert.EnterMultipleScope();
                Assert.That(skin, Is.Not.EqualTo(OtherSkin), name);
                foreach (var (category, organ) in _visual.GetOrgans<VisualOrganComponent>(body))
                {
                    var isForeign = category.Id is "ArmLeft" or "HandLeft";
                    Assert.That(organ.Comp.Profile.SkinColor, Is.EqualTo(isForeign ? OtherSkin : skin), $"{name}, {category}");
                }
            }
        });
    }

    [Test]
    [Description("A limb of a cyborg or xenomorph looks like the item until somebody gets it. On a character it looks like one of the species.")]
    public async Task ALimbWithoutLooksGetsThoseOfTheSpecies(
        [Values("LeftArmBorg", "RightLegBorg", "LightHeadBorg", "LeftArmXenomorph", "HeadAnimal")] string prototype,
        [Values("Human", "Vox", "Reptilian")] string species)
    {
        EntityUid body = default, limb = default;
        var layer = HumanoidVisualLayers.Head;
        await Server.WaitPost(() =>
        {
            body = SpawnCharacter(BareProfile(SProtoMan.Index<SpeciesPrototype>(species), Sex.Female));
            limb = SEntMan.SpawnAtPosition(prototype, Coords);
            layer = (HumanoidVisualLayers) SEntMan.GetComponent<VisualOrganComponent>(limb).Layer;
        });
        var before = Limb(await Look(body));
        Assert.That(before, Has.Count.EqualTo(1));
        await Client.WaitAssertion(() =>
        {
            // Nothing was drawn on it, so it looks like one that the client made itself.
            var item = CEntMan.Spawn(prototype);
            Assert.That(Snapshot(ToClientUid(limb)), Is.EqualTo(Snapshot(item)));
            CEntMan.DeleteEntity(item);
        });

        await Server.WaitAssertion(() =>
        {
            var part = SEntMan.GetComponent<BodyPartComponent>(limb);
            var old = Body.GetBodyChildrenOfType(body, part.PartType, symmetry: part.Symmetry).Single().Id;
            var (_, parent, slot) = TakeOff(old)[0];
            Assert.That(Body.AttachPart(parent, slot, limb), Is.True);
        });
        Assert.That(Limb(await Look(body)), Is.EqualTo(before));
        return;

        List<string> Limb(List<string> look) => OnlySeen(look).Where(line => line.StartsWith($"{layer}:", StringComparison.Ordinal)).ToList();
    }

    [Test]
    [Description("The markings of eyes are seen on a loose head as long as it has them.")]
    public async Task ALooseHeadShowsWhatItHolds()
    {
        const string blindfold = "GauzeBlindfold";
        EntityUid head = default, eyes = default;
        await Server.WaitPost(() =>
        {
            var body = SpawnCharacter(BareProfile(SProtoMan.Index(Human), Sex.Male));
            Humanoids.AddMarking(body, blindfold, Color.White);
            head = Body.GetBodyChildrenOfType(body, BodyPartType.Head).Single().Id;
            eyes = _visual.GetOrgans<VisualOrganComponent>(body).Single(organ => organ.Category == "Eyes").Organ;
            TakeOff(head);
        });
        Assert.That(await IsSeen(), Is.True, "with eyes");

        await Server.WaitAssertion(() => Assert.That(Body.RemoveOrgan(eyes), Is.True));
        Assert.That(await IsSeen(), Is.False, "without eyes");

        await Server.WaitAssertion(() => Assert.That(Body.InsertOrgan(head, eyes, "eyes"), Is.True));
        Assert.That(await IsSeen(), Is.True, "with eyes again");
        return;

        async Task<bool> IsSeen() => (await Look(head)).Any(line => line.StartsWith(blindfold, StringComparison.Ordinal));
    }
}
