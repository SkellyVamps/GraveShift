// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Content.Goobstation.Shared.MisandryBox.Hair;
using Content.IntegrationTests.Tests._GraveShift.Body.Looks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Database;
using Content.Server.Database;
using Content.Shared._GraveShift.Humanoid;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Station.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// The looks of saved characters survive the way into official's form and back.
/// </summary>
[TestOf(typeof(LooksConverter))]
[Parallelizable(ParallelScope.Self)] // One after the other, so that they share a server.
public sealed class LooksConverterTest : GameTest
{
    private const string Human = "Human";
    private const string Ipc = "IPC";
    private const string Hair = "HumanHairAfro";
    private const string HairOfTwoPictures = "HumanHairLongovereye";
    private const string Beard = "HumanFacialHairFullbeard";
    private const string BeardOfTwoPictures = "FloralBeard";

    /// <summary>
    /// What the recorded characters may lose or gain, and nothing else. Explained in Docs/upstream-sync-review.md.
    /// </summary>
    private static readonly Dictionary<string, string[]> ExpectedDifferences = new()
    {
        ["species Vox"] = ["OrderOtherwise Snout: VoxBeakCoverTip@#92B230FF; SnoutToucan@#84748AFF,#8B93DD80 -> SnoutToucan@#84748AFF,#8B93DD80; VoxBeakCoverTip@#92B230FF"],
        ["unknown marking"] = ["UnknownMarking: MarkingFromAnotherServer@#3E3E4CFF,#455D9F80"],
        ["too many and too few colours"] =
        [
            "ShownOtherwise HeadSide: EarringsCrystalBasicRight@#FFFFFFFF,#FFFFFFFF -> EarringsCrystalBasicRight@#92B230FF,#92B230FF",
            "ShownOtherwise RFoot: DwarfConstellationRFoot@#FFFFFFFF -> DwarfConstellationRFoot@#2199ABFF",
        ],
        ["broken markings"] = ["BrokenMarking: Two@Signs@#FF0000FF", "BrokenMarking: NoColoursAtAll", "BrokenMarking: "],
        ["hair and beard that are gone"] =
        [
            "UnknownMarking: HairFromAnotherServer",
            "UnknownMarking: BeardFromAnotherServer",
            "NotTheSameBack : hair HairFromAnotherServer #14845AFF -> hair HairBald #14845AFF",
            "NotTheSameBack : beard BeardFromAnotherServer #1BA3ADFF -> beard FacialHairShaved #1BA3ADFF",
        ],
    };

    /// <summary>
    /// They have more markings than allowed. A layer holds what all its categories allowed together, so some more stay than before.
    /// <see cref="NothingWornBeforeGoesAboveTheLimits"/> has the hard cases.
    /// </summary>
    private static readonly string[] AboveLimits = ["above the limits"];

    /// <summary>
    /// More layers that never showed on a species, but which none of the recorded characters has: blinking eyes on a Hydrakin, and hair
    /// and beards that the species isn't offered.
    /// </summary>
    private static readonly string[] AlsoUnseen = ["Hydrakin Eyes", "Hydrakin FacialHair", "Moth Hair"];

    private static readonly Color Red = Color.FromHex("#C01020FF");
    private static readonly Color Green = Color.FromHex("#10C020FF");
    private static readonly Color Blue = Color.FromHex("#1020C0FF");
    private static readonly Color Skin = Color.FromHex("#C09070FF");

    [SidedDependency(Side.Server)] private readonly MarkingManager _markings = default!;
    [SidedDependency(Side.Server)] private readonly IComponentFactory _components = default!;
    [SidedDependency(Side.Server)] private readonly ISerializationManager _serialization = default!;
    [SidedDependency(Side.Server)] private readonly StationSpawningSystem _spawning = default!;
    [SidedDependency(Side.Client)] private readonly MarkingManager _clientMarkings = default!;

    private MarkingCatalog Catalog => new(_markings);

    // The server's thread does the work, the asserts are on the thread of the test. See SavedCharacterTest.
    private async Task<T> Read<T>(Func<LooksConverter, T> get)
    {
        var result = default(T)!;
        await Server.WaitPost(() => result = get(new LooksConverter(SProtoMan, _markings)));
        return result;
    }

    private static OldLooks MakeLooks(params Marking[] markings)
    {
        return new OldLooks(Hair, Red, Beard, Green, Blue, Skin, [..markings]);
    }

    private Marking Make(string id, params Color[] colors) => new(id, [..colors]);

    private static List<string> Texts(HumanoidCharacterAppearance looks, string organ, HumanoidVisualLayers layer)
    {
        return looks.Markings.GetValueOrDefault(organ)?.GetValueOrDefault(layer)?.Select(LooksConverter.ToText).ToList() ?? [];
    }

    private static List<string> AllTexts(HumanoidCharacterAppearance looks)
    {
        return LooksConverter.Flatten(looks.Markings).Select(LooksConverter.ToText).ToList();
    }

    /// <summary>
    /// There and back, through the text that the database holds.
    /// </summary>
    private static (HumanoidCharacterAppearance Looks, OldLooks Back) ThereAndBack(LooksConverter converter, OldLooks old, string species, List<LooksFault> faults)
    {
        var looks = converter.Convert(old, species, faults);
        using var stored = JsonSerializer.SerializeToDocument(LooksConverter.WriteMarkings(looks.Markings).ToJsonNode());
        var read = looks.WithMarkings(converter.ReadMarkings((MappingDataNode) stored.RootElement.ToDataNode(), species, faults));
        return (read, converter.ConvertBack(read, old));
    }

    private static void AssertNone(List<string> faults)
    {
        Assert.That(faults, Is.Empty, $"{faults.Count} faults, the first ones:\n{string.Join('\n', faults.Take(20))}");
    }

    private ProtoId<MarkingsGroupPrototype> GroupOf(string species) => SProtoMan.Index<SpeciesPrototype>(species).MarkingsGroup;

    [Test]
    [Description("Also species that nobody can play, and hair and beards.")]
    public async Task EveryMarkingOnEverySpeciesAndSexComesBack()
    {
        var covered = 0;
        var faults = await Read(converter =>
        {
            var result = new List<string>();
            foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>())
            {
                foreach (var sex in Enum.GetValues<Sex>())
                {
                    var color = species.ID.Length;
                    var name = $"{species.ID}, {sex}";
                    // Whatever is allowed, at once and without a look at the limits. Hair and beard are on their own.
                    var allowed = _markings.Markings.Values.Where(marking => _markings.CanBeApplied(species.MarkingsGroup, sex, marking)).ToList();
                    var styles = allowed.Where(marking => marking.MarkingCategory is MarkingCategories.Hair or MarkingCategories.FacialHair).ToLookup(marking => marking.MarkingCategory, marking => marking.ID);
                    var list = allowed
                        .Where(marking => marking.MarkingCategory is not (MarkingCategories.Hair or MarkingCategories.FacialHair))
                        .Select(marking => SampleCharacters.MakeMarking(Catalog, marking.ID, ref color))
                        .Select(marking => new Marking(marking.Id, marking.Colors.ToList()))
                        .ToList();
                    covered += allowed.Count;
                    Check(MakeLooks([..list]), list.Count + 2);

                    var hair = styles[MarkingCategories.Hair].ToList();
                    var beards = styles[MarkingCategories.FacialHair].ToList();
                    for (var i = 0; i < Math.Max(hair.Count, beards.Count); i++)
                    {
                        Check(new OldLooks(hair.ElementAtOrDefault(i) ?? HairStyles.DefaultHairStyle,
                                SampleCharacters.MakeColor(i % 250).WithAlpha(1f),
                                beards.ElementAtOrDefault(i) ?? HairStyles.DefaultFacialHairStyle,
                                SampleCharacters.MakeColor((i + 1) % 250).WithAlpha(1f),
                                Blue,
                                Skin,
                                []),
                            (i < hair.Count ? 1 : 0) + (i < beards.Count ? 1 : 0));
                    }

                    void Check(OldLooks old, int count)
                    {
                        var problems = new List<LooksFault>();
                        var (looks, back) = ThereAndBack(converter, old, species.ID, problems);
                        result.AddRange(problems.Select(problem => $"{name}: {problem}"));
                        result.AddRange(converter.CompareBack(old, back).Select(difference => $"{name}: {difference}"));
                        // The version before draws the categories in the order of the list.
                        if (!back.Markings.Select(LooksConverter.ToText).SequenceEqual(old.Markings.Select(LooksConverter.ToText)))
                            result.Add($"{name}: the list comes back in another order");
                        if (AllTexts(looks).Count != count)
                            result.Add($"{name}: {count} markings became {AllTexts(looks).Count}");

                        // Everything lies where it is drawn.
                        var owners = converter.GetOwners(species.ID);
                        foreach (var (organ, layers) in looks.Markings)
                        {
                            foreach (var (layer, markings) in layers)
                            {
                                result.AddRange(markings
                                    .Where(marking => _markings.Markings[marking.MarkingId].BodyPart != layer || owners.GetValueOrDefault(layer, organ) != organ)
                                    .Select(marking => $"{name}: {marking.MarkingId} is in {organ}, {layer}"));
                            }
                        }
                    }
                }
            }

            return result;
        });
        Assert.That(covered, Is.GreaterThan(50000), "Hardly any marking is allowed any more.");
        AssertNone(faults);
    }

    [Test]
    [Description("Characters with as many markings as they could have before, until every marking had its turn. All are worn as before.")]
    public async Task EveryMarkingWithinTheOldLimitsIsWornAsBefore()
    {
        var covered = 0;
        var faults = await Read(converter =>
        {
            var result = new List<string>();
            foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>())
            {
                foreach (var sex in species.Sexes)
                {
                    var groups = Catalog.GetGroups(species, sex);
                    var hair = Catalog.GetHair(species, sex);
                    var beards = Catalog.GetBeards(species, sex);
                    // Two of the kinds without a limit: more would hide each other's faults.
                    var limits = groups.Select(group => Math.Min(group.Limit, 2 + species.ID.Length % 3 + group.Limit % 50)).ToList();
                    var count = groups.Select((group, i) => (group.Markings.Count + limits[i] - 1) / limits[i]).DefaultIfEmpty(1).Max();
                    var skin = HumanoidCharacterAppearance.DefaultWithSpecies(species.ID).SkinColor;
                    for (var i = 0; i < count; i++)
                    {
                        var color = i;
                        var list = groups
                            .SelectMany((group, j) => group.Markings.Skip(i * limits[j]).Take(limits[j]))
                            .Select(marking => SampleCharacters.MakeMarking(Catalog, marking, ref color))
                            .Select(marking => new Marking(marking.Id, marking.Colors.ToList()))
                            .ToList();
                        covered += list.Count;
                        var old = new OldLooks(hair.Count > 0 ? hair[i % hair.Count] : HairStyles.DefaultHairStyle,
                            SampleCharacters.MakeColor(i % 250).WithAlpha(1f),
                            beards.Count > 0 ? beards[i % beards.Count] : HairStyles.DefaultFacialHairStyle,
                            SampleCharacters.MakeColor((i + 1) % 250).WithAlpha(1f),
                            Blue,
                            skin,
                            list);
                        var looks = converter.Convert(old, species.ID, []);
                        var valid = converter.EnsureValid(looks, species.ID, sex, []);
                        // Nothing that was allowed before is trimmed.
                        var kept = AllTexts(valid).ToHashSet();
                        result.AddRange(AllTexts(looks).Where(text => !kept.Contains(text)).Select(text => $"{species.ID}, {sex}: {text} is gone"));
                        // Saving again and again changes nothing.
                        if (!AllTexts(converter.EnsureValid(valid, species.ID, sex, [])).SequenceEqual(AllTexts(valid)))
                            result.Add($"{species.ID}, {sex}, {i}: a second check changes the looks again");
                        // As in the lobby. In a round something else could lie on top, see GetWornNow.
                        result.AddRange(converter.CompareWorn(old, looks, species.ID, sex, true)
                            .Concat(converter.CompareWorn(old, looks, species.ID, sex).Where(difference => difference.Kind != LooksDifferenceKind.OrderOtherwise))
                            .Where(difference => !IsDoubledDefault(difference) && !(difference.Layer is { } layer && UnseenLayers.Contains(species.ID, layer)))
                            .Select(difference => $"{species.ID}, {sex}: {difference}"));
                    }
                }
            }

            return result;
        });
        Assert.That(covered, Is.GreaterThan(10000), "Hardly any marking is allowed any more.");
        AssertNone(faults);
    }

    /// <summary>
    /// Vox scales and harpy wings that somebody chose were put on a second time, in the standard colour. The new form has them once.
    /// </summary>
    private static bool IsDoubledDefault(LooksDifference difference)
    {
        if (difference.Kind != LooksDifferenceKind.ShownOtherwise)
            return false;

        var after = difference.After.Split("; ").ToList();
        var more = difference.Before.Split("; ").ToList();
        return after.All(more.Remove) && more.Count == 1 && after.Any(text => text.Split('@')[0] == more[0].Split('@')[0]);
    }

    /// <summary>
    /// As many markings as fit on every layer, from every category that goes there, and hair and beard.
    /// </summary>
    private IEnumerable<(SpeciesPrototype Species, Sex Sex, OldLooks Looks)> MakeCrowdedLooks()
    {
        foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(species => species.RoundStart).OrderBy(species => species.ID, StringComparer.Ordinal))
        {
            foreach (var sex in species.Sexes)
            {
                for (var i = 0; i < 6; i++)
                {
                    var color = i;
                    var hair = Catalog.GetHair(species, sex);
                    var beards = Catalog.GetBeards(species, sex);
                    var groups = Catalog.GetGroups(species, sex).Where((_, j) => (j + i) % 3 != 0).ToList();
                    if (i % 2 == 1)
                        groups.Reverse();
                    var list = groups
                        .SelectMany(group => group.Markings.Skip(i * 7 % group.Markings.Count).Take(Math.Min(group.Limit, 3)))
                        .Select(marking => SampleCharacters.MakeMarking(Catalog, marking, ref color))
                        .Select(marking => new Marking(marking.Id, marking.Colors.ToList()))
                        .ToList();
                    yield return (species,
                        sex,
                        new OldLooks(hair.Count > 0 && i % 3 != 0 ? hair[i * 5 % hair.Count] : HairStyles.DefaultHairStyle,
                            Red,
                            beards.Count > 0 && i % 3 != 1 ? beards[i * 3 % beards.Count] : HairStyles.DefaultFacialHairStyle,
                            Green,
                            Blue,
                            HumanoidCharacterAppearance.DefaultWithSpecies(species.ID).SkinColor,
                            list));
                }
            }
        }
    }

    private static HumanoidCharacterProfile MakeCharacter(SpeciesPrototype species, Sex sex, OldLooks old)
    {
        // The check comes before a character is played or shown.
        var look = IoCManager.Resolve<MarkingManager>().Looks.Convert(old, species.ID, []);
        return new HumanoidCharacterProfile().WithSpecies(species.ID).WithSex(sex).WithCharacterAppearance(HumanoidCharacterAppearance.EnsureValid(look, species.ID, sex));
    }

    [Test]
    [Description("The comparison says what the old form wore, without a body. Here it is held against bodies in a round.")]
    public async Task TheComparisonKnowsWhatABodyWears()
    {
        AssertNone(await Read(converter =>
        {
            var result = new List<string>();
            var map = SEntMan.System<SharedMapSystem>().CreateMap(out _);
            foreach (var (species, sex, old) in MakeCrowdedLooks())
            {
                var uid = _spawning.SpawnPlayerMob(new EntityCoordinates(map, 0, 0), null, MakeCharacter(species, sex, old), null);
                // A round now has the order of the lobby, and only layers that a limb has.
                var worn = Describe(LooksConverter.Flatten(SEntMan.System<SharedHumanoidAppearanceSystem>().CopyMarkings(uid)));
                var said = Describe(converter.GetWornNow(old, species.ID, sex, true).Markings.Where(marking => IsSeen(species.ID, marking)).DistinctBy(marking => marking.MarkingId));
                if (worn != said)
                    result.Add($"{species.ID}, {sex}: a body wears {worn}, but the comparison says {said}");
            }

            SEntMan.DeleteEntity(map);
            return result;
        }));

        string Describe(IEnumerable<Marking> list) => string.Join(" | ", list
            .GroupBy(marking => _markings.Markings[marking.MarkingId].BodyPart)
            .OrderBy(layer => layer.Key)
            .Select(layer => $"{layer.Key}: {string.Join("; ", layer.Select(LooksConverter.ToText))}"));
    }

    // The comparison says what the version before the change did. That put chosen Vox scales and harpy wings on twice, see IsDoubledDefault.
    private bool IsSeen(string species, Marking marking)
    {
        return !UnseenLayers.Contains(species, _markings.Markings[marking.MarkingId].BodyPart);
    }

    [Test]
    [Description("The same for the picture in the lobby, which the client makes. After the conversion exactly this is shown.")]
    public async Task TheComparisonKnowsWhatTheLobbyShows()
    {
        var characters = await Read(_ => MakeCrowdedLooks().ToList());
        var faults = new List<string>();
        await Client.WaitPost(() =>
        {
            var converter = new LooksConverter(CProtoMan, _clientMarkings);
            foreach (var (species, sex, old) in characters)
            {
                var uid = CEntMan.Spawn(CProtoMan.Index<SpeciesPrototype>(species.ID).DollPrototype);
                CEntMan.System<SharedHumanoidAppearanceSystem>().LoadProfile(uid, MakeCharacter(species, sex, old));
                var shown = Describe(LooksConverter.Flatten(CEntMan.System<SharedHumanoidAppearanceSystem>().CopyMarkings(uid)));
                var said = Describe(converter.GetWornNow(old, species.ID, sex, true).Markings.Where(marking => IsSeen(species.ID, marking)).DistinctBy(marking => marking.MarkingId));
                if (!shown.SequenceEqual(said))
                    faults.Add($"{species.ID}, {sex}: the lobby shows {string.Join('\n', shown.Except(said))}, but the comparison says {string.Join('\n', said.Except(shown))}");
                faults.AddRange(converter.CompareWorn(old, converter.Convert(old, species.ID, []), species.ID, sex, true)
                    .Where(difference => !IsDoubledDefault(difference) && !(difference.Layer is { } layer && UnseenLayers.Contains(species.ID, layer)))
                    .Select(difference => $"{species.ID}, {sex}: {difference}"));
                CEntMan.DeleteEntity(uid);
            }
        });
        AssertNone(faults);

        List<string> Describe(IEnumerable<Marking> list) => list
            .GroupBy(marking => _clientMarkings.Markings[marking.MarkingId].BodyPart)
            .OrderBy(layer => layer.Key)
            // The lobby gives only one colour to hair and beards of two pictures. In a round both have it, and in the new form.
            .Select(layer => $"{layer.Key}: {string.Join("; ", layer.Select(marking => layer.Key is HumanoidVisualLayers.Hair or HumanoidVisualLayers.FacialHair ? $"{marking.MarkingId} {marking.MarkingColors[0].ToHex()}" : LooksConverter.ToText(marking)))}")
            .ToList();
    }

    [Test]
    [Description("One category fills a whole layer and more, and a marking of another category comes last. Before, each had its own limit.")]
    public async Task NothingWornBeforeGoesAboveTheLimits()
    {
        var covered = 0;
        var faults = await Read(converter =>
        {
            var result = new List<string>();
            foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(species => species.RoundStart))
            {
                var sex = species.Sexes[0];
                var limits = converter.GetOldLimits(species.ID).Limits;
                foreach (var layer in _markings.Markings.Values.Where(marking => _markings.CanBeApplied(species.MarkingsGroup, sex, marking)).GroupBy(marking => marking.BodyPart))
                {
                    if (UnseenLayers.Contains(species.ID, layer.Key) || converter.GetLimit(species.ID, layer.Key) is not { } limit)
                        continue;

                    var categories = layer
                        .Where(marking => marking.MarkingCategory is not (MarkingCategories.Hair or MarkingCategories.FacialHair) && (!limits.TryGetValue(marking.MarkingCategory, out var kind) || kind > 0))
                        .GroupBy(marking => marking.MarkingCategory, marking => marking.ID)
                        .Select(category => category.Order(StringComparer.Ordinal).ToList())
                        .ToList();
                    foreach (var (full, other) in categories.SelectMany(full => categories.Where(other => other != full).Select(other => (full, other))))
                    {
                        covered++;
                        var color = 0;
                        var old = new OldLooks(HairStyles.DefaultHairStyle,
                            Red,
                            HairStyles.DefaultFacialHairStyle,
                            Green,
                            Blue,
                            HumanoidCharacterAppearance.DefaultWithSpecies(species.ID).SkinColor,
                            Enumerable.Range(0, limit + 1)
                                .Select(i => full[i % full.Count])
                                .Append(other[0])
                                .Select(id => SampleCharacters.MakeMarking(Catalog, id, ref color))
                                .Select(marking => new Marking(marking.Id, marking.Colors.ToList()))
                                .ToList());
                        var looks = converter.EnsureValid(converter.Convert(old, species.ID, []), species.ID, sex, []);
                        var name = $"{species.ID}, {layer.Key}, {full[0]} and {other[0]}";
                        if (AllTexts(looks).Count != limit)
                            result.Add($"{name}: {AllTexts(looks).Count} markings instead of {limit}");
                        if (!AllTexts(converter.EnsureValid(looks, species.ID, sex, [])).SequenceEqual(AllTexts(looks)))
                            result.Add($"{name}: a second check changes the looks again");
                        var after = LooksConverter.Flatten(converter.Dress(looks, species.ID).Markings).Select(marking => marking.MarkingId).ToHashSet();
                        result.AddRange(converter.GetWornNow(old, species.ID, sex).Markings
                            .Where(marking => !after.Contains(marking.MarkingId))
                            .Select(marking => $"{name}: {marking.MarkingId} was worn before and is gone"));
                    }
                }
            }

            return result;
        });
        Assert.That(covered, Is.GreaterThan(20), "Hardly any layer has two categories any more.");
        AssertNone(faults);
    }

    [Test]
    public async Task EveryLayerOfAMarkingHasAnOwnerInEverySpecies()
    {
        var faults = await Read(converter =>
        {
            var result = new List<string>();
            foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(species => species.RoundStart))
            {
                var owners = converter.GetOwners(species.ID);
                result.AddRange(_markings.Markings.Values
                    .Where(marking => !owners.ContainsKey(marking.BodyPart) && Enum.GetValues<Sex>().Any(sex => _markings.CanBeApplied(species.MarkingsGroup, sex, marking)))
                    .Select(marking => $"{species.ID} {marking.BodyPart}")
                    .Distinct()
                    .Where(pair => !UnseenLayers.Pairs.Contains(pair) && !AlsoUnseen.Contains(pair))
                    .Select(pair => $"{pair}: may be worn, but nobody owns the layer"));
                result.AddRange(owners.Keys.Where(layer => UnseenLayers.Contains(species.ID, layer)).Select(layer => $"{species.ID} {layer}: isn't unseen any more"));
                if (!SProtoMan.Index(species.Prototype).TryComp<InitialBodyComponent>(out var body, _components))
                    continue;

                result.AddRange(owners.Where(owner => !body.Organs.Keys.ToHashSet().Contains(owner.Value)).Select(owner => $"{species.ID} has no {owner.Value}"));
            }

            return result;
        });
        AssertNone(faults);
    }

    [Test]
    [Description("The recorded characters of the version from before the new body system. Every difference is listed here and explained in Docs/upstream-sync-review.md.")]
    public async Task RecordedCharactersAreConverted()
    {
        var rows = JsonSerializer.Deserialize<Dictionary<string, List<Dictionary<string, string?>>>>(RecordedData.Read("old-character-rows.json"))!["profile"];
        var aboveLimits = new Dictionary<string, List<LooksDifference>>();
        var found = await Read(converter =>
        {
            var result = new Dictionary<string, string>();
            foreach (var row in rows)
            {
                var (faults, differences) = SavedLooks.Check(MakeProfile(row), converter);
                if (AboveLimits.Contains(row["char_name"]))
                {
                    Assert.That(faults, Is.Empty);
                    aboveLimits.Add(row["char_name"]!, differences);
                    continue;
                }

                var lines = faults.Select(fault => fault.ToString()).Concat(differences.Select(difference => difference.ToString())).ToList();
                if (lines.Count > 0)
                    result.Add(row["char_name"]!, string.Join('\n', lines));
            }

            return result;
        });
        Assert.That(rows, Has.Count.EqualTo(57));
        Assert.Multiple(() =>
        {
            Assert.That(found.Keys, Is.EquivalentTo(ExpectedDifferences.Keys));
            foreach (var (name, expected) in ExpectedDifferences)
            {
                Assert.That(found.GetValueOrDefault(name)?.Split('\n'), Is.EqualTo(expected), name);
            }

            // Above the limits nothing goes that was worn before, and nothing changes its colour or place.
            foreach (var (name, layers) in aboveLimits)
            {
                Assert.That(layers, Is.Not.Empty, name);
                foreach (var layer in layers)
                {
                    var after = layer.After.Split("; ");
                    Assert.That(layer.Kind, Is.EqualTo(LooksDifferenceKind.ShownOtherwise), $"{name}, {layer}");
                    Assert.That(after.Where(layer.Before.Split("; ").Contains), Is.EqualTo(layer.Before.Split("; ")), $"{name}, {layer}");
                }
            }
        });
    }

    [Test]
    [Description("Hair and beard appear once each, each in its own colour, also in characters without a list of markings.")]
    public async Task HairAndBeardKeepTheirOwnColors([Values] bool withList)
    {
        var profile = MakeProfile(withList ? "[]" : null);
        var (faults, looks) = await Read(converter =>
        {
            var problems = new List<LooksFault>();
            return (problems, SavedLooks.Read(profile, converter, problems));
        });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(faults, Is.Empty);
            Assert.That(Texts(looks, "Head", HumanoidVisualLayers.Hair), Is.EqualTo(new[] { $"{Hair}@{Red.ToHex()}" }));
            Assert.That(Texts(looks, "Head", HumanoidVisualLayers.FacialHair), Is.EqualTo(new[] { $"{Beard}@{Green.ToHex()}" }));
            Assert.That(AllTexts(looks), Has.Count.EqualTo(2));
        }
    }

    [Test]
    [Description("Official's versions also write hair and beard into the old list. They must not appear twice.")]
    public async Task HairThatIsAlsoInTheListAppearsOnce()
    {
        var old = MakeLooks(Make(Hair, Red), Make(Beard, Green));
        var (looks, back) = await Read(converter => ThereAndBack(converter, old, Human, []));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(AllTexts(looks), Has.Count.EqualTo(2));
            Assert.That((back.Hair, back.HairColor, back.Beard, back.BeardColor), Is.EqualTo((Hair, Red, Beard, Green)));
            Assert.That(back.Markings, Is.Empty, "The version before would show them twice.");
        }
    }

    [Test]
    public async Task HairOfTwoPicturesHasItsColorTwice()
    {
        var old = MakeLooks() with { Hair = HairOfTwoPictures, Beard = BeardOfTwoPictures };
        var (looks, back) = await Read(converter => ThereAndBack(converter, old, Human, []));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Texts(looks, "Head", HumanoidVisualLayers.Hair), Is.EqualTo(new[] { $"{HairOfTwoPictures}@{Red.ToHex()},{Red.ToHex()}" }));
            Assert.That((back.Hair, back.HairColor, back.Beard, back.BeardColor), Is.EqualTo((HairOfTwoPictures, Red, BeardOfTwoPictures, Green)));
        }
    }

    [Test]
    [Description("The order within a layer is the player's and wins over the order of the list before.")]
    public async Task ANewOrderWithinALayerIsWritten()
    {
        var (written, expected) = await Read(converter =>
        {
            var ids = _markings.Markings.Values
                .Where(marking => marking.BodyPart == HumanoidVisualLayers.Chest && _markings.CanBeApplied(GroupOf(Human), Sex.Male, marking))
                .Select(marking => marking.ID)
                .Order(StringComparer.Ordinal)
                .Take(3)
                .ToList();
            var arm = _markings.Markings.Values.First(marking => marking.BodyPart == HumanoidVisualLayers.LArm && _markings.CanBeApplied(GroupOf(Human), Sex.Male, marking)).ID;
            var old = MakeLooks(Make(ids[0], Red), Make(arm, Red), Make(ids[1], Red));
            var turned = converter.Convert(MakeLooks(Make(ids[1], Blue), Make(arm, Red), Make(ids[2], Blue), Make(ids[0], Red)), Human, []);
            return (converter.ConvertBack(turned, old).Markings.Where(marking => marking.MarkingId != arm).Select(marking => marking.MarkingId).ToList(), new List<string> { ids[1], ids[2], ids[0] });
        });
        Assert.That(written, Is.EqualTo(expected));
    }

    [Test]
    [Description("Somebody without hair has a colour for it in the old columns. Official's form has no place for it, so it comes from the values before.")]
    public async Task TheHairColorOfABaldCharacterIsKept()
    {
        var old = MakeLooks() with { Hair = HairStyles.DefaultHairStyle, Beard = HairStyles.DefaultFacialHairStyle };
        var faults = new List<LooksFault>();
        var (looks, back) = await Read(converter => ThereAndBack(converter, old, Human, faults));
        var alone = await Read(converter => converter.ConvertBack(looks));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(faults, Is.Empty, "To have no hair is nothing wrong.");
            Assert.That(looks.Markings, Is.Empty);
            Assert.That((back.Hair, back.HairColor, back.Beard, back.BeardColor), Is.EqualTo((old.Hair, Red, old.Beard, Green)));
            Assert.That((alone.Hair, alone.HairColor), Is.EqualTo((old.Hair, Color.Black)));
        }
    }

    [Test]
    [Description("What can't be read or placed is reported, and the rest of the character is kept.")]
    public async Task WhatHasNoPlaceIsReported()
    {
        var good = await Read(_ => FindMarking(marking => marking.Sprites.Count == 1));
        var profile = MakeProfile(JsonSerializer.Serialize(new object?[]
        {
            "MarkingFromAnotherServer@#FFFFFFFF", $"{good}@{Blue.ToHex()}", "NoColours", "Two@#FFFFFFFF@Signs", "", null, 5, $"{good}@nonsense",
        }));
        profile.HairName = "HairThatIsGone";
        profile.FacialHairName = Hair;
        var (faults, looks) = await Read(converter =>
        {
            var problems = new List<LooksFault>();
            return (problems, SavedLooks.Read(profile, converter, problems));
        });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(faults, Is.EquivalentTo(new LooksFault[]
            {
                new(LooksFaultKind.UnknownMarking, "MarkingFromAnotherServer@#FFFFFFFF"),
                new(LooksFaultKind.BrokenMarking, "NoColours"),
                new(LooksFaultKind.BrokenMarking, "Two@#FFFFFFFF@Signs"),
                new(LooksFaultKind.BrokenMarking, ""),
                new(LooksFaultKind.BrokenMarking, "null"),
                new(LooksFaultKind.BrokenMarking, "5"),
                new(LooksFaultKind.BrokenColor, "nonsense"),
                new(LooksFaultKind.UnknownMarking, "HairThatIsGone"),
                new(LooksFaultKind.WrongStyle, Hair),
            }));
            Assert.That(AllTexts(looks), Is.EqualTo(new[] { $"{good}@{Blue.ToHex()}", $"{good}@{Color.White.ToHex()}" }));
        }
    }

    [Test]
    [Description("Before, such a character couldn't be loaded at all, so a host has to hear of it. What was meant is kept.")]
    public async Task ColorsThatCouldNotBeReadAreReported()
    {
        var good = await Read(_ => FindMarking(marking => marking.Sprites.Count == 1));
        var profile = MakeProfile($"[\"{good}@red\", \"{good}@\", \"{good}@#0F0\"]");
        profile.HairColor = "Red";
        profile.EyeColor = "blue";
        var (faults, looks) = await Read(converter => (SavedLooks.Check(profile, converter).Faults, SavedLooks.Read(profile, converter, [])));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Assert.Throws<ArgumentException>(() => Marking.ParseFromDbString($"{good}@red")), Is.Not.Null);
            Assert.That(Assert.Throws<ArgumentException>(() => Marking.ParseFromDbString($"{good}@")), Is.Not.Null);
            Assert.That(faults, Is.EquivalentTo(new[] { "red", $"{good}@", "Red", "blue" }.Select(text => new LooksFault(LooksFaultKind.BrokenColor, text))));
            Assert.That(looks.EyeColor, Is.EqualTo(Color.Blue));
            Assert.That(AllTexts(looks), Is.EquivalentTo(new[] { $"{good}@#FF0000FF", $"{good}@", $"{good}@#00FF00FF", $"{Hair}@#FF0000FF", $"{Beard}@{Green.ToHex()}" }));
        }
    }

    [Test]
    public async Task AListThatIsNoListIsReported()
    {
        var profile = MakeProfile("{\"a\": 1}");
        var (faults, looks) = await Read(converter =>
        {
            var problems = new List<LooksFault>();
            return (problems, SavedLooks.Read(profile, converter, problems));
        });
        Assert.That(faults.Select(fault => fault.Kind), Is.EqualTo(new[] { LooksFaultKind.BrokenList }));
        Assert.That(AllTexts(looks), Has.Count.EqualTo(2));
    }

    [Test]
    [Description("The conversion keeps the colours as they are. The check keeps those that are there, instead of making all white as before.")]
    public async Task AWrongNumberOfColorsIsPutRight()
    {
        var id = await Read(_ => FindMarking(marking => marking.Sprites.Count == 3));
        Color[][] saved = [[Red], [], [Red, Green, Blue, Skin]];
        Color[][] expected = [[Red, Red, Red], [Color.White, Color.White, Color.White], [Red, Green, Blue]];
        for (var i = 0; i < saved.Length; i++)
        {
            var marking = Make(id, saved[i]);
            var (looks, valid) = await Read(converter =>
            {
                var result = ThereAndBack(converter, MakeLooks(marking), Human, []).Looks;
                return (result, converter.EnsureValid(result, Human, Sex.Male, []));
            });
            using (Assert.EnterMultipleScope())
            {
                Assert.That(AllTexts(looks), Does.Contain(LooksConverter.ToText(marking)));
                Assert.That(AllTexts(valid), Does.Contain(LooksConverter.ToText(Make(id, expected[i]))));
            }
        }
    }

    [Test]
    [Description("Above a limit the earliest markings stay, also after a way through a database, which sorts the names.")]
    public async Task TheEarliestMarkingsStay()
    {
        var (expected, valid, limit) = await Read(converter =>
        {
            var human = SProtoMan.Index<SpeciesPrototype>(Human);
            var layer = _markings.Markings.Values
                .Where(marking => marking.MarkingCategory is not (MarkingCategories.Hair or MarkingCategories.FacialHair) && _markings.CanBeApplied(GroupOf(Human), Sex.Male, marking))
                .GroupBy(marking => marking.BodyPart)
                .First(group => converter.GetLimit(Human, group.Key) is { } count && group.Count() > count);
            var count = converter.GetLimit(human.ID, layer.Key)!.Value;
            var color = 0;
            // Backwards, so that the order of the names would give something else.
            var list = layer.OrderByDescending(marking => marking.ID, StringComparer.Ordinal)
                .Take(count + 1)
                .Select(marking => SampleCharacters.MakeMarking(Catalog, marking.ID, ref color))
                .Select(marking => new Marking(marking.Id, marking.Colors.ToList()))
                .ToList();
            var looks = ThereAndBack(converter, MakeLooks([..list]), Human, []).Looks;
            return (list.Take(count).Select(LooksConverter.ToText).ToList(),
                Texts(converter.EnsureValid(looks, Human, Sex.Male, []), converter.GetOwners(Human)[layer.Key], layer.Key),
                count);
        });
        Assert.That(limit, Is.GreaterThan(0));
        Assert.That(valid, Is.EqualTo(expected));
    }

    [Test]
    [Description("A species' own tail, ears or IPC limbs follow the skin colour, also after the character was saved in the new form.")]
    public async Task DefaultMarkingsFollowTheSkinColor()
    {
        var found = 0;
        var faults = await Read(converter =>
        {
            var result = new List<string>();
            foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(species => species.RoundStart))
            {
                var profile = MakeProfile("[]");
                profile.Species = species.ID;
                profile.Sex = species.Sexes[0].ToString();
                profile.HairName = HairStyles.DefaultHairStyle;
                profile.FacialHairName = HairStyles.DefaultFacialHairStyle;
                profile.SkinColor = HumanoidCharacterAppearance.DefaultWithSpecies(species.ID).SkinColor.ToHex();
                SavedLooks.Write(profile, Load(), converter);
                if (profile.Markings!.RootElement.GetRawText() != "[]")
                    result.Add($"{species.ID}: {profile.Markings.RootElement} was saved, but nobody chose it");

                var skin = SProtoMan.Index(species.SkinColoration).Strategy.ClosestSkinColor(Color.FromHex("#2050A0FF"));
                SavedLooks.Write(profile, Load().WithSkinColor(skin), converter);
                var old = new OldLooks(HairStyles.DefaultHairStyle, Red, HairStyles.DefaultFacialHairStyle, Green, Blue, skin, []);
                found += LooksConverter.Flatten(converter.Dress(Load(), species.ID).Markings).Count;
                result.AddRange(converter.CompareWorn(old, Load(), species.ID, species.Sexes[0]).Select(difference => $"{species.ID}: {difference}"));

                HumanoidCharacterAppearance Load() => converter.EnsureValid(SavedLooks.Read(profile, converter, []), species.ID, species.Sexes[0], []);
            }

            return result;
        });
        Assert.That(found, Is.GreaterThan(20), "Hardly any species has default markings any more.");
        AssertNone(faults);
    }

    [Test]
    [Description("What a species never goes without is added when it is drawn, once.")]
    public async Task MissingRequiredMarkingsAreAdded()
    {
        var (first, second, required) = await Read(converter =>
        {
            var bare = MakeLooks() with { Hair = HairStyles.DefaultHairStyle, Beard = HairStyles.DefaultFacialHairStyle };
            var valid = converter.Dress(converter.EnsureValid(converter.Convert(bare, Ipc, []), Ipc, Sex.Unsexed, []), Ipc);
            return (AllTexts(valid),
                AllTexts(converter.Dress(converter.EnsureValid(valid, Ipc, Sex.Unsexed, []), Ipc)),
                converter.GetOldLimits(Ipc).Defaults
                    .SelectMany(defaults => defaults.Value.Take(converter.GetOldLimits(Ipc).Limits[defaults.Key]))
                    .Select(marking => marking.ToString())
                    .ToList());
        });
        using (Assert.EnterMultipleScope())
        {
            Assert.That(required, Is.Not.Empty);
            Assert.That(first.Select(text => text.Split('@')[0]), Is.EquivalentTo(required));
            Assert.That(second, Is.EqualTo(first));
        }
    }

    [Test]
    [Description("A marking that the species or the sex may not wear goes, and only that one.")]
    public async Task WhatIsNotAllowedGoes()
    {
        var (good, looks) = await Read(converter =>
        {
            var foreign = _markings.Markings.Values.First(marking => _markings.CanBeApplied(GroupOf(Ipc), Sex.Unsexed, marking) && !_markings.CanBeApplied(GroupOf(Human), Sex.Male, marking));
            var id = FindMarking(marking => marking.Sprites.Count == 1);
            var old = MakeLooks(Make(foreign.ID, Red), Make(id, Blue));
            return (id, converter.EnsureValid(converter.Convert(old, Human, []), Human, Sex.Male, []));
        });
        Assert.That(AllTexts(looks), Is.EquivalentTo(new[] { $"{good}@{Blue.ToHex()}", $"{Hair}@{Red.ToHex()}", $"{Beard}@{Green.ToHex()}" }));
    }

    [Test]
    [Description("A changed client can't have any number of the same marking saved on a layer without a limit. A few copies of old characters stay, and so does every other marking.")]
    public async Task SenselessNumbersOfAMarkingGo()
    {
        await Server.WaitAssertion(() =>
        {
            const HumanoidVisualLayers layer = HumanoidVisualLayers.Head;
            const string dwarf = "Dwarf";
            Assert.That(_markings.Looks.GetLimit(dwarf, layer), Is.Null);
            var ids = _markings.GetOffered(dwarf, layer, Sex.Male).Keys.Order(StringComparer.Ordinal).ToList();
            Assert.That(ids, Has.Count.GreaterThan(LooksConverter.MaxCopies));
            Assert.That(Check(Enumerable.Repeat(ids[0], 5000).Concat(ids)), Is.EqualTo(Enumerable.Repeat(ids[0], LooksConverter.MaxCopies).Concat(ids.Skip(1))));
            var few = ids.SelectMany(id => new[] { id, id }).ToList();
            Assert.That(Check(few), Is.EqualTo(few));

            IEnumerable<string> Check(IEnumerable<string> list)
            {
                var looks = _markings.Looks.ConvertMarkings(list.Select(id => _markings.Markings[id].AsMarking()), dwarf, []);
                return LooksConverter.Flatten(_markings.Looks.EnsureValidMarkings(looks, dwarf, Sex.Male, [])).Select(marking => marking.MarkingId.Id);
            }
        });
    }

    [Test]
    [Description("A changed client can't save a size that is not a number.")]
    public async Task ASizeThatIsNoNumberIsReplaced()
    {
        await Server.WaitAssertion(() =>
        {
            var species = SProtoMan.Index(HumanoidCharacterProfile.DefaultSpecies);
            var profile = new HumanoidCharacterProfile().WithSpecies(species.ID).WithHeight(float.NaN).WithWidth(float.PositiveInfinity);
            profile.EnsureValid(ServerSession!, Server.InstanceDependencyCollection);
            Assert.That((profile.Height, profile.Width), Is.EqualTo((species.DefaultHeight, species.MaxWidth)));
        });
    }

    [Test]
    [Description("The rules for jobs about hair look at the hair of a Vox and not at the comb on top of it.")]
    public async Task ACombIsNoHair()
    {
        await Server.WaitAssertion(() =>
        {
            const string vox = "Vox";
            const string comb = "LargeComb";
            var hair = _markings.GetOffered(vox, HumanoidVisualLayers.Hair, Sex.Male).Values
                .Where(marking => marking.MarkingCategory == MarkingCategories.Hair && marking.ID != HairStyles.DefaultHairStyle).Select(marking => marking.ID).Order(StringComparer.Ordinal).First();
            var bald = HumanoidCharacterProfile.DefaultWithSpecies(vox).WithSex(Sex.Male);
            var list = new[] { _markings.Markings[comb].AsMarking().WithColor(Color.Red), _markings.Markings[hair].AsMarking().WithColor(Color.Gray) };
            var both = bald.WithCharacterAppearance(bald.Appearance.WithMarkings(_markings.Looks.ConvertMarkings(list, vox, [])));
            Assert.That(both.Appearance.GetMarking(HumanoidVisualLayers.Hair)?.MarkingId.Id, Is.EqualTo(comb));
            Assert.That(both.Appearance.GetStyle(HumanoidVisualLayers.Hair)?.MarkingId.Id, Is.EqualTo(hair));

            using var scope = Assert.EnterMultipleScope();
            Assert.That(Allowed(new StyleRequirement { Styles = [hair] }, both), Is.False);
            Assert.That(Allowed(new StyleRequirement { Styles = [comb] }, both));
            Assert.That(Allowed(new SaturationRequirement { HairColorSaturation = 0.5 }, both), "The hair is grey, only the comb is red.");
            Assert.That(Allowed(new SaturationRequirement { HairColorSaturation = 0.5 }, bald));

            bool Allowed(JobRequirement rule, HumanoidCharacterProfile profile) => rule.Check(SEntMan, SProtoMan, profile, new Dictionary<string, TimeSpan>(), out _);
        });
    }

    [Test]
    [Description("Official's own way of reading its column understands what we write.")]
    public async Task OfficialCanReadTheColumn()
    {
        var (written, read) = await Read(converter =>
        {
            var id = FindMarking(marking => marking.Sprites.Count == 3);
            var looks = converter.Convert(MakeLooks(Make(id, Red, Green, Blue)), Human, []);
            using var stored = JsonSerializer.SerializeToDocument(LooksConverter.WriteMarkings(looks.Markings).ToJsonNode());
            var all = _serialization.Read<Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>>(
                stored.RootElement.ToDataNode(),
                notNullableOverride: true);
            return (AllTexts(looks), LooksConverter.Flatten(all).Select(LooksConverter.ToText).ToList());
        });
        Assert.That(written, Has.Count.EqualTo(3));
        Assert.That(read, Is.EqualTo(written));
    }

    /// <summary>
    /// The first marking of a kind that a human man may wear, but no hair.
    /// </summary>
    private string FindMarking(Func<MarkingPrototype, bool> wanted)
    {
        return _markings.Markings.Values
            .OrderBy(marking => marking.ID, StringComparer.Ordinal)
            .First(marking => marking.MarkingCategory is not (MarkingCategories.Hair or MarkingCategories.FacialHair)
                              && _markings.CanBeApplied(GroupOf(Human), Sex.Male, marking)
                              && !_markings.Looks.MustMatchSkin(Human, marking.BodyPart, out _)
                              && wanted(marking))
            .ID;
    }

    private static Profile MakeProfile(string? markings)
    {
        return new Profile
        {
            Species = Human,
            Sex = "Male",
            HairName = Hair,
            HairColor = Red.ToHex(),
            FacialHairName = Beard,
            FacialHairColor = Green.ToHex(),
            EyeColor = Blue.ToHex(),
            SkinColor = Skin.ToHex(),
            Markings = markings == null ? null : JsonDocument.Parse(markings),
        };
    }

    private static Profile MakeProfile(Dictionary<string, string?> row)
    {
        return new Profile
        {
            CharacterName = row["char_name"]!,
            Species = row["species"]!,
            Sex = row["sex"]!,
            HairName = row["hair_name"]!,
            HairColor = row["hair_color"]!,
            FacialHairName = row["facial_hair_name"]!,
            FacialHairColor = row["facial_hair_color"]!,
            EyeColor = row["eye_color"]!,
            SkinColor = row["skin_color"]!,
            Markings = row["markings"] is { } markings ? JsonDocument.Parse(markings) : null,
        };
    }
}
