// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Content.Goobstation.Shared.CloneProjector;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Cloning;
using Content.Server.NPC.HTN;
using Content.Server.Zombies;
using Content.Shared._Goobstation.Wizard.MagicMirror;
using Content.Shared._Goobstation.Wizard.Mutate;
using Content.Shared.Body.Components;
using Content.Shared.Cloning;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.MagicMirror;
using Content.Shared.Preferences;
using Content.Shared.Zombies;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Body.Looks;

/// <summary>
/// Looks that change during a round: hulks, zombies, recoloured limbs, clones, disguises, holograms and mirrors. The
/// files in Records/Special hold what the client draws.
/// </summary>
[TestOf(typeof(SharedHumanoidAppearanceSystem))]
public sealed class SpecialLooksTest : LooksTest
{
    private const string Folder = "Special";

    /// <summary>
    /// The number at the end of a wound's picture.
    /// </summary>
    private static readonly Regex HowBad = new("(?<=_(Brute|Burn))_[0-9]+");

    private static readonly EntProtoId HoloProjector = "ClothingBeltGeminiHoloProjector";
    private static readonly EntProtoId Mirror = "Mirror";
    private static readonly ProtoId<CloningSettingsPrototype> CloningPod = "CloningPod";
    private static readonly ProtoId<SpeciesPrototype> Human = "Human";
    private static readonly ProtoId<SpeciesPrototype> Reptilian = "Reptilian";

    /// <summary>
    /// The limbs that a second skin colours.
    /// </summary>
    private static readonly HumanoidVisualLayers[] SecondSkinLayers =
    [
        HumanoidVisualLayers.Chest, HumanoidVisualLayers.RArm, HumanoidVisualLayers.LArm, HumanoidVisualLayers.RHand,
        HumanoidVisualLayers.LHand, HumanoidVisualLayers.RLeg, HumanoidVisualLayers.LLeg, HumanoidVisualLayers.RFoot,
        HumanoidVisualLayers.LFoot, HumanoidVisualLayers.Groin,
    ];

    [SidedDependency(Side.Server)] private readonly CloningSystem _cloning = default!;
    [SidedDependency(Side.Server)] private readonly InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;
    [SidedDependency(Side.Server)] private readonly ZombieSystem _zombies = default!;

    private List<EntityUid> Everyone<T>() where T : IComponent
    {
        var found = new List<EntityUid>();
        var query = SEntMan.AllEntityQueryEnumerator<T>();
        while (query.MoveNext(out var uid, out _))
            found.Add(uid);
        return found;
    }

    private EntityUid? Clone(EntityUid original)
    {
        return _cloning.TryCloning(original, _transform.GetMapCoordinates(original), CloningPod, out var clone) ? clone : null;
    }

    private static List<string> OnlyLimbs(List<string> lines)
    {
        return lines.Where(l => Enum.TryParse<HumanoidVisualLayers>(l.Split(": ")[0], out _)).ToList();
    }

    /// <summary>
    /// For looks where the order can't be compared. The limbs of a kobold, for example, have no fixed order: it depends
    /// on what the client saw first.
    /// </summary>
    private static List<string> Sorted(List<string> look)
    {
        return look.Order(StringComparer.Ordinal).ToList();
    }

    private static List<string> WithoutOwnTail(List<string> look)
    {
        return look.Where(l => l.Split(": ")[0] is not (nameof(HumanoidVisualLayers.Tail) or nameof(HumanoidVisualLayers.HeadTop))).ToList();
    }

    private static void Add(List<string> page, string title, List<string> look, List<string> compared)
    {
        page.Add(string.Empty);
        page.Add($"== {title}");
        page.AddRange(LooksRecord.Differences(OnlySeen(compared), OnlySeen(look)));
    }

    /// <summary>
    /// A dressed up character with an unusual size, so that a size that isn't copied shows.
    /// </summary>
    private HumanoidCharacterProfile SizedProfile(SpeciesPrototype species)
    {
        return DressedProfile(species, ChooseMarkings(species)).WithHeight(0.01f).WithWidth(10);
    }

    [Test]
    [Description("Hulks, zombies, recoloured limbs and clones of every species look as recorded.")]
    public async Task ChangedLooksOfEverySpecies()
    {
        var cases = new List<(string Species, EntityUid Usual, EntityUid Hulk, EntityUid Skin, EntityUid Painted, EntityUid? Zombie, EntityUid? Clone)>();
        await Server.WaitAssertion(() =>
        {
            foreach (var species in AllSpecies().Where(HasLooks))
            {
                var profile = SizedProfile(species);
                var usual = SpawnCharacter(profile);

                var hulk = SpawnCharacter(profile);
                SEntMan.AddComponent(hulk, new HulkComponent { LaserEyes = true });

                var skin = SpawnCharacter(profile);
                foreach (var layer in SecondSkinLayers)
                    Looks.SetCustomLayer(skin, layer, HairColor, "unshaded");

                // The skin and eyes change, but the markings keep their own colours.
                var painted = SpawnCharacter(profile);
                Humanoids.SetSkinColor(painted, BeardColor, verify: false);
                Looks.SetEyeColor(painted, HairColor);

                // Turning a creature without blood into a zombie logs errors.
                if (!SEntMan.HasComponent<BloodstreamComponent>(usual))
                {
                    cases.Add((species.ID, usual, hulk, skin, painted, null, SizedClone(usual, species)));
                    continue;
                }

                var before = Everyone<ZombieComponent>();
                _zombies.ZombifyEntity(SpawnCharacter(profile));
                var zombies = Everyone<ZombieComponent>().Except(before).ToList();
                foreach (var zombie in zombies)
                {
                    // It would attack those who stand next to it.
                    SEntMan.RemoveComponent<HTNComponent>(zombie);
                }

                cases.Add((species.ID, usual, hulk, skin, painted, zombies.Count == 0 ? null : zombies.Single(), SizedClone(usual, species)));
            }
        });

        await LetClientSee();
        var pages = new Dictionary<string, List<string>>();
        var usualLooks = new Dictionary<string, List<string>>();
        await Client.WaitPost(() =>
        {
            foreach (var item in cases)
            {
                var page = pages[item.Species] =
                [
                    $"What changes in the looks of a dressed up {item.Species}. {nameof(LooksRecord)} says how to renew this file.",
                    "Only what is seen. The usual look is in the file of the species.",
                ];
                var usual = usualLooks[item.Species] = SnapshotServerEntity(item.Usual);
                Add(page, "hulk with laser eyes", Sorted(SnapshotServerEntity(item.Hulk)), Sorted(usual));
                Add(page, "limbs with a colour and a shader of their own, as a second skin gives", Sorted(SnapshotServerEntity(item.Skin)), Sorted(usual));
                Add(page, "another colour of skin and eyes", SnapshotServerEntity(item.Painted), usual);
                // A zombie is a new body with markings and hair by chance. Only its limbs and eyes are always the same.
                if (item.Zombie is { } zombie)
                    Add(page, "zombie, only limbs and eyes", OnlyLimbs(SnapshotServerEntity(zombie)), OnlyLimbs(usual));
                else
                    page.AddRange([string.Empty, "== zombie", "has no blood, was not tried"]);
                if (item.Clone is { } clone)
                    Add(page, "clone", SnapshotServerEntity(clone), usual);
                else
                    page.AddRange([string.Empty, "== clone", "can't be cloned"]);
            }
        });

        await Server.WaitPost(() =>
        {
            foreach (var item in cases)
            {
                foreach (var layer in SecondSkinLayers)
                    Looks.RemoveCustomLayer(item.Skin, layer);
                SEntMan.RemoveComponent<HulkComponent>(item.Hulk);
            }
        });
        await LetClientSee();
        await Client.WaitPost(() =>
        {
            foreach (var item in cases)
            {
                var usual = Sorted(usualLooks[item.Species]);
                Add(pages[item.Species], "limbs without that colour and shader again", Sorted(SnapshotServerEntity(item.Skin)), usual);
                // The own tail and horns of a kobold, monkey or scurret are looked at in OrganDrawingTest.
                Add(pages[item.Species], "no hulk any more, an own tail and horns were not looked at",
                    WithoutOwnTail(Sorted(SnapshotServerEntity(item.Hulk))), WithoutOwnTail(usual));
            }
        });

        Assert.Multiple(() =>
        {
            foreach (var (species, page) in pages)
                LooksRecord.Check($"{Folder}/{species}.txt", page);
        });
        LooksRecord.FinishRewriting();
        return;

        EntityUid? SizedClone(EntityUid original, SpeciesPrototype species)
        {
            var clone = Clone(original);
            if (clone != null)
                Assert.That(Looks.Size(clone.Value), Is.EqualTo(Looks.Size(original)), $"The size of a cloned {species.ID}");
            return clone;
        }
    }

    [Test]
    [Description("A creature that keeps its species but gets the looks of another one looks as recorded.")]
    public async Task ATransformedCreatureKeepsLooks()
    {
        var cases = new List<(string Name, EntityUid Before, EntityUid After)>();
        await Server.WaitAssertion(() =>
        {
            var species = AllSpecies().Where(HasLooks).ToList();
            for (var i = 0; i < species.Count; i++)
            {
                var other = species[(i + 1) % species.Count];
                var original = SpawnCharacter(SizedProfile(species[i]));
                var before = SpawnCharacter(BareProfile(other, other.Sexes[^1]));
                var after = SpawnCharacter(BareProfile(other, other.Sexes[^1]));
                Humanoids.SetSkinColor(after, BeardColor, verify: false);
                Looks.SetEyeColor(after, HairColor);
                Humanoids.CloneSpeciesAppearance(original, after);
                cases.Add(($"a {other.ID} with the looks of a {species[i].ID}", before, after));
                Assert.That(Looks.Size(after), Is.EqualTo(Looks.Size(original)), $"The size of {cases[^1].Name}");
            }
        });

        await LetClientSee();
        var page = new List<string>
        {
            $"What a creature that keeps its species takes over from another, compared with a bare one. {nameof(LooksRecord)} says how to renew this file.",
        };
        await Client.WaitPost(() =>
        {
            foreach (var (name, before, after) in cases)
                Add(page, name, SnapshotServerEntity(after), SnapshotServerEntity(before));
        });
        LooksRecord.Check($"{Folder}/_Transformed.txt", page);
        LooksRecord.FinishRewriting();
    }

    [Test]
    [Description("A limb of somebody else keeps the skin, markings and eyes of its first owner.")]
    public async Task ALimbOfSomebodyElseKeepsItsLooks()
    {
        var cases = new List<(string Name, EntityUid Before, EntityUid After)>();
        await Server.WaitAssertion(() =>
        {
            foreach (var (to, from) in new[] { (Human, Reptilian), (Reptilian, Human) })
            {
                foreach (var limb in new[] { "head", "left arm", "right leg" })
                {
                    // Gauze and other overlays belong to no limb today, see SpeciesLooksTest.
                    var after = SpawnCharacter(Whole(to));
                    var profile = Whole(from);
                    var donor = SpawnCharacter(profile.WithCharacterAppearance(profile.Appearance.WithEyeColor(HairColor)));
                    var lost = TakeOff(Limbs(after).First(l => l.Name == limb).Id);
                    var gift = TakeOff(Limbs(donor).First(l => l.Name == limb).Id);
                    Assert.That(Body.AttachPart(lost[0].Parent, lost[0].Slot, gift[0].Part), Is.True, $"{limb} from {from} to {to}");
                    foreach (var (part, parent, slot) in gift.Skip(1))
                        Assert.That(Body.AttachPart(parent, slot, part), Is.True, $"what hangs on the {limb} from {from} to {to}");
                    cases.Add(($"{to} with the {limb} of a {from}", SpawnCharacter(Whole(to)), after));
                }
            }
        });

        await LetClientSee();
        var page = new List<string>
        {
            $"What changes when somebody gets a limb of somebody else. {nameof(LooksRecord)} says how to renew this file.",
        };
        await Client.WaitPost(() =>
        {
            foreach (var (name, before, after) in cases)
                Add(page, name, SnapshotServerEntity(after), SnapshotServerEntity(before));
        });
        LooksRecord.Check($"{Folder}/_Transplants.txt", page);
        LooksRecord.FinishRewriting();
        return;

        HumanoidCharacterProfile Whole(ProtoId<SpeciesPrototype> id)
        {
            var species = SProtoMan.Index(id);
            return DressedProfile(species, ChooseMarkings(species)
                .Where(c => MarkingMan.Markings[c.Id].MarkingCategory != MarkingCategories.Overlay).ToList());
        }
    }

    [Test]
    [Description("Wounds are drawn on the limb that has them, and leave the body with that limb.")]
    public async Task WoundsAreDrawnOnTheirLimb()
    {
        var hurt = new List<(string Limb, string Type, EntityUid Body)>();
        EntityUid whole = default, maimed = default, arm = default;
        await Server.WaitPost(() =>
        {
            var profile = BareProfile(SProtoMan.Index(Human), Sex.Male);
            whole = SpawnCharacter(profile);
            foreach (var (_, name) in Limbs(whole))
            {
                foreach (var type in new[] { "Blunt", "Heat" })
                {
                    var body = SpawnCharacter(profile);
                    hurt.Add((name, type, body));
                }
            }

            maimed = SpawnCharacter(profile);
            arm = Limbs(maimed).First(l => l.Name == "left arm").Id;
        });

        // The first wound of a limb isn't drawn before something else happens to it, which is probably a fault. So every
        // limb is hit twice. How bad the wound looks and bleeds also lags behind and depends on timing,
        // so that is left out.
        for (var i = 0; i < 2; i++)
        {
            await LetClientSee();
            await Server.WaitAssertion(() =>
            {
                foreach (var (name, type, body) in hurt)
                    Hurt(Limbs(body).First(l => l.Name == name).Id, type);
                Hurt(arm, "Blunt");
            });
        }

        await LetClientSee();
        await Server.WaitPost(() => TakeOff(arm));
        await LetClientSee();

        var page = new List<string>
        {
            $"How wounds of a {Human} look. {nameof(LooksRecord)} says how to renew this file.",
        };
        await Client.WaitPost(() =>
        {
            var usual = SnapshotServerEntity(whole);
            foreach (var (limb, type, body) in hurt)
                Add(page, $"hurt {limb}, {type}", Sorted(WithoutBlood(SnapshotServerEntity(body))), Sorted(usual));
            Add(page, "after the hurt left arm is gone", Sorted(WithoutBlood(SnapshotServerEntity(maimed))), Sorted(usual));
            page.AddRange([string.Empty, "== the hurt left arm that came off", .. WithoutBlood(SnapshotSevered(arm, usual))]);
        });
        LooksRecord.Check($"{Folder}/_Wounds.txt", page.Select(line => HowBad.Replace(line, string.Empty)).ToList());
        LooksRecord.FinishRewriting();
        return;

        List<string> WithoutBlood(List<string> look) => look.Where(l => !l.Contains("bleeding_damage")).ToList();

        void Hurt(EntityUid limb, string type)
        {
            var damage = new DamageSpecifier { DamageDict = { [type] = 25 } };
            Assert.That(Wounds.TryInduceWounds(limb, damage, out _), Is.True);
        }
    }

    [Test]
    [Description("Somebody who copies the looks of another looks like them. The few differences that the own body leaves are recorded.")]
    public async Task ADisguiseLooksLikeTheOriginal()
    {
        var pairs = new List<(string Name, EntityUid Original, EntityUid Copy)>();
        await Server.WaitAssertion(() =>
        {
            var species = AllSpecies().Where(HasLooks).ToList();
            for (var i = 0; i < species.Count; i++)
            {
                // Every species is once the original and once the one in disguise.
                foreach (var other in new[] { species[i], species[(i + 1) % species.Count] })
                {
                    var original = SpawnCharacter(SizedProfile(species[i]));
                    var copy = SpawnCharacter(BareProfile(other, other.Sexes[^1]));
                    // Characters are made with the same colours, so a colour that isn't copied would go unnoticed.
                    Humanoids.SetSkinColor(copy, BeardColor, verify: false);
                    Looks.SetEyeColor(copy, HairColor);
                    Humanoids.CloneAppearance(original, copy);
                    pairs.Add(($"{other.ID} as {species[i].ID}", original, copy));
                    Assert.That(Looks.Size(copy), Is.EqualTo(Looks.Size(original)), $"The size of a {pairs[^1].Name}");
                }
            }
        });

        await LetClientSee();
        var page = new List<string>
        {
            $"What differs between somebody and a disguise as them. {nameof(LooksRecord)} says how to renew this file.",
        };
        await Client.WaitPost(() =>
        {
            // What lies over what depends on the own body, and is in the files of the species.
            foreach (var (name, original, copy) in pairs)
                Add(page, name, Sorted(SnapshotServerEntity(copy)), Sorted(SnapshotServerEntity(original)));
        });
        LooksRecord.Check($"{Folder}/_Disguises.txt", page);
        LooksRecord.FinishRewriting();
    }

    [Test]
    [Description("The clone of a holographic projector has the looks of the wearer.")]
    public async Task AHologramLooksLikeTheWearer()
    {
        EntityUid wearer = default, hologram = default;
        await Server.WaitAssertion(() =>
        {
            var species = SProtoMan.Index(Reptilian);
            wearer = SpawnCharacter(SizedProfile(species));
            var projector = SEntMan.SpawnAtPosition(HoloProjector, Coords);
            Assert.That(_inventory.TryEquip(wearer, projector, "belt", silent: true, force: true), Is.True);
            SEntMan.EventBus.RaiseLocalEvent(projector, new CloneProjectorActivatedEvent { Performer = wearer });
            hologram = SEntMan.GetComponent<CloneProjectorComponent>(projector).CloneUid!.Value;
            Assert.That(Looks.Size(hologram), Is.EqualTo(Looks.Size(wearer)), "The size of the hologram");
            _inventory.TryUnequip(wearer, "belt", silent: true, force: true);
        });

        await LetClientSee();
        var page = new List<string>();
        await Client.WaitPost(() =>
        {
            page.Add($"What differs between a {Reptilian} and their holographic clone. {nameof(LooksRecord)} says how to renew this file.");
            Add(page, "hologram", SnapshotServerEntity(hologram), SnapshotServerEntity(wearer));
        });
        LooksRecord.Check($"{Folder}/_Hologram.txt", page);
        LooksRecord.FinishRewriting();
    }

    [Test]
    [Description("Mirrors change, recolour, add and remove hair, and the wizard's mirror changes the whole character.")]
    public async Task MirrorsChangeTheLooks()
    {
        var page = new List<string>
        {
            $"What mirrors change in the looks of a dressed up {Human}. {nameof(LooksRecord)} says how to renew this file.",
        };
        EntityUid person = default, mirror = default;
        await Server.WaitPost(() =>
        {
            person = SpawnCharacter(DressedProfile(SProtoMan.Index(Human), ChooseMarkings(SProtoMan.Index(Human))));
            mirror = SEntMan.SpawnAtPosition(Mirror, Coords);
            SEntMan.EventBus.RaiseLocalEvent(mirror, new AfterInteractEvent(person, mirror, person, Coords, true));
        });
        await LetClientSee();
        List<string> last = [];
        await Client.WaitPost(() => last = SnapshotServerEntity(person));

        await Step("another hair style", HumanoidVisualLayers.Hair, hair => new Marking("HumanHairAfro", hair!.Value.MarkingColors));
        await Step("another beard", HumanoidVisualLayers.FacialHair, beard => new Marking("HumanFacialHairAbe", beard!.Value.MarkingColors));
        await Step("another hair colour", HumanoidVisualLayers.Hair, hair => hair!.Value.WithColor(EyeColor));
        await Step("no beard", HumanoidVisualLayers.FacialHair, _ => null);

        // Which beard comes first depends on all the beards there are, so it isn't recorded.
        await Use(HumanoidVisualLayers.FacialHair, _ => MarkingMan.GetOffered(Human, HumanoidVisualLayers.FacialHair, Sex.Male).Values.First().AsMarking().WithColor(Color.Black));
        await Server.WaitAssertion(() =>
        {
            var beard = Looks.Markings(person).Single(m => MarkingMan.Markings[m.MarkingId].BodyPart == HumanoidVisualLayers.FacialHair);
            Assert.That(Looks.CanChoose(MarkingMan.Markings[beard.MarkingId], Human, Sex.Male), Is.True, "A mirror adds a beard that they may have.");
            Assert.That(beard.MarkingColors, Is.All.EqualTo(Color.Black), "The colour of a new beard");
        });
        await Use(HumanoidVisualLayers.FacialHair, _ => null);

        await Server.WaitPost(() =>
        {
            var wizardMirror = SEntMan.SpawnAtPosition(null, Coords);
            var component = SEntMan.AddComponent<WizardMirrorComponent>(wizardMirror);
            component.Target = person;
            component.AllowedSpecies = [Reptilian];
            SEntMan.EventBus.RaiseLocalEvent(wizardMirror, new WizardMirrorMessage(BareProfile(SProtoMan.Index(Reptilian), Sex.Female))
            {
                UiKey = WizardMirrorUiKey.Key,
                Actor = person,
                Entity = SEntMan.GetNetEntity(wizardMirror),
            });

            // They may have a new body now.
            person = Everyone<HumanoidAppearanceComponent>().Single(uid => !SEntMan.IsPaused(uid));
        });
        await Compare($"a {Reptilian} through the wizard's mirror");
        LooksRecord.Check($"{Folder}/_Mirrors.txt", page);
        LooksRecord.FinishRewriting();
        return;

        async Task Step(string name, HumanoidVisualLayers layer, Func<Marking?, Marking?> change)
        {
            await Use(layer, change);
            await Compare(name);
        }

        async Task Use(HumanoidVisualLayers layer, Func<Marking?, Marking?> change)
        {
            // The same event as when the mirror's progress bar is full.
            await Server.WaitPost(() =>
            {
                Humanoids.TryGetMarkings(person, layer, out var worn);
                Marking? old = worn is { Count: > 0 } ? worn[0] : null;
                List<Marking> chosen = change(old) is { } marking ? [marking] : [];
                var done = new MagicMirrorSelectDoAfterEvent { Markings = new() { ["Head"] = new() { [layer] = chosen } } };
                var args = new DoAfterArgs(SEntMan, person, TimeSpan.Zero, done, mirror, person, mirror);
                done.DoAfter = new Content.Shared.DoAfter.DoAfter(0, args, TimeSpan.Zero);
                SEntMan.EventBus.RaiseLocalEvent(mirror, (object) done);
            });
        }

        async Task Compare(string name)
        {
            await LetClientSee();
            await Client.WaitPost(() =>
            {
                var now = SnapshotServerEntity(person);
                Add(page, $"{name}, compared with the step before", now, last);
                last = now;
            });
        }
    }
}
