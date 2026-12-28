// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._GraveShift.Body;
using Content.Shared.Body;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.DisplacementMap;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Movement.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Temperature.Components;
using Content.Shared.Weapons.Melee;
using Robust.Client.GameObjects;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.IntegrationTests.Tests._GraveShift.Body.Looks;

/// <summary>
/// Vulpkanin have official's body and rules, and wear our own markings, too.
/// </summary>
public sealed class VulpkaninTest : LooksTest
{
    private const string OfficialMarkings = "Mobs/Customization/Vulpkanin/";
    private const string HeadState = "head";
    private const string MuzzleState = "snout";
    private const string HeadPattern = "WFMeridianMarkingCorgiHead";
    private const string OwnSnout = "VulpSnout";
    private const string DisplacementKey = "-displacement";
    private static readonly ProtoId<SpeciesPrototype> Vulpkanin = "Vulpkanin";
    private static readonly ProtoId<SpeciesPrototype> Human = "Human";
    private static readonly ResPath Parts = new("Mobs/Species/Vulpkanin/parts.rsi");
    private static readonly ResPath Halves = new("_GraveShift/Mobs/Species/Vulpkanin/torso.rsi");
    private static readonly ResPath Fit = new("_GraveShift/Mobs/Species/Vulpkanin/fit.rsi");
    private static readonly ResPath Snouts = new("Mobs/Customization/Vulpkanin/snout_markings.rsi");
    private static readonly ResPath HeadWithMuzzle = new("_GraveShift/Mobs/Species/Vulpkanin/head.rsi");
    private static readonly ProtoId<DisplacementDataPrototype> FitData = "VulpkaninFit";
    private static readonly ProtoId<DamageTypePrototype> Heat = "Heat";
    private static readonly ProtoId<DamageTypePrototype> Cold = "Cold";
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private static readonly ProtoId<DamageTypePrototype> Slash = "Slash";
    private static readonly ProtoId<DamageModifierSetPrototype> Modifiers = "Vulpkanin";

    [SidedDependency(Side.Client)] private readonly IResourceManager _files = default!;
    [SidedDependency(Side.Server)] private readonly Content.Shared.Damage.Systems.DamageableSystem _damage = default!;

    private Image<Rgba32> Picture(ResPath rsi, string state)
    {
        using var stream = _files.ContentFileRead(SpriteSpecifierSerializer.TextureRoot / rsi / $"{state}.png");
        return Image.Load<Rgba32>(stream);
    }

    private static List<(int X, int Y)> Pixels(Image<Rgba32> picture)
    {
        return Enumerable.Range(0, picture.Width).SelectMany(x => Enumerable.Range(0, picture.Height).Select(y => (x, y))).ToList();
    }

    /// <summary>
    /// Everything that a client draws for something on the server.
    /// </summary>
    private List<SpriteComponent.Layer> Drawn(EntityUid uid)
    {
        return CEntMan.GetComponent<SpriteComponent>(ToClientUid(uid)).LayerData
            .Where(layer => layer is { Blank: false, Visible: true } && layer.State.IsValid)
            .ToList();
    }

    private static bool IsHeadWithMuzzle(SpriteComponent.Layer layer)
    {
        return layer.State.Name == HeadState && layer.ActualRsi!.Path == SpriteSpecifierSerializer.TextureRoot / HeadWithMuzzle;
    }

    /// <summary>
    /// The colours of all muzzles, which are part of the head.
    /// </summary>
    private List<Color> Muzzles(EntityUid uid)
    {
        return Drawn(uid)
            .Where(IsHeadWithMuzzle)
            .Select(layer => layer.Color)
            .ToList();
    }

    private List<string> OfferedSnouts()
    {
        return MarkingMan.GetOffered(Vulpkanin, HumanoidVisualLayers.Snout, Sex.Male).Keys.Order(StringComparer.Ordinal).ToList();
    }

    [Test]
    [Description("The two halves of the torso together are official's torso, from every side.")]
    public void TheHalvesAreOfficialsTorso([Values("m", "f")] string sex)
    {
        using var whole = Picture(Parts, $"torso_{sex}");
        using var chest = Picture(Halves, $"chest_{sex}");
        using var groin = Picture(Halves, $"groin_{sex}");
        Assert.That((chest.Size, groin.Size), Is.EqualTo((whole.Size, whole.Size)));
        var wrong = Pixels(whole).Where(place =>
        {
            var (upper, lower) = (chest[place.X, place.Y], groin[place.X, place.Y]);
            return upper.A > 0 && lower.A > 0 || (upper.A > 0 ? upper : lower) != whole[place.X, place.Y] && whole[place.X, place.Y].A > 0
                   || whole[place.X, place.Y].A == 0 && upper.A + lower.A > 0;
        });
        Assert.That(wrong, Is.Empty);
    }

    [Test]
    [Description("Our head is official's head with official's muzzle on it, from every side.")]
    public void TheHeadIsOfficialsWithItsMuzzle()
    {
        using var head = Picture(Parts, HeadState);
        using var muzzle = Picture(Snouts, MuzzleState);
        using var ours = Picture(HeadWithMuzzle, HeadState);
        Assert.That((head.Size, muzzle.Size), Is.EqualTo((ours.Size, ours.Size)));
        var wrong = Pixels(ours).Where(place =>
        {
            var expected = muzzle[place.X, place.Y].A > 0 ? muzzle[place.X, place.Y] : head[place.X, place.Y];
            return expected.A != ours[place.X, place.Y].A || expected.A > 0 && expected != ours[place.X, place.Y];
        });
        Assert.That(wrong, Is.Empty);
    }

    [Test]
    [Description("The map that cuts loose pixels off our markings moves nothing and never cuts where the body is.")]
    public void TheMapOnlyCutsBesideTheBody()
    {
        using var map = Picture(Fit, "fit");
        var body = new List<Image<Rgba32>>();
        foreach (var state in new[] { "head", "torso_m", "torso_f", "l_arm", "r_arm", "l_hand", "r_hand", "l_leg", "r_leg", "l_foot", "r_foot" })
            body.Add(Picture(Parts, state));
        body.Add(Picture(Snouts, MuzzleState));

        var cut = Pixels(map).Where(place => map[place.X, place.Y].A < 255).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(cut, Is.Not.Empty);
            Assert.That(cut.Where(place => map[place.X, place.Y].A != 0), Is.Empty, "Half cut");
            Assert.That(cut.Where(place => body.Any(picture => picture[place.X, place.Y].A > 0)), Is.Empty, "On the body");
            Assert.That(Pixels(map).Where(place => map[place.X, place.Y] is { A: > 0 } pixel && (pixel.R, pixel.G) != (128, 128)), Is.Empty, "Moved");
        }

        foreach (var picture in body)
            picture.Dispose();
    }

    [Test]
    [Description("The claw tips were drawn for wider feet. Their own maps move all of their pixels onto the feet.")]
    public async Task ClawTipsAreOnTheFeet([Values("L", "R")] string side)
    {
        MarkingPrototype marking = default!;
        DisplacementDataPrototype data = default!;
        await Server.WaitPost(() =>
        {
            marking = SProtoMan.Index<MarkingPrototype>($"WFMeridianMarkingClawTips{side}Foot");
            data = SProtoMan.Index(marking.OtherDisplacements[FitData]);
        });

        var mapState = data.Displacement.SizeMaps[32];
        using var map = Picture(new ResPath(mapState.RsiPath!), mapState.State!);
        using var foot = Picture(Parts, $"{side.ToLowerInvariant()}_foot");
        var specifier = marking.Sprites.Single().Sprite;
        using var claws = Picture(specifier.RsiPath, specifier.RsiState);

        // The map says for each pixel where its colour comes from. The four sides share a picture, and nothing may come from another side.
        var shown = Pixels(map)
            .Select(place => (place.X, place.Y, From: place.X + map[place.X, place.Y].R - 128))
            .Where(place => place.From >= 0 && place.From / 32 == place.X / 32 && claws[place.From, place.Y].A > 0)
            .ToList();
        Assert.That(shown, Has.Count.EqualTo(Pixels(claws).Count(place => claws[place.X, place.Y].A > 0)), "All claws are shown");
        Assert.That(shown.Where(place => foot[place.X, place.Y].A == 0), Is.Empty, "Beside the foot");
    }

    [Test]
    [Description("Markings of official, which were drawn for this body, aren't cut.")]
    public async Task OfficialsMarkingsAreNotCut()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAtPosition(SProtoMan.Index(Vulpkanin).Prototype, Coords);
            var cutting = Body.GetBodyChildren(body)
                .Select(part => SEntMan.GetComponentOrNull<VisualOrganMarkingsComponent>(part.Id))
                .SelectMany(organ => organ?.MarkingsDisplacement ?? [])
                .Where(entry => entry.Value == FitData)
                .Select(entry => entry.Key)
                .ToHashSet();
            Assert.That(cutting, Does.Contain(HumanoidVisualLayers.Chest).And.Contain(HumanoidVisualLayers.Snout).And.Contain(HumanoidVisualLayers.LFoot));

            var officials = MarkingMan.Markings.Values
                .Where(marking => cutting.Contains(marking.BodyPart)
                                  && marking.Sprites.Any(picture => picture.Sprite.RsiPath.ToString().Contains(OfficialMarkings) && !picture.Sprite.RsiPath.ToString().StartsWith('_')))
                .ToList();
            Assert.That(officials, Is.Not.Empty);
            Assert.That(officials.Where(marking => marking.CanBeDisplaced).Select(marking => marking.ID), Is.Empty);
        });
    }

    [Test]
    [Description("Everybody has a muzzle in the colour of the skin, with any snout and without one. Before, our snouts were patterns on a head that had it.")]
    public async Task EverybodyHasOneMuzzle()
    {
        var bodies = new List<(string Name, EntityUid Id)>();
        await Server.WaitPost(() =>
        {
            var species = SProtoMan.Index(Vulpkanin);
            var bare = BareProfile(species, Sex.Male);
            bodies.Add(("without a snout", SpawnCharacter(bare)));
            foreach (var snout in OfferedSnouts())
                bodies.Add((snout, SpawnCharacter(WithMarkings(bare, [snout]))));
        });
        Assert.That(bodies.Select(body => body.Name), Does.Contain(OwnSnout));
        await LetClientSee();

        await Client.WaitAssertion(() =>
        {
            var skin = SkinFor(SProtoMan.Index(Vulpkanin));
            using (Assert.EnterMultipleScope())
            {
                foreach (var (name, body) in bodies)
                    Assert.That(Muzzles(body).Select(Hex), Is.EqualTo(new[] { Hex(skin) }), name);
            }
        });
    }

    [Test]
    [Description("A head that is cut off takes the muzzle and the cut pattern along, and the body keeps neither.")]
    public async Task TheMuzzleLeavesWithTheHead()
    {
        EntityUid body = default, head = default;
        await Server.WaitPost(() =>
        {
            body = SpawnCharacter(WithMarkings(BareProfile(SProtoMan.Index(Vulpkanin), Sex.Male), [OwnSnout]));
            head = Limbs(body).Single(limb => limb.Name == "head").Id;
            TakeOff(head);
        });
        await LetClientSee();

        await Client.WaitAssertion(() =>
        {
            var client = ToClientUid(head);
            var sprite = CEntMan.GetComponent<SpriteComponent>(client);
            var picture = MarkingMan.Markings[OwnSnout].Sprites[0].GetLayerID(OwnSnout);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Muzzles(body), Is.Empty);
                Assert.That(Muzzles(head), Is.EqualTo(new[] { SkinFor(SProtoMan.Index(Vulpkanin)) }));
                Assert.That(Sprites.LayerMapTryGet((client, sprite), picture, out var pattern, false), "The pattern is drawn.");
                Assert.That(Sprites.LayerMapTryGet((client, sprite), picture + DisplacementKey, out _, false), "The pattern is cut.");
                Assert.That(Drawn(head).FindIndex(IsHeadWithMuzzle),
                    Is.LessThan(Drawn(head).IndexOf((SpriteComponent.Layer) sprite[pattern])), "The pattern lies on the muzzle.");
            }
        });
    }

    [Test]
    [Description("Patterns for the head lie on the muzzle, as they did on the old head, which had it in its picture. The corgi's is white there.")]
    public async Task PatternsOfTheHeadLieOnTheMuzzle()
    {
        EntityUid body = default, other = default, head = default;
        await Server.WaitPost(() =>
        {
            var profile = WithMarkings(BareProfile(SProtoMan.Index(Vulpkanin), Sex.Male), [HeadPattern]);
            body = SpawnCharacter(profile);
            other = SpawnCharacter(profile);
            head = Limbs(other).Single(limb => limb.Name == "head").Id;
            TakeOff(head);
        });
        await LetClientSee();

        await Client.WaitAssertion(() =>
        {
            var pattern = (SpriteSpecifier.Rsi) MarkingMan.Markings[HeadPattern].Sprites[0].Sprite;
            using (Assert.EnterMultipleScope())
            {
                foreach (var (name, uid) in new[] { ("Body", body), ("Loose head", head) })
                {
                    var drawn = Drawn(uid);
                    var place = drawn.FindIndex(layer => layer.State.Name == pattern.RsiState);
                    Assert.That(place, Is.GreaterThan(drawn.FindIndex(IsHeadWithMuzzle)).And.GreaterThan(0), name);
                    Assert.That(Muzzles(uid), Has.Count.EqualTo(1), name);
                    Assert.That(drawn.Where(layer => layer.State.Name == MuzzleState), Is.Empty, $"{name}: a second muzzle that would hide the pattern");
                }
            }
        });
    }

    [Test]
    [Description("The maps are for pictures of 32x32. On a taller one the game would stretch them, and the hair would get holes.")]
    public async Task MapsOnlyMovePicturesOfTheirSize()
    {
        var pictures = new List<(string Marking, SpriteSpecifier.Rsi Picture, HashSet<int> Sizes)>();
        await Server.WaitPost(() =>
        {
            var body = SEntMan.SpawnAtPosition(SProtoMan.Index(Vulpkanin).Prototype, Coords);
            foreach (var part in Body.GetBodyChildren(body))
            {
                if (!SEntMan.TryGetComponent(part.Id, out VisualOrganMarkingsComponent? organ))
                    continue;

                foreach (var (layer, map) in organ.MarkingsDisplacement)
                {
                    var sizes = SProtoMan.Index(map).Displacement.SizeMaps.Keys.ToHashSet();
                    foreach (var marking in MarkingMan.Markings.Values.Where(marking => marking.BodyPart == layer && marking.CanBeDisplaced))
                    {
                        if (marking.GroupWhitelist is { } groups && !groups.Contains(organ.MarkingData.Group))
                            continue;

                        pictures.AddRange(marking.Sprites.Select(sprite => (marking.ID, sprite.Sprite, sizes)));
                    }
                }
            }
        });
        Assert.That(pictures.Select(picture => picture.Marking), Does.Contain("HumanHairAfro").And.Contain(HeadPattern).And.Not.Contain("WFMeridianHairAfroHuge"));

        await Client.WaitAssertion(() =>
        {
            var wrong = pictures.Where(picture => Sprites.GetState(picture.Picture).Size is var size && (size.X != size.Y || !picture.Sizes.Contains(size.X)));
            Assert.That(wrong.Select(picture => picture.Marking), Is.Empty);
        });
    }

    [Test]
    [Description("A disguise has the muzzle of the original, once, and a body that only takes over other looks keeps its own.")]
    public async Task DisguisesHaveOneMuzzleAtMost()
    {
        EntityUid human = default, vulpkanin = default, transformed = default;
        await Server.WaitPost(() =>
        {
            var vulpkaninProfile = BareProfile(SProtoMan.Index(Vulpkanin), Sex.Male);
            var humanProfile = BareProfile(SProtoMan.Index(Human), Sex.Male);
            var (realVulpkanin, realHuman) = (SpawnCharacter(vulpkaninProfile), SpawnCharacter(humanProfile));
            human = SpawnCharacter(humanProfile);
            Humanoids.CloneAppearance(realVulpkanin, human);
            vulpkanin = SpawnCharacter(vulpkaninProfile);
            Humanoids.CloneAppearance(realHuman, vulpkanin);
            transformed = SpawnCharacter(vulpkaninProfile);
            Humanoids.CloneSpeciesAppearance(realHuman, transformed);
        });
        await LetClientSee();

        await Client.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Muzzles(human), Has.Count.EqualTo(1), "A human as a Vulpkanin");
                Assert.That(Muzzles(vulpkanin), Is.Empty, "A Vulpkanin as a human");
                Assert.That(Muzzles(transformed), Has.Count.EqualTo(1), "A Vulpkanin that took over the looks of a human");
            }
        });
    }

    [Test]
    [Description("A saved marking whose picture now has more or fewer colours keeps the first ones. A new part gets the last saved colour.")]
    public async Task SavedColorsFitTheNewPictures()
    {
        await Server.WaitAssertion(() =>
        {
            var species = SProtoMan.Index(Vulpkanin);
            var cases = new (string Marking, int Before, int Now)[]
            {
                ("VulpEarFox", 1, 2), ("VulpEarFade", 2, 3), ("VulpSnoutMask", 2, 1), ("VulpSnoutVulpine", 2, 1), ("VulpTailVulp", 4, 2),
            };
            foreach (var (marking, before, now) in cases)
            {
                var looks = MarkingMan.Looks.ConvertBack(BareProfile(species, Sex.Male).Appearance);
                looks = looks with { Markings = [new Marking(marking, PictureColors.Take(before).ToList())] };
                var body = SpawnCharacter(BareProfile(species, Sex.Male).WithCharacterAppearance(MarkingMan.Looks.Convert(looks, Vulpkanin, [])));
                var worn = Looks.Markings(body).Single(worn => worn.MarkingId == marking);
                Assert.That(worn.MarkingColors, Has.Count.EqualTo(now), marking);
                Assert.That(worn.MarkingColors, Is.EqualTo(PictureColors.Take(before).Concat(Enumerable.Repeat(PictureColors[before - 1], now)).Take(now)), marking);
            }
        });
    }

    [Test]
    [Description("Official's rules for hot and cold air, with heat fitted to our gentler numbers, leaping and spilling, and the claws of Goob.")]
    public async Task RulesAreAsAgreed()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAtPosition(SProtoMan.Index(Vulpkanin).Prototype, Coords);
            var temperature = SEntMan.GetComponent<TemperatureDamageComponent>(body);
            var jump = SEntMan.GetComponent<JumpAbilityComponent>(body);
            var claws = SEntMan.GetComponent<MeleeWeaponComponent>(body).Damage.DamageDict;
            var set = SProtoMan.Index(Modifiers);
            using (Assert.EnterMultipleScope())
            {
                Assert.That((temperature.HeatDamageThreshold, temperature.ColdDamageThreshold), Is.EqualTo((320f, 230f)));
                Assert.That(temperature.HeatDamage.DamageDict[Heat].Float(), Is.EqualTo(1.7f).Within(0.001f));
                Assert.That(temperature.ColdDamage.DamageDict[Cold].Float(), Is.EqualTo(0.05f).Within(0.001f));
                Assert.That((set.Coefficients[Heat], set.Coefficients[Cold]), Is.EqualTo((1.15f, 0.85f)));
                Assert.That((jump.JumpDistance, jump.CanCollide, jump.ActionEntity != null), Is.EqualTo((3f, true, true)));
                Assert.That(SEntMan.GetComponent<MessyDrinkerComponent>(body).SpillChance, Is.EqualTo(0.33f));
                Assert.That((claws[Blunt].Float(), claws[Slash].Float()), Is.EqualTo((2f, 3f)));
            }

            Assert.That(_damage.TryChangeDamage(body, new DamageSpecifier { DamageDict = { [Cold] = 20 } }, out var taken, canMiss: false));
            Assert.That(taken.GetTotal().Float(), Is.EqualTo(17f).Within(0.1f), "Cold");
        });
    }
}
