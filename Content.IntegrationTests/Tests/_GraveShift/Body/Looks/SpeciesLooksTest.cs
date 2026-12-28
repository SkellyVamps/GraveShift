// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Body.Part;
using Content.Shared.CCVar;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Wagging;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Body.Looks;

/// <summary>
/// Compares what the client draws for every species with the files in Records/Species: bare, with one marking of each
/// kind, without each limb and with it again, with replacement limbs, dressed, and at the limits of size.
/// </summary>
[TestOf(typeof(SharedHumanoidAppearanceSystem))]
public sealed class SpeciesLooksTest : LooksTest
{

    /// <summary>Clothes that hide hair, snout or ears, and the slot they are worn in.</summary>
    private static readonly (EntProtoId Item, string Slot)[] HidingClothes =
    [
        ("ClothingHeadHelmetEVA", "head"),
        ("ClothingHeadHatHoodBioGeneral", "head"),
        ("ClothingMaskGas", "mask"),
        ("ClothingOuterHardsuitEVA", "outerClothing"),
    ];

    private static readonly (EntProtoId Item, string Slot)[] Outfit =
    [
        ("ClothingUniformJumpsuitColorGrey", "jumpsuit"),
        ("ClothingShoesColorBlack", "shoes"),
        ("ClothingHandsGlovesColorBlack", "gloves"),
        ("ClothingBackpack", "back"),
    ];

    private static readonly Dictionary<(BodyPartType, BodyPartSymmetry), EntProtoId> Prosthetics = new()
    {
        [(BodyPartType.Arm, BodyPartSymmetry.Left)] = "LeftArmCybernetic",
        [(BodyPartType.Hand, BodyPartSymmetry.Left)] = "LeftHandCybernetic",
        [(BodyPartType.Arm, BodyPartSymmetry.Right)] = "RightArmCybernetic",
        [(BodyPartType.Hand, BodyPartSymmetry.Right)] = "RightHandCybernetic",
        [(BodyPartType.Leg, BodyPartSymmetry.Left)] = "LeftLegCybernetic",
        [(BodyPartType.Foot, BodyPartSymmetry.Left)] = "LeftFootCybernetic",
        [(BodyPartType.Leg, BodyPartSymmetry.Right)] = "RightLegCybernetic",
        [(BodyPartType.Foot, BodyPartSymmetry.Right)] = "RightFootCybernetic",
    };

    [SidedDependency(Side.Client)] private readonly Content.Client.Humanoid.HumanoidAppearanceSystem _clientHumanoids = default!;
    [SidedDependency(Side.Server)] private readonly InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private readonly WaggingSystem _wagging = default!;

    private readonly List<string> _page = [];
    private readonly Dictionary<string, List<string>> _known = [];
    private readonly List<EntityUid> _spawned = [];

    private sealed record LimbCase(string Name, string Compared, EntityUid Owner, List<(EntityUid Part, EntityUid Parent, string Slot)> Lost);

    private EntityUid Character(HumanoidCharacterProfile profile)
    {
        var uid = SpawnCharacter(profile);
        _spawned.Add(uid);
        return uid;
    }

    /// <summary>
    /// Adds a look to the page. Only the first one is written in full, every other as what differs from another look.
    /// </summary>
    private void Write(string title, List<string> look, string? comparedWith = null)
    {
        _known[title] = look;
        _page.Add(string.Empty);
        _page.Add(comparedWith == null ? $"== {title}" : $"== {title} (compared with: {comparedWith})");
        _page.AddRange(comparedWith == null
            ? look
            : LooksRecord.Differences(_known[comparedWith], look));
    }

    private static bool IsTail(string line)
    {
        return line.StartsWith($"{HumanoidVisualLayers.Tail}:", StringComparison.Ordinal);
    }

    private void Wear(EntityUid uid, (EntProtoId Item, string Slot) clothes, List<string> refused)
    {
        var item = SEntMan.SpawnAtPosition(clothes.Item, Coords);
        _spawned.Add(item);
        if (!_inventory.TryEquip(uid, item, clothes.Slot, silent: true, force: true))
            refused.Add(clothes.Item);
    }

    [Test]
    [Description("What the client draws for every species is what was recorded.")]
    public async Task EverySpeciesLooksAsRecorded()
    {
        var failures = new List<string>();
        foreach (var species in AllSpecies())
        {
            _page.Clear();
            _known.Clear();
            _page.Add($"The looks of {species.ID}. {nameof(LooksRecord)} says how to read and renew this file.");
            _page.Add("Of severed limbs, the order of the markings and linked or glowing colours are left out: they are probably wrong today.");
            await RecordSpecies(species);
            await Server.WaitPost(() =>
            {
                foreach (var uid in _spawned)
                    SEntMan.DeleteEntity(uid);
                _spawned.Clear();
            });

            try
            {
                LooksRecord.Check($"{SpeciesFolder}/{species.ID}.txt", _page);
            }
            catch (AssertionException e)
            {
                failures.Add(e.Message);
            }
        }

        Assert.Multiple(() =>
        {
            foreach (var failure in failures)
                Assert.Fail(failure);
            Assert.That(LooksRecord.Names(SpeciesFolder), Is.EquivalentTo(AllSpecies().Select(s => s.ID)),
                "There is one file for every species.");
        });
        LooksRecord.FinishRewriting();
    }

    private async Task RecordSpecies(SpeciesPrototype species)
    {
        var firstSex = species.Sexes[0];
        var bare = new Dictionary<Sex, EntityUid>();
        var outfits = new Dictionary<Sex, EntityUid>();
        var markings = new List<(string Title, Sex Sex, EntityUid Uid)>();
        var wagging = new List<(string Title, string Compared, EntityUid Uid)>();
        var losses = new List<LimbCase>();
        var prosthetics = new List<(string Name, EntityUid Owner, List<EntityUid> Items)>();
        var clothes = new List<(string Name, string Slot, EntityUid Uid)>();
        var refused = new List<string>();
        EntityUid dressed = default, whole = default, smallest = default, largest = default, helmetOff = default, maskOff = default;
        HumanoidCharacterProfile dressedProfile = default!;
        const string dressedTitle = "dressed up: one marking of each category";
        const string wholeTitle = "for the limbs: dressed up without overlays";
        var humanoid = true;

        await Server.WaitPost(() =>
        {
            var probe = SEntMan.SpawnAtPosition(species.Prototype, Coords);
            _spawned.Add(probe);
            if (!Looks.HasLooks(probe))
            {
                humanoid = false;
                bare[firstSex] = probe;
                return;
            }

            foreach (var sex in species.Sexes)
            {
                bare[sex] = Character(BareProfile(species, sex));
                outfits[sex] = Character(BareProfile(species, sex));
                foreach (var item in Outfit)
                    Wear(outfits[sex], item, refused);
            }

            var chosen = ChooseMarkings(species);
            foreach (var (id, kinds) in chosen)
            {
                var sex = SexFor(id, species);
                var title = $"marking {id} - {kinds}";
                markings.Add((title, sex, Character(WithMarkings(BareProfile(species, sex), [id]))));

                if (Looks.WaggingVariant(id) == null)
                    continue;
                var wagger = Character(WithMarkings(BareProfile(species, sex), [id]));
                var wags = _wagging.TryToggleWagging(wagger);
                wagging.Add(($"{(wags ? "wagging" : "tries to wag")} {id}", title, wagger));
            }

            dressedProfile = DressedProfile(species, chosen);
            dressed = Character(dressedProfile);
            smallest = Character(dressedProfile.WithHeight(0.01f).WithWidth(0.01f));
            largest = Character(dressedProfile.WithHeight(10).WithWidth(10));

            foreach (var item in HidingClothes)
            {
                var wearer = Character(dressedProfile);
                Wear(wearer, item, refused);
                clothes.Add((item.Item, item.Slot, wearer));
            }

            helmetOff = Character(dressedProfile);
            maskOff = Character(dressedProfile);
            foreach (var wearer in new[] { helmetOff, maskOff })
            {
                Wear(wearer, HidingClothes[0], refused);
                Wear(wearer, HidingClothes[2], refused);
            }

            // Overlays, such as gauze on an eye or an arm, all vanished with the head or the groin when the
            // pages were first recorded. That was a fault, so nobody who loses a limb here has any.
            var limbProfile = DressedProfile(species, chosen
                .Where(c => MarkingMan.Markings[c.Id].MarkingCategory != MarkingCategories.Overlay).ToList());
            whole = Character(limbProfile);

            // The head and the groin look different for each sex.
            foreach (var sex in species.Sexes.Skip(1))
            {
                foreach (var name in Limbs(bare[sex]).Select(l => l.Name).Where(n => n is "head" or "groin"))
                {
                    var owner = Character(BareProfile(species, sex));
                    var lost = TakeOff(Limbs(owner).First(l => l.Name == name).Id);
                    losses.Add(new LimbCase(name, $"{sex}, bare", owner, lost));
                    _spawned.AddRange(lost.Select(l => l.Part));
                }
            }

            foreach (var name in Limbs(whole).Select(l => l.Name))
            {
                var owner = Character(limbProfile);
                var lost = TakeOff(Limbs(owner).First(l => l.Name == name).Id);
                losses.Add(new LimbCase(name, wholeTitle, owner, lost));
                _spawned.AddRange(lost.Select(l => l.Part));

                if (!name.EndsWith("arm", StringComparison.Ordinal) && !name.EndsWith("leg", StringComparison.Ordinal))
                    continue;

                owner = Character(limbProfile);
                lost = TakeOff(Limbs(owner).First(l => l.Name == name).Id);
                _spawned.AddRange(lost.Select(l => l.Part));
                var replaced = new Dictionary<EntityUid, EntityUid>();
                foreach (var (part, parent, slot) in lost)
                {
                    var old = SEntMan.GetComponent<BodyPartComponent>(part);
                    if (!Prosthetics.TryGetValue((old.PartType, old.Symmetry), out var prototype))
                        continue;
                    var item = SEntMan.SpawnAtPosition(prototype, Coords);
                    _spawned.Add(item);
                    if (Body.AttachPart(replaced.GetValueOrDefault(parent, parent), slot, item))
                        replaced[part] = item;
                    else
                        refused.Add($"{prototype} on {name}");
                }

                prosthetics.Add((name, owner, replaced.Values.ToList()));
            }
        });

        await LetClientSee();
        if (!humanoid)
        {
            await Client.WaitPost(() => Write("as it is made, without a character's looks", SnapshotServerEntity(bare[firstSex])));
            return;
        }

        var title = $"{firstSex}, bare";
        await Client.WaitPost(() =>
        {
            Write(title, SnapshotServerEntity(bare[firstSex]));
            foreach (var sex in species.Sexes.Skip(1))
                Write($"{sex}, bare", SnapshotServerEntity(bare[sex]), title);
            foreach (var sex in species.Sexes)
                Write($"{sex}, jumpsuit, shoes, gloves and backpack", SnapshotServerEntity(outfits[sex]), $"{sex}, bare");
            foreach (var marking in markings)
                Write(marking.Title, SnapshotServerEntity(marking.Uid), $"{marking.Sex}, bare");
            foreach (var wag in wagging)
                Write(wag.Title, SnapshotServerEntity(wag.Uid), wag.Compared);

            Write(dressedTitle, SnapshotServerEntity(dressed), title);
            title = dressedTitle;
            Write(wholeTitle, SnapshotServerEntity(whole), title);
            foreach (var item in clothes)
                Write($"wears {item.Name}", SnapshotServerEntity(item.Uid), title);
            foreach (var loss in losses)
            {
                Write($"without {loss.Name}", SnapshotServerEntity(loss.Owner), loss.Compared);
                foreach (var (part, _, _) in loss.Lost)
                    Write($"severed with the {loss.Name}: {MetaName(part)}", SnapshotSevered(part, _known[loss.Compared]));
            }

            foreach (var prosthetic in prosthetics)
                Write($"cybernetic {prosthetic.Name}", SnapshotServerEntity(prosthetic.Owner), wholeTitle);
            Write("smallest size", SnapshotServerEntity(smallest), title);
            Write("largest size", SnapshotServerEntity(largest), title);
        });

        await Server.WaitPost(() =>
        {
            foreach (var loss in losses)
            {
                foreach (var (part, parent, slot) in loss.Lost)
                {
                    if (!Body.AttachPart(parent, slot, part))
                        refused.Add($"the own {loss.Name}");
                }
            }

            foreach (var item in clothes)
                _inventory.TryUnequip(item.Uid, item.Slot, silent: true, force: true);
            _inventory.TryUnequip(helmetOff, HidingClothes[0].Slot, silent: true, force: true);
            _inventory.TryUnequip(maskOff, HidingClothes[2].Slot, silent: true, force: true);
            foreach (var wag in wagging)
                _wagging.TryToggleWagging(wag.Uid);

            _page.Add(string.Empty);
            _page.Add("== size, width x height");
            _page.Add($"smallest {Size(smallest)}, usual {Size(dressed)}, largest {Size(largest)}");
        });

        await LetClientSee();
        await Client.WaitPost(() =>
        {
            foreach (var loss in losses)
            {
                // The own tail of a kobold, monkey or scurret is looked at in OrganDrawingTest.
                var hasTail = loss.Name == "groin";
                _known["before"] = _known[loss.Compared].Where(l => !hasTail || !IsTail(l)).ToList();
                Write($"{loss.Name} back again{(hasTail ? ", a tail that isn't a marking was not looked at" : "")}",
                    SnapshotServerEntity(loss.Owner).Where(l => !hasTail || !IsTail(l)).ToList(),
                    "before");
            }

            foreach (var item in clothes)
                Write($"took off {item.Name}", SnapshotServerEntity(item.Uid), title);
            Write("took off the helmet but not the mask", SnapshotServerEntity(helmetOff), $"wears {HidingClothes[2].Item}");
            Write("took off the mask but not the helmet", SnapshotServerEntity(maskOff), $"wears {HidingClothes[0].Item}");
            foreach (var wag in wagging)
                Write($"after {wag.Title}", SnapshotServerEntity(wag.Uid), wag.Compared);

            // The figure in the character editor exists on the client alone.
            var doll = CEntMan.Spawn(species.DollPrototype);
            _clientHumanoids.LoadProfile(doll, dressedProfile);
            // The dolls have some layers in another order.
            _known["seen in the game"] = OnlySeen(_known[title]).Order(StringComparer.Ordinal).ToList();
            Write("in the character editor, dressed up", OnlySeen(Snapshot(doll)).Order(StringComparer.Ordinal).ToList(), "seen in the game");
            CEntMan.DeleteEntity(doll);
        });

        await HideNudity(true);
        await Client.WaitPost(() =>
        {
            foreach (var sex in species.Sexes)
                Write($"{sex}, bare, for players who don't want to see nudity", SnapshotServerEntity(bare[sex]), $"{sex}, bare");
        });
        await HideNudity(false);
        await Client.WaitPost(() =>
        {
            foreach (var sex in species.Sexes)
                Assert.That(SnapshotServerEntity(bare[sex]), Is.EqualTo(_known[$"{sex}, bare"]), $"{species.ID} after the setting is off again");
        });

        if (refused.Count > 0)
        {
            _page.Add(string.Empty);
            _page.Add("== can't be worn or attached");
            _page.AddRange(refused.Distinct().Order(StringComparer.Ordinal));
        }
    }

    /// <summary>
    /// OverrideCVar would load the undergarment pictures outside of the client's thread, which fails the first time.
    /// </summary>
    private async Task HideNudity(bool hide)
    {
        await Client.WaitPost(() => Client.CfgMan.SetCVar(CCVars.AccessibilityClientCensorNudity, hide));
    }

    private string MetaName(EntityUid part)
    {
        return CEntMan.GetComponent<MetaDataComponent>(ToClientUid(part)).EntityPrototype?.ID ?? NoName;
    }

    private string Size(EntityUid uid)
    {
        var (width, height) = Looks.Size(uid);
        var (hitbox, zoom) = Looks.Body(uid);
        return $"{Number(width)} x {Number(height)} (hitbox {Number(hitbox)}, zoom {Number(zoom)})";
    }
}
