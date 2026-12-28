// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client.Eye.Blinking;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.NPC.HTN;
using Content.Server.Zombies;
using Content.Shared._GraveShift.Eye;
using Content.Shared._Goobstation.Wizard.Mutate;
using Content.Shared.Heretic;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body.Part;
using Content.Shared.Damage.Systems;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.Eye.Blinking;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Sound.Components;
using Content.Shared.Stunnable;
using Content.Shared.Zombies;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Color = Robust.Shared.Maths.Color;

namespace Content.IntegrationTests.Tests._GraveShift.Body.Looks;

/// <summary>
/// Characters blink if official's eyelids fit their eyes. Only the looks change.
/// </summary>
[TestOf(typeof(ClientEyeBlinkingSystem))]
public sealed class BlinkingTest : LooksTest
{
    private const string HumanLids = "Mobs/Species/Human/parts.rsi";
    private const string MothLids = "Mobs/Species/Moth/parts.rsi";
    private const string VoxLids = "Mobs/Species/Vox/parts.rsi";
    private static readonly ProtoId<SpeciesPrototype> Human = "Human";
    private static readonly ProtoId<SpeciesPrototype> Slime = "SlimePerson";
    private static readonly ProtoId<SpeciesPrototype> Moth = "Moth";
    private static readonly ProtoId<SpeciesPrototype> Vox = "Vox";
    private static readonly ProtoId<SpeciesPrototype> Resomi = "Resomi";

    /// <summary>
    /// Who blinks, with which eyelids, and how bright those are compared with the head. All other species keep their eyes open.
    /// </summary>
    private static readonly Dictionary<string, (string File, float Brightness)> Blinking = new()
    {
        ["Arachnid"] = ("Mobs/Species/Arachnid/parts.rsi", 0.9f),
        ["Chitinid"] = (MothLids, 0.9f),
        ["Diona"] = ("Mobs/Species/Diona/parts.rsi", 0.9f),
        ["Dwarf"] = (HumanLids, 0.9f),
        ["Felinid"] = (HumanLids, 0.9f),
        ["Feroxi"] = (HumanLids, 0.9f),
        ["Harpy"] = (HumanLids, 0.9f),
        ["Human"] = (HumanLids, 0.9f),
        ["Moth"] = (MothLids, 0.9f),
        ["Oni"] = (HumanLids, 0.9f),
        ["Reptilian"] = (HumanLids, 0.9f),
        ["Rodentia"] = (HumanLids, 0.9f),
        ["Shadow"] = (HumanLids, 0.25f),
        ["SlimePerson"] = (HumanLids, 0.9f),
        ["Tajaran"] = (HumanLids, 0.9f),
        ["Vox"] = (VoxLids, 0.9f),
        ["Vulpkanin"] = ("Mobs/Species/Vulpkanin/parts.rsi", 0.9f),
        ["Yowie"] = (HumanLids, 0.45f),
    };

    [SidedDependency(Side.Client)] private readonly ClientEyeBlinkingSystem _clientEyes = default!;
    [SidedDependency(Side.Client)] private readonly Content.Client.Body.VisualBodySystem _clientBodies = default!;
    [SidedDependency(Side.Client)] private readonly IResourceCache _cache = default!;
    [SidedDependency(Side.Client)] private readonly IResourceManager _files = default!;
    [SidedDependency(Side.Server)] private readonly BlindableSystem _blindable = default!;
    [SidedDependency(Side.Server)] private readonly MobStateSystem _mobStates = default!;
    [SidedDependency(Side.Server)] private readonly SharedGodmodeSystem _godmode = default!;
    [SidedDependency(Side.Server)] private readonly SleepingSystem _sleeping = default!;
    [SidedDependency(Side.Server)] private readonly ZombieSystem _zombies = default!;

    private EntityUid Spawn(ProtoId<SpeciesPrototype> species, params string[] markings)
    {
        var proto = SProtoMan.Index(species);
        return SpawnCharacter(WithMarkings(BareProfile(proto, proto.Sexes[0]), markings));
    }

    /// <summary>
    /// Presses the button for closing the eyes, whether somebody has it or not.
    /// </summary>
    private void Toggle(EntityUid user)
    {
        var ev = new ToggleEyesActionEvent { Performer = user };
        SEntMan.EventBus.RaiseLocalEvent(user, ev);
    }

    private EntityUid TakeEyes(EntityUid user)
    {
        var eyes = Body.GetBodyOrgans(user).First(organ => SEntMan.HasComponent<EyesComponent>(organ.Id)).Id;
        Assert.That(Body.RemoveOrgan(eyes));
        return eyes;
    }

    /// <summary>
    /// The eyelids that the client has for somebody, from the back to the front.
    /// </summary>
    private List<(int Index, SpriteComponent.Layer Layer)> Eyelids(EntityUid user)
    {
        var uid = ToClientUid(user);
        var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
        return Sprites.LayerMapKeys((uid, sprite))
            .OfType<string>()
            .Where(key => key.StartsWith(ClientEyeBlinkingSystem.LayerPrefix, StringComparison.Ordinal))
            .Select(key => Sprites.LayerMapGet((uid, sprite), key))
            .Order()
            .Select(index => (index, sprite.LayerData[index]))
            .ToList();
    }

    /// <summary>
    /// Whether all eyelids of somebody are closed, after everything has arrived. Null if they have none.
    /// </summary>
    private async Task<bool?> Closed(EntityUid user)
    {
        await LetClientSee();
        bool? closed = null;
        await Client.WaitAssertion(() =>
        {
            var lids = Eyelids(user);
            if (lids.Count == 0)
                return;

            var blinking = CEntMan.GetComponent<EyeBlinkingComponent>(ToClientUid(user));
            closed = lids.All(lid => lid.Layer.Visible) && blinking.Status != BlinkStatus.Normal;
            if (blinking.Status != BlinkStatus.Normal)
                Assert.That(lids.Select(lid => lid.Layer.Visible).Distinct().Count(), Is.EqualTo(1), "Both eyes do the same.");
        });
        return closed;
    }

    private Color HeadColor(EntityUid user)
    {
        var uid = ToClientUid(user);
        return CEntMan.GetComponent<SpriteComponent>(uid).LayerData[Sprites.LayerMapGet(uid, HumanoidVisualLayers.Head)].Color;
    }

    private static void SameColor(Color found, Color head, float brightness, string who)
    {
        var expected = new Color(head.R * brightness, head.G * brightness, head.B * brightness);
        Assert.That(found.RByte, Is.EqualTo(expected.RByte).Within(1), who);
        Assert.That(found.GByte, Is.EqualTo(expected.GByte).Within(1), who);
        Assert.That(found.BByte, Is.EqualTo(expected.BByte).Within(1), who);
    }

    private async Task CheckColor(EntityUid user, Color skin, string who)
    {
        await LetClientSee();
        await Client.WaitAssertion(() =>
        {
            Assert.That(Hex(HeadColor(user)), Is.EqualTo(Hex(skin)), who);
            var lids = Eyelids(user);
            Assert.That(lids, Is.Not.Empty, who);
            foreach (var (_, lid) in lids)
                SameColor(lid.Color, skin, 0.9f, who);
        });
    }

    /// <summary>
    /// The coloured places of a picture, for each side and with all its frames.
    /// </summary>
    private HashSet<(int Side, int X, int Y)> Places(ResPath file, string state, byte faint = 0)
    {
        var rsi = _cache.GetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / file).RSI;
        Assert.That(rsi.TryGetState(state, out var found), $"{file} {state}");
        using var stream = _files.ContentFileRead(SpriteSpecifierSerializer.TextureRoot / file / $"{state}.png");
        using var image = Image.Load<Rgba32>(stream);
        var (width, height) = (rsi.Size.X, rsi.Size.Y);
        var sides = found!.RsiDirections == RsiDirectionType.Dir1 ? 1 : 4;
        var places = new HashSet<(int, int, int)>();
        for (var frame = 0; frame < sides * found.DelayCount; frame++)
        {
            var (left, top) = (frame % (image.Width / width) * width, frame / (image.Width / width) * height);
            for (var x = 0; x < width; x++)
            {
                for (var y = 0; y < height; y++)
                {
                    if (image[left + x, top + y].A > faint)
                        places.Add((frame / found.DelayCount, x, y));
                }
            }
        }

        return places;
    }

    private HashSet<(int Side, int X, int Y)> Places(EyelidsPrototype eyelids)
    {
        var rsi = _cache.GetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / eyelids.Eyelids).RSI;
        var names = rsi.Select(state => state.StateId.Name!).Where(name => name.StartsWith("eyelid", StringComparison.Ordinal)).ToList();
        Assert.That(names, Is.Not.Empty, eyelids.ID);
        return names.SelectMany(name => Places(eyelids.Eyelids, name)).ToHashSet();
    }

    [Test]
    [Description("The eyelids cover all of the eyes and nothing else, seen from every side.")]
    public async Task EyelidsFitTheEyes()
    {
        await Client.WaitAssertion(() =>
        {
            foreach (var eyelids in CProtoMan.EnumeratePrototypes<EyelidsPrototype>())
                Assert.That(Places(eyelids).SetEquals(Places(eyelids.Eyes.RsiPath, eyelids.Eyes.RsiState)), eyelids.ID);
        });
    }

    [Test]
    [Description("A marking that is partly over the eyelids either covers them or keeps the eyes open.")]
    public async Task MarkingsOverTheEyesAreSorted()
    {
        await Client.WaitAssertion(() =>
        {
            var unknown = new List<string>();
            foreach (var species in AllSpecies().Where(species => Blinking.ContainsKey(species.ID)))
            {
                var all = CProtoMan.EnumeratePrototypes<EyelidsPrototype>().ToList();
                var eyelids = all.FirstOrDefault(e => e.ID == species.ID) ?? all.Single(e => e.ID == "Human");
                Assert.That(eyelids.Eyelids.ToString(), Does.EndWith(Blinking[species.ID].File), species.ID);
                var places = Places(eyelids);
                foreach (var marking in MarkingMan.Markings.Values)
                {
                    if (!species.Sexes.Any(sex => Looks.CanWear(marking, species.ID, sex)))
                        continue;

                    var known = eyelids.CoveredBy.Contains(marking.ID) || eyelids.NotWith.Contains(marking.ID);
                    var painted = marking.Sprites
                        .Where(picture => (picture.Layer ?? marking.BodyPart) == HumanoidVisualLayers.Eyes)
                        .SelectMany(picture => Places(picture.Sprite.RsiPath, picture.Sprite.RsiState))
                        .ToHashSet();
                    if (!known && painted.Overlaps(places) && !painted.IsSubsetOf(places))
                        unknown.Add($"{marking.ID} on {species.ID}");
                }
            }

            Assert.That(unknown, Is.Empty);
        });
    }

    [Test]
    [Description("A marking that paints most of the face around the eyes and the place of the eyelids gives them its colour or keeps the eyes open.")]
    public async Task PaintedFacesAreSorted()
    {
        await Client.WaitAssertion(() =>
        {
            var unknown = new List<string>();
            var all = CProtoMan.EnumeratePrototypes<EyelidsPrototype>().ToList();
            var used = new HashSet<string>();
            foreach (var species in AllSpecies().Where(species => Blinking.ContainsKey(species.ID)))
            {
                var eyelids = all.FirstOrDefault(e => e.ID == species.ID) ?? all.Single(e => e.ID == "Human");
                var places = Places(eyelids);
                var around = places
                    .SelectMany(p => new[] { (p.Side, p.X - 1, p.Y), (p.Side, p.X + 1, p.Y), (p.Side, p.X, p.Y - 1), (p.Side, p.X, p.Y + 1) })
                    .ToHashSet();
                around.ExceptWith(places);
                around.IntersectWith(HeadPlaces(species));
                Assert.That(around, Is.Not.Empty, species.ID);
                foreach (var marking in MarkingMan.Markings.Values)
                {
                    if (!species.Sexes.Any(sex => Looks.CanWear(marking, species.ID, sex)))
                        continue;

                    // What lies between the head and the eyes, without faint shades.
                    var painted = marking.Sprites
                        .Where(picture => (picture.Layer ?? marking.BodyPart) is HumanoidVisualLayers.Head or HumanoidVisualLayers.Snout)
                        .ToDictionary(picture => picture.Sprite.RsiState, picture => Places(picture.Sprite.RsiPath, picture.Sprite.RsiState, 100));
                    if (eyelids.ColorFrom.TryGetValue(marking.ID, out var state))
                    {
                        used.Add($"{eyelids.ID} {marking.ID}");
                        Assert.That(painted, Does.ContainKey(state), marking.ID);
                        Assert.That(painted[state].Count(places.Contains), Is.EqualTo(painted.Values.Max(p => p.Count(places.Contains))), marking.ID);
                        continue;
                    }

                    var face = painted.Values.SelectMany(p => p).ToHashSet();
                    if (!eyelids.NotWith.Contains(marking.ID)
                        && face.Count(places.Contains) * 2 > places.Count
                        && face.Count(around.Contains) * 2 > around.Count)
                        unknown.Add($"{marking.ID} on {species.ID}");
                }
            }

            Assert.That(unknown, Is.Empty);
            Assert.That(used, Is.EquivalentTo(all.SelectMany(e => e.ColorFrom.Keys.Select(marking => $"{e.ID} {marking}"))));
        });
    }

    /// <summary>
    /// The coloured places of the head that a species is born with.
    /// </summary>
    private HashSet<(int Side, int X, int Y)> HeadPlaces(SpeciesPrototype species)
    {
        var uid = CEntMan.Spawn(species.DollPrototype, MapCoordinates.Nullspace);
        _clientBodies.Redraw(uid);
        var head = CEntMan.GetComponent<SpriteComponent>(uid).LayerData[Sprites.LayerMapGet(uid, HumanoidVisualLayers.Head)];
        var places = Places(head.ActualRsi!.Path, head.State.Name!);
        CEntMan.DeleteEntity(uid);
        return places;
    }

    [Test]
    [Description("On a face that a marking paints, the eyelids have the colour of the marking as long as it is shown.")]
    public async Task ColorFollowsPaintedFaces()
    {
        var paint = Color.FromHex("#AA1111");
        var other = Color.FromHex("#3355BB");
        var faces = new (string Species, string Marking, Color[] Colors, Color Expected)[]
        {
            ("Rodentia", "RodentiaHeadBasic", [paint], paint),
            ("Rodentia", "RodentiaHeadRound", [paint, other], other),
            ("Reptilian", "TRexHead", [paint, other, other], paint),
            ("Harpy", "BonemaskBeak", [paint], paint),
            ("Vox", "BonemaskBeak", [paint], paint),
            ("Chitinid", "SnoutBug", [paint, other], other),
            ("Arachnid", "ArachnidHeadSegments", [paint, other], other),
        };
        foreach (var (species, marking, colors, expected) in faces)
        {
            var who = $"{species} {marking}";
            EntityUid user = default;
            await Server.WaitPost(() =>
            {
                user = Spawn(species);
                Humanoids.AddMarking(user, marking, colors);
                Toggle(user);
            });
            Assert.That(await Closed(user), Is.True, who);
            await CheckLids(user, expected, who);

            // Something that hides the snout shows the head again.
            if (SProtoMan.Index<MarkingPrototype>(marking).BodyPart == HumanoidVisualLayers.Snout)
            {
                await Server.WaitPost(() => Humanoids.SetLayerVisibility(user, HumanoidVisualLayers.Snout, false));
                Assert.That(await Closed(user), Is.True, who);
                await CheckLids(user, SkinFor(SProtoMan.Index<SpeciesPrototype>(species)), who, false);
            }

            await Server.WaitPost(() => SEntMan.DeleteEntity(user));
        }

        EntityUid robot = default, shadow = default;
        await Server.WaitPost(() =>
        {
            robot = Spawn(Vox, "AurelianVoxRoboticHead");
            shadow = Spawn(Human, "Shadow");
            Toggle(robot);
            Toggle(shadow);
        });
        Assert.That(await Closed(robot), Is.Null);
        Assert.That(await Closed(shadow), Is.Null);

        async Task CheckLids(EntityUid user, Color color, string who, bool painted = true)
        {
            await Client.WaitAssertion(() =>
            {
                Assert.That(Hex(HeadColor(user)) != Hex(color), Is.EqualTo(painted), who);
                foreach (var (_, lid) in Eyelids(user))
                    SameColor(lid.Color, color, 0.9f, who);
            });
        }
    }

    [Test]
    [Description("Which species close their eyes, with which picture and colour. Open eyes look the same as before.")]
    public async Task EverySpecies()
    {
        foreach (var species in AllSpecies())
        {
            EntityUid user = default;
            var humanoid = false;
            await Server.WaitPost(() =>
            {
                humanoid = HasLooks(species);
                if (humanoid)
                    user = Spawn(species.ID);
            });
            if (!humanoid)
                continue;

            var before = await Look(user);
            await Server.WaitPost(() => Toggle(user));
            var closed = await Look(user);
            var changes = LooksRecord.Differences(before, closed).ToList();
            if (Blinking.TryGetValue(species.ID, out var expected))
            {
                await Client.WaitAssertion(() =>
                {
                    var lids = Eyelids(user);
                    Assert.That(lids, Is.Not.Empty, species.ID);
                    Assert.That(changes, Has.Count.EqualTo(lids.Count), species.ID);
                    Assert.That(changes, Has.All.Matches<string>(line => line.StartsWith($"+ {ClientEyeBlinkingSystem.LayerPrefix}", StringComparison.Ordinal)), species.ID);
                    foreach (var (index, lid) in lids)
                    {
                        Assert.That(lid.ActualRsi!.Path.ToString(), Does.EndWith(expected.File), species.ID);
                        SameColor(lid.Color, HeadColor(user), expected.Brightness, species.ID);
                        Assert.That(index, Is.GreaterThan(Sprites.LayerMapGet(ToClientUid(user), HumanoidVisualLayers.Eyes)), species.ID);
                        // Glasses, masks, hats and hair stay above.
                        foreach (var above in new[] { "eyes", "mask", "head" })
                            Assert.That(index, Is.LessThan(Sprites.LayerMapGet(ToClientUid(user), above)), $"{species.ID} {above}");
                    }
                });
            }
            else
            {
                Assert.That(changes, Is.EqualTo(new[] { "no difference" }), species.ID);
                await Client.WaitAssertion(() => Assert.That(Eyelids(user), Is.Empty, species.ID));
            }

            await Server.WaitPost(() => Toggle(user));
            Assert.That(await Look(user), Is.EqualTo(before), species.ID);
            await Server.WaitPost(() => SEntMan.DeleteEntity(user));
        }
    }

    [Test]
    [Description("The client blinks by itself every few seconds. The server doesn't send anything for it.")]
    public async Task BlinksByItself()
    {
        var people = new Dictionary<string, EntityUid>();
        await Server.WaitPost(() =>
        {
            foreach (var species in AllSpecies().Where(HasLooks))
                people[species.ID] = Spawn(species.ID);
        });
        await LetClientSee();
        var sent = people.ToDictionary(p => p.Key, p => SEntMan.GetComponentOrNull<EyeBlinkingComponent>(p.Value)?.LastModifiedTick);

        var seen = new HashSet<string>();
        var opened = new HashSet<string>();
        // Up to ten seconds between two blinks, and the first one after coming into sight is left out.
        for (var i = 0; i < 1000 && opened.Count < Blinking.Count; i++)
        {
            await RunTicksSync(1);
            await Client.WaitPost(() =>
            {
                foreach (var (species, user) in people)
                {
                    var lids = Eyelids(user);
                    if (lids.Any(lid => lid.Layer.Visible))
                        seen.Add(species);
                    else if (seen.Contains(species))
                        opened.Add(species);
                }
            });
        }

        Assert.That(seen, Is.EquivalentTo(Blinking.Keys));
        Assert.That(opened, Is.EquivalentTo(Blinking.Keys), "Eyes open again.");
        foreach (var (species, user) in people.Where(p => Blinking.ContainsKey(p.Key)))
            Assert.That(SEntMan.GetComponentOrNull<EyeBlinkingComponent>(user)?.LastModifiedTick, Is.EqualTo(sent[species]), species);
    }

    [Test]
    [Description("Eyelids follow the colour of the head: a new skin, zombies, hulks and ghouls.")]
    public async Task ColorFollowsTheSkin()
    {
        var skin = Color.FromHex("#336699");
        EntityUid painted = default, zombie = default, hulk = default, ghoul = default;
        Color zombieSkin = default, hulkSkin = default, ghoulSkin = default;
        await Server.WaitPost(() =>
        {
            painted = Spawn(Human);
            zombie = Spawn(Human);
            hulk = Spawn(Slime);
            ghoul = Spawn(Human);
        });
        await CheckColor(painted, SkinFor(SProtoMan.Index(Human)), "before");
        await Server.WaitPost(() =>
        {
            Humanoids.SetSkinColor(painted, skin, verify: false);
            _zombies.ZombifyEntity(zombie);
            // A zombie is a new body.
            var query = SEntMan.AllEntityQueryEnumerator<ZombieComponent>();
            Assert.That(query.MoveNext(out zombie, out _));
            SEntMan.RemoveComponent<HTNComponent>(zombie);
            SEntMan.AddComponent(hulk, new HulkComponent { LaserEyes = true });
            Humanoids.TryGetColors(zombie, out zombieSkin, out _);
            SEntMan.EnsureComponent<GhoulComponent>(ghoul);
            Humanoids.TryGetColors(ghoul, out ghoulSkin, out _);
            Humanoids.TryGetColors(hulk, out hulkSkin, out _);
        });
        await CheckColor(painted, skin, "painted");
        await CheckColor(zombie, zombieSkin, "zombie");
        await CheckColor(hulk, hulkSkin, "hulk");
        await CheckColor(ghoul, ghoulSkin, "ghoul");
        Assert.That(Hex(zombieSkin), Is.Not.EqualTo(Hex(SkinFor(SProtoMan.Index(Human)))), "zombie");
        Assert.That(Hex(hulkSkin), Is.Not.EqualTo(Hex(SkinFor(SProtoMan.Index(Slime)))), "hulk");
        Assert.That(Hex(ghoulSkin), Is.Not.EqualTo(Hex(SkinFor(SProtoMan.Index(Human)))), "ghoul");

        // Somebody who is asleep stays asleep while the colour changes.
        await Server.WaitPost(() => Toggle(painted));
        Assert.That(await Closed(painted), Is.True);
        await Server.WaitPost(() => Humanoids.SetSkinColor(painted, HairColor, verify: false));
        Assert.That(await Closed(painted), Is.True);
        await CheckColor(painted, HairColor, "closed");
    }

    [Test]
    [Description("No eyelids without eyes or without a head. Closed eyes that are put in again are closed.")]
    public async Task LostEyesAndHeads()
    {
        EntityUid eyeless = default, eyes = default, headless = default, slime = default;
        await Server.WaitPost(() =>
        {
            eyeless = Spawn(Human);
            headless = Spawn(Human);
            slime = Spawn(Slime);
            foreach (var user in new[] { eyeless, headless, slime })
                Toggle(user);
        });
        foreach (var user in new[] { eyeless, headless, slime })
            Assert.That(await Closed(user), Is.True);

        await Server.WaitPost(() =>
        {
            eyes = TakeEyes(eyeless);
            TakeOff(Limbs(headless).First(limb => limb.Name == "head").Id);
            TakeOff(Limbs(slime).First(limb => limb.Name == "head").Id);
        });
        foreach (var user in new[] { eyeless, headless, slime })
            Assert.That(await Closed(user), Is.Null);

        await Server.WaitPost(() =>
        {
            var head = Body.GetBodyChildrenOfType(eyeless, BodyPartType.Head).Single().Id;
            Assert.That(Body.InsertOrgan(head, eyes, "eyes"));
            Assert.That(SEntMan.GetComponent<EyeBlinkingComponent>(eyeless).Status.HasFlag(BlinkStatus.EyesClosed));
        });
        Assert.That(await Closed(eyeless), Is.True);
    }

    [Test]
    [Description("Sleeping and blind people have their eyes closed. Dying alone leaves them open.")]
    public async Task SleepingBlindAndDead()
    {
        EntityUid sleeper = default, blind = default, dead = default, button = default;
        await Server.WaitAssertion(() =>
        {
            sleeper = Spawn(Human);
            blind = Spawn(Slime);
            dead = Spawn(Moth);
            button = Spawn(Vox);
            _godmode.EnableGodmode(sleeper); // There is no air here, and choking would wake them.
            Assert.That(_sleeping.TrySleeping(sleeper));
            _blindable.AdjustEyeDamage(blind, SEntMan.GetComponent<BlindableComponent>(blind).MaxDamage);
            _mobStates.ChangeMobState(dead, MobState.Dead);
            Toggle(button);
        });
        Assert.That(await Closed(sleeper), Is.True, "asleep");
        Assert.That(await Closed(blind), Is.True, "blind");
        Assert.That(await Closed(dead), Is.False, "dead");
        Assert.That(await Closed(button), Is.True, "closed by the button");

        // Nothing opens them by chance.
        for (var i = 0; i < 40; i++)
        {
            await RunTicksSync(15);
            await Client.WaitAssertion(() =>
            {
                foreach (var (user, name) in new[] { (sleeper, "asleep"), (blind, "blind"), (button, "button") })
                    Assert.That(Eyelids(user).All(lid => lid.Layer.Visible), name);
                Assert.That(Eyelids(dead).Any(lid => lid.Layer.Visible), Is.False);
            });
        }

        // Waking up takes these away too. If it all happens in one tick, the client warns about it, which has nothing to do with eyes.
        await Server.WaitPost(() =>
        {
            SEntMan.RemoveComponent<StunnedComponent>(sleeper);
            SEntMan.RemoveComponent<KnockedDownComponent>(sleeper);
            SEntMan.RemoveComponent<SpamEmitSoundComponent>(sleeper);
        });
        Assert.That(await Closed(sleeper), Is.True, "still asleep");

        await Server.WaitAssertion(() =>
        {
            Assert.That(_sleeping.TryWaking(sleeper, true));
            _blindable.AdjustEyeDamage(blind, -SEntMan.GetComponent<BlindableComponent>(blind).EyeDamage);
            _mobStates.ChangeMobState(button, MobState.Dead);
        });
        Assert.That(await Closed(sleeper), Is.False, "awake");
        Assert.That(await Closed(blind), Is.False, "healed");
        Assert.That(await Closed(button), Is.True, "dead with closed eyes");
    }

    [Test]
    [Description("Death ends the sleep, so whoever dies asleep opens the eyes. Eyes closed with the button and those of the blind stay closed.")]
    public async Task DyingAsleep()
    {
        EntityUid sleeper = default, button = default, blind = default;
        await Server.WaitAssertion(() =>
        {
            sleeper = Spawn(Human);
            button = Spawn(Human);
            blind = Spawn(Human);
            Toggle(button);
            foreach (var user in new[] { sleeper, button, blind })
            {
                _godmode.EnableGodmode(user); // There is no air here, and choking would wake them.
                Assert.That(_sleeping.TrySleeping(user));
            }

            // This comes last, because godmode heals the eyes.
            _blindable.AdjustEyeDamage(blind, SEntMan.GetComponent<BlindableComponent>(blind).MaxDamage);
        });
        foreach (var user in new[] { sleeper, button, blind })
            Assert.That(await Closed(user), Is.True, "asleep");

        await Server.WaitPost(() =>
        {
            foreach (var user in new[] { sleeper, button, blind })
            {
                // See SleepingBlindAndDead.
                SEntMan.RemoveComponent<StunnedComponent>(user);
                SEntMan.RemoveComponent<KnockedDownComponent>(user);
                SEntMan.RemoveComponent<SpamEmitSoundComponent>(user);
            }
        });
        await LetClientSee();
        await Server.WaitPost(() =>
        {
            foreach (var user in new[] { sleeper, button, blind })
                _mobStates.ChangeMobState(user, MobState.Dead);
        });
        Assert.That(await Closed(sleeper), Is.False, "died asleep");
        Assert.That(await Closed(button), Is.True, "closed by the button");
        Assert.That(await Closed(blind), Is.True, "blind");
    }

    [Test]
    [Description("Eye patches and fringes cover the eyelids. Eyes that a marking made bigger stay open.")]
    public async Task MarkingsOverTheEyes()
    {
        EntityUid patch = default, tattoo = default, bigger = default;
        await Server.WaitPost(() =>
        {
            patch = Spawn(Human, "GauzeLefteyePad", "TattooEyeRight");
            tattoo = Spawn(Human, "TattooEyeRight");
            bigger = Spawn(Moth, "MothBiggerEyes");
            foreach (var user in new[] { patch, tattoo, bigger })
                Toggle(user);
        });

        Assert.That(await Closed(patch), Is.True);
        Assert.That(await Closed(tattoo), Is.True);
        Assert.That(await Closed(bigger), Is.Null);
        await Check();

        // After everything was drawn anew, and with another marking on top.
        await Server.WaitPost(() =>
        {
            Humanoids.SetSkinColor(patch, HairColor, verify: false);
            Humanoids.AddMarking(tattoo, "GauzeBlindfold", Color.White);
        });
        Assert.That(await Closed(patch), Is.True);
        Assert.That(await Closed(tattoo), Is.True);
        await Check();

        async Task Check()
        {
            await Client.WaitAssertion(() =>
            {
                foreach (var user in new[] { patch, tattoo })
                {
                    var uid = ToClientUid(user);
                    var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
                    var lids = Eyelids(user);
                    Assert.That(lids, Has.Count.EqualTo(2));
                    foreach (var key in Sprites.LayerMapKeys((uid, sprite)).OfType<string>().ToList())
                    {
                        var index = Sprites.LayerMapGet((uid, sprite), key);
                        if (key.StartsWith("Gauze", StringComparison.Ordinal))
                            Assert.That(index, Is.GreaterThan(lids[^1].Index), key);
                    }
                }
            });
        }
    }

    [Test]
    [Description("Copied looks bring the eyelids of the copied eyes.")]
    public async Task CopiedLooks()
    {
        EntityUid human = default, resomi = default, vox = default;
        await Server.WaitPost(() =>
        {
            human = Spawn(Human);
            resomi = Spawn(Resomi);
            vox = Spawn(Vox);
            Humanoids.CloneAppearance(vox, human);
            Humanoids.CloneAppearance(vox, resomi);
        });
        foreach (var user in new[] { human, resomi })
        {
            Assert.That(await Closed(user), Is.False);
            await Client.WaitAssertion(() =>
                Assert.That(Eyelids(user).Select(lid => lid.Layer.ActualRsi!.Path.ToString()), Has.All.EndsWith(VoxLids)));
        }

        await Server.WaitPost(() =>
        {
            Humanoids.CloneAppearance(resomi, vox);
            var bird = Spawn(Resomi);
            Humanoids.CloneAppearance(bird, vox);
        });
        Assert.That(await Closed(vox), Is.Null);
    }

    [Test]
    [Description("The characters in windows are only on the client. They don't blink.")]
    public async Task WindowsKeepStill()
    {
        var human = SProtoMan.Index(Human);
        var dolls = new List<EntityUid>();
        await Client.WaitPost(() =>
        {
            dolls.Add(CEntMan.Spawn(human.DollPrototype, MapCoordinates.Nullspace));
            dolls.Add(CEntMan.Spawn(human.Prototype, MapCoordinates.Nullspace));
        });
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            foreach (var doll in dolls)
            {
                _clientBodies.Redraw(doll);
                _clientEyes.UpdateEyelids(doll);
                Assert.That(Sprites.LayerMapKeys((doll, CEntMan.GetComponent<SpriteComponent>(doll))).OfType<string>().Any(key => key.StartsWith(ClientEyeBlinkingSystem.LayerPrefix, StringComparison.Ordinal)), Is.False);
                CEntMan.DeleteEntity(doll);
            }
        });
    }
}
