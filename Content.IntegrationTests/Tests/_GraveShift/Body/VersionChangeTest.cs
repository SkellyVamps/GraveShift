// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._GraveShift.Body.Looks;
using Content.Server._GraveShift.Database;
using Content.Server.Database;
using Content.Shared._GraveShift.Humanoid;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Configuration;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Maths;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// Random characters in a database of the version before official's form of looks. This version opens it, saves them, the version before
/// gets them back and saves them its own way, and this version opens them again. Nobody may look different, but for the listed changes.
/// </summary>
[TestOf(typeof(SavedLooks))]
[Description("Runs on SQLite, and also on PostgreSQL if " + CharacterDatabase.PostgresVariable + " holds a connection string. Without it nothing here covers PostgreSQL.")]
public sealed class VersionChangeTest : GameTest
{
    private const int CharactersPerSpecies = 32;

    private static readonly string[] OddColors = ["Red", "", "#12345", "nonsense", "#0F0", "123456", "#GGGGGGFF"];

    private static IEnumerable<string> Engines => CharacterDatabase.Engines;

    [SidedDependency(Side.Server)] private readonly MarkingManager _markings = default!;
    [SidedDependency(Side.Server)] private readonly IConfigurationManager _cfg = default!;
    [SidedDependency(Side.Server)] private readonly ILogManager _log = default!;
    [SidedDependency(Side.Server)] private readonly IDependencyCollection _dependencies = default!;

    private MarkingCatalog Catalog => new(_markings);

    private LooksConverter Converter => _markings.Looks;

    // The server's thread does the work, the asserts are on the thread of the test. See SavedCharacterTest.
    private async Task<T> Read<T>(Func<T> get)
    {
        var result = default(T)!;
        await Server.WaitPost(() => result = get());
        return result;
    }

    private enum Kind : byte
    {
        /// <summary>As the version before saves any character.</summary>
        Usual,

        /// <summary>More markings than allowed, for example from a time with other limits.</summary>
        TooMany,

        /// <summary>Unknown markings, those of other species, and a wrong number of colours.</summary>
        Strange,

        /// <summary>Colours that can't be read. The version before can't load most of them at all.</summary>
        BrokenColors,

        /// <summary>No list of markings, or a broken one, hair that is gone, a sex that the species doesn't have.</summary>
        Broken,
    }

    private sealed record Character(Guid User, string Name, string Voice, SavedLooks.OldColumns Columns);

    private List<Character> MakeCharacters()
    {
        var random = new System.Random(8);
        var result = new List<Character>();
        var all = _markings.Markings.Values.OrderBy(marking => marking.ID, StringComparer.Ordinal).ToList();
        foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>().OrderBy(species => species.ID, StringComparer.Ordinal))
        {
            var pools = species.Sexes.ToDictionary(sex => sex, sex => all.Where(marking => _markings.CanBeApplied(species.MarkingsGroup, sex, marking)).ToList());
            for (var i = 0; i < CharactersPerSpecies; i++)
            {
                var kind = i < 12 ? Kind.Usual : (Kind) (i % 5);
                var sex = random.Next(10) == 0 ? (Sex) random.Next(3) : Pick(species.Sexes);
                if (!pools.TryGetValue(sex, out var pool))
                    pool = pools[species.Sexes[0]];
                var others = pool.Where(marking => marking.MarkingCategory is not (MarkingCategories.Hair or MarkingCategories.FacialHair)).ToList();
                var markings = new List<Marking>();
                for (var j = random.Next(kind == Kind.TooMany ? 60 : 12); j > 0 && others.Count > 0; j--)
                    markings.Add(MakeMarking(Pick(others)));

                var hair = PickStyle(MarkingCategories.Hair, HairStyles.DefaultHairStyle);
                var beard = PickStyle(MarkingCategories.FacialHair, HairStyles.DefaultFacialHairStyle);
                if (kind == Kind.Strange)
                {
                    markings.Insert(random.Next(markings.Count + 1), new Marking("MarkingFromAnotherServer", new List<Color> { MakeColor() }));
                    markings.Insert(random.Next(markings.Count + 1), MakeMarking(Pick(all)));
                    var wrong = MakeMarking(Pick(others.Count > 0 ? others : all));
                    markings.Add(new Marking(wrong.MarkingId, random.Next(2) == 0 ? wrong.MarkingColors.Append(MakeColor()) : wrong.MarkingColors.Take(1)));
                }

                // The windows never offered a marking that somebody had already.
                markings = markings.DistinctBy(marking => marking.MarkingId).ToList();
                // The game always saved the list sorted into the old categories, the one that came first on top.
                markings = markings.GroupBy(marking => _markings.TryGetMarking(marking, out var prototype) ? prototype.MarkingCategory : (MarkingCategories?) null)
                    .SelectMany(category => category)
                    .ToList();
                var old = new OldLooks(hair, MakeColor(), beard, MakeColor(), MakeColor(), MakeColor(), markings);
                if (kind == Kind.Usual)
                {
                    var (played, playedSex) = Converter.GetPlayed(species.ID, sex);
                    if (played == species.ID)
                        old = Converter.EnsureValidOld(old, played, playedSex);
                }

                var texts = old.Markings.Select(LooksConverter.ToText).ToList<string?>();
                var columns = new SavedLooks.OldColumns(species.ID,
                    sex.ToString(),
                    old.Hair,
                    old.HairColor.ToHex(),
                    old.Beard,
                    old.BeardColor.ToHex(),
                    old.Eyes.ToHex(),
                    old.Skin.ToHex(),
                    ToJson(texts));
                switch (kind)
                {
                    case Kind.BrokenColors:
                        for (var j = 0; j < texts.Count; j += 2)
                            texts[j] = texts[j]!.Split('@')[0] + "@" + string.Join(',', _markings.Markings[texts[j]!.Split('@')[0]].Sprites.Select(_ => Pick(OddColors)));
                        columns = columns with
                        {
                            Markings = ToJson(texts),
                            HairColor = Pick(OddColors),
                            FacialHairColor = Pick(OddColors),
                            EyeColor = Pick(OddColors),
                            SkinColor = random.Next(2) == 0 ? Pick(OddColors) : columns.SkinColor,
                        };
                        break;
                    case Kind.Broken:
                        texts.InsertRange(random.Next(texts.Count + 1), ["NoColours", "Two@#FFFFFFFF@Signs", ""]);
                        columns = columns with
                        {
                            Markings = random.Next(3) switch { 0 => null, 1 => ToJson(Array.Empty<string>()), _ => ToJson(texts) },
                            HairName = random.Next(2) == 0 ? "HairFromAnotherServer" : columns.HairName,
                            FacialHairName = random.Next(2) == 0 ? string.Empty : columns.FacialHairName,
                        };
                        break;
                }

                var name = $"{species.ID} {i} {kind}";
                var (body, bodySex) = Converter.GetPlayed(species.ID, sex);
                var voice = SProtoMan.Index<SpeciesPrototype>(body).DefaultSoundsBySex[(int) bodySex];
                result.Add(new Character(new Guid(result.Count + 1, 8, 8, new byte[8]), name, voice, columns));

                string PickStyle(MarkingCategories category, string none)
                {
                    var styles = pool.Where(marking => marking.MarkingCategory == category).ToList();
                    return styles.Count == 0 || random.Next(4) == 0 ? none : Pick(styles).ID;
                }
            }
        }

        return result;

        T Pick<T>(IReadOnlyList<T> list) => list[random.Next(list.Count)];

        Color MakeColor() => new((byte) random.Next(256), (byte) random.Next(256), (byte) random.Next(256), (byte) (random.Next(4) == 0 ? random.Next(256) : 255));

        // Hair and beards never were transparent, also not those that official's versions write into the list.
        Marking MakeMarking(MarkingPrototype marking) => new(marking.ID,
            marking.Sprites.Select(_ => marking.MarkingCategory is MarkingCategories.Hair or MarkingCategories.FacialHair ? MakeColor().WithAlpha(1f) : MakeColor()));

        static JsonElement ToJson(IEnumerable<string?> texts) => JsonSerializer.SerializeToElement(texts);
    }

    /// <summary>
    /// What the version before did to a row when it saved: official's column empty, everything in the old ones.
    /// </summary>
    private static void SaveAsBefore(Profile profile, SavedLooks.OldColumns columns)
    {
        profile.HairName = columns.HairName!;
        profile.HairColor = columns.HairColor!;
        profile.FacialHairName = columns.FacialHairName!;
        profile.FacialHairColor = columns.FacialHairColor!;
        profile.EyeColor = columns.EyeColor!;
        profile.SkinColor = columns.SkinColor!;
        profile.Markings = columns.Markings is { } markings ? JsonSerializer.SerializeToDocument(markings) : null;
        profile.OrganMarkings = null;
    }

    /// <summary>
    /// How the version before read the columns. It throws where that version did.
    /// </summary>
    private static OldLooks LoadAsBefore(Profile profile)
    {
        var markings = new List<Marking>();
        foreach (var text in profile.Markings?.Deserialize<List<string>>() ?? [])
        {
            if (Marking.ParseFromDbString(text) is { } marking)
                markings.Add(marking);
        }

        return new OldLooks(profile.HairName,
            Color.FromHex(profile.HairColor),
            profile.FacialHairName,
            Color.FromHex(profile.FacialHairColor),
            Color.FromHex(profile.EyeColor),
            Color.FromHex(profile.SkinColor),
            markings);
    }

    private async Task<Dictionary<string, HumanoidCharacterProfile>> Load(CharacterDatabase database, List<Character> characters)
    {
        var db = database.Open();
        var result = new Dictionary<string, HumanoidCharacterProfile>();
        foreach (var character in characters)
        {
            var preferences = await db.GetPlayerPreferencesAsync(new NetUserId(character.User));
            result.Add(character.Name, (HumanoidCharacterProfile) preferences!.Characters.Single().Value);
        }

        return result;
    }

    private static async Task Save(CharacterDatabase database, List<Character> characters, Dictionary<string, HumanoidCharacterProfile> profiles)
    {
        var db = database.Open();
        foreach (var character in characters)
            await db.SaveCharacterSlotAsync(new NetUserId(character.User), profiles[character.Name], 0);
    }

    private static async Task<Dictionary<string, Profile>> ReadRows(CharacterDatabase database)
    {
        await using var context = database.OpenContext();
        return await context.Profile.AsNoTracking().ToDictionaryAsync(profile => profile.CharacterName);
    }

    /// <summary>
    /// The checks of the server before anybody plays or saves a character.
    /// </summary>
    private Dictionary<string, HumanoidCharacterProfile> MakePlayed(Dictionary<string, HumanoidCharacterProfile> loaded)
    {
        return loaded.ToDictionary(entry => entry.Key,
            entry =>
            {
                var played = new HumanoidCharacterProfile(entry.Value);
                played.EnsureValid(ServerSession!, _dependencies);
                return played;
            });
    }

    /// <summary>
    /// The categories that hold more than the version before allowed. One that the species can't wear took a place, too.
    /// </summary>
    private HashSet<MarkingCategories> GetCrowded(OldLooks looks, string species)
    {
        var limits = Converter.GetOldLimits(species).Limits;
        return looks.Markings
            .Where(marking => _markings.TryGetMarking(marking, out _))
            .GroupBy(marking => _markings.Markings[marking.MarkingId].MarkingCategory)
            .Where(category => limits.TryGetValue(category.Key, out var limit) && category.Count() > limit)
            .Select(category => category.Key)
            .ToHashSet();
    }

    /// <summary>
    /// The looks that a character starts with. If the species doesn't have the saved sex, the markings are checked for that sex and only
    /// then the sex is put right, before and now.
    /// </summary>
    private OldLooks ReadFirst(Character character)
    {
        var looks = SavedLooks.ReadOld(character.Columns, []);
        var saved = Enum.Parse<Sex>(character.Columns.Sex!);
        return looks with
        {
            Markings = looks.Markings.Where(marking => !_markings.TryGetMarking(marking, out var prototype) || (prototype.SexRestriction ?? saved) == saved).ToList(),
        };
    }

    /// <summary>
    /// What this version shows and the one before didn't, or the other way round, but for the wanted changes.
    /// </summary>
    private IEnumerable<string> FindDifferences(string name, OldLooks before, HumanoidCharacterProfile now)
    {
        var (species, sex) = (now.Species.Id, now.Sex);
        var crowded = GetCrowded(before, species);
        var wrongColors = before.Markings
            .Where(marking => _markings.TryGetMarking(marking, out var prototype) && prototype.Sprites.Count != marking.MarkingColors.Count)
            .Select(marking => marking.MarkingId.Id)
            .ToHashSet();
        foreach (var difference in Converter.CompareWorn(before, now.Appearance, species, sex, true))
        {
            if (difference.Kind != LooksDifferenceKind.ShownOtherwise || difference.Layer is not { } layer)
            {
                yield return $"{name}: {difference}";
                continue;
            }

            // Nobody ever saw these.
            if (UnseenLayers.Contains(species, layer))
                continue;

            // White before if the number of colours was wrong. Now the colours that are there stay.
            var old = Split(difference.Before);
            var worn = Split(difference.After);
            // The standard Vox scales and harpy wings are no longer put on top of the chosen ones.
            foreach (var id in old.Select(Id).Distinct().ToList())
            {
                var chosen = before.Markings.Count(marking => marking.MarkingId == id);
                for (var surplus = old.Count(text => Id(text) == id) - Math.Max(chosen, 1); surplus > 0; surplus--)
                    old.RemoveAt(old.FindLastIndex(text => Id(text) == id && !worn.Contains(text)) is >= 0 and var other ? other : old.FindLastIndex(text => Id(text) == id));
            }

            // The game put a standard one there, because what was chosen had no place. Now it has.
            if (old.Count == 1 && crowded.Contains(_markings.Markings[Id(old[0])].MarkingCategory) && worn.Count > 0 && before.Markings.All(marking => marking.MarkingId != Id(old[0])))
                old.Clear();

            // More of a kind can bring the kind on top of another one.
            var moved = worn.Any(text => crowded.Contains(_markings.Markings[Id(text)].MarkingCategory));
            if (moved)
                old = worn.Where(old.Remove).Concat(old).ToList();

            // Everything that was there is there, in the same order.
            var rest = new Queue<string>(old);
            foreach (var text in worn)
            {
                if (rest.TryPeek(out var next) && next == text)
                    rest.Dequeue();
                // Above the old limits more stays than before, but nothing that nobody chose.
                else if (!crowded.Contains(_markings.Markings[Id(text)].MarkingCategory) || before.Markings.All(marking => marking.MarkingId != Id(text)))
                    yield return $"{name}: {text} is new. {difference}. Saved were {string.Join("; ", before.Markings.Select(LooksConverter.ToText))}";
            }

            if (rest.Count > 0)
                yield return $"{name}: {string.Join("; ", rest)} is gone. {difference}. Saved were {string.Join("; ", before.Markings.Select(LooksConverter.ToText))}";
        }

        List<string> Split(string list) => list.Split("; ", StringSplitOptions.RemoveEmptyEntries).Select(text => wrongColors.Contains(Id(text)) ? Id(text) : text).ToList();

        static string Id(string text) => text.Split('@')[0];
    }

    private static void AssertNone(List<string> faults, string step)
    {
        Assert.That(faults, Is.Empty, $"{step}: {faults.Count} faults, the first ones:\n{string.Join('\n', faults.Take(15))}");
    }

    // The order of organs and of layers means nothing, that within a layer does.
    private static string Text(JsonElement organs)
    {
        return string.Join('\n', organs.EnumerateObject()
            .SelectMany(organ => organ.Value.EnumerateObject().Select(layer => $"{organ.Name} {layer.Name} {JsonSerializer.Serialize(layer.Value)}"))
            .Order(StringComparer.Ordinal));
    }

    private static string Text(SavedLooks.OldColumns columns)
    {
        // PostgreSQL adds spaces to a list.
        var list = columns.Markings is { ValueKind: not JsonValueKind.Null } markings ? JsonSerializer.Serialize(markings.Deserialize<List<string?>>()) : null;
        return JsonSerializer.Serialize(new[]
        {
            columns.Species, columns.Sex, columns.HairName, columns.HairColor, columns.FacialHairName, columns.FacialHairColor, columns.EyeColor, columns.SkinColor, list,
        });
    }

    [Test]
    public async Task CharactersLookTheSameThereAndBackAndThereAgain([ValueSource(nameof(Engines))] string engine)
    {
        var characters = await Read(MakeCharacters);
        Assert.That(characters, Has.Count.GreaterThan(1000));
        await using var database = await CharacterDatabase.Create(engine, _cfg, _log, _markings);
        Assert.That(await database.Open().GetPlayerPreferencesAsync(SavedCharacterTest.User), Is.Null);
        await using (var context = database.OpenContext())
        {
            foreach (var character in characters)
            {
                var profile = new Profile
                {
                    CharacterName = character.Name,
                    FlavorText = string.Empty,
                    Age = 30,
                    Species = character.Columns.Species!,
                    Sex = character.Columns.Sex!,
                    Gender = "Epicene",
                    Voice = character.Voice,
                    BarkVoice = SharedHumanoidAppearanceSystem.DefaultBarkVoice,
                };
                SaveAsBefore(profile, character.Columns);
                context.Preference.Add(new Preference { UserId = character.User, AdminOOCColor = "#FF0000FF", Profiles = { profile } });
            }

            await context.SaveChangesAsync();
        }

        // This version opens the database.
        var rows = await ReadRows(database);
        var loaded = await Load(database, characters);
        var played = await Read(() => MakePlayed(loaded));
        AssertNone(await Read(() => characters.SelectMany(character => FindDifferences(character.Name, ReadFirst(character), played[character.Name])).ToList()), "first start");
        AssertNone(await Read(() => characters.SelectMany(character => FindLies(rows[character.Name], loaded[character.Name])).ToList()), "checksavedlooks");
        Assert.That((await ReadRows(database)).Values.Where(row => row.OrganMarkings != null || row.OldLooks != null), Is.Empty, "Loading writes nothing.");

        // It saves everybody, three times. Nothing changes any more after the first time.
        var texts = await Read(() => played.ToDictionary(entry => entry.Key, entry => Catalog.Describe(entry.Value, true)));
        var saved = new List<Dictionary<string, string>>();
        for (var i = 0; i < 3; i++)
        {
            await Save(database, characters, played);
            var stored = await Load(database, characters);
            SavedCharacterTest.AssertSame(await Read(() => stored.ToDictionary(entry => entry.Key, entry => Catalog.Describe(entry.Value, true))), texts);
            played = await Read(() => MakePlayed(stored));
            SavedCharacterTest.AssertSame(await Read(() => played.ToDictionary(entry => entry.Key, entry => Catalog.Describe(entry.Value, true))), texts);
            saved.Add((await ReadRows(database)).ToDictionary(entry => entry.Key,
                entry => $"{Text(SavedLooks.OldColumns.Of(entry.Value))}\n{Text(entry.Value.OrganMarkings!.RootElement)}\n{entry.Value.OldLooks!.RootElement}"));
        }

        for (var i = 1; i < 3; i++)
            AssertNone(saved[0].Where(entry => saved[i][entry.Key] != entry.Value).Select(entry => $"{entry.Key}:\n{entry.Value}\n{saved[i][entry.Key]}").ToList(), $"save {i + 1}");

        // The version before takes the database back.
        rows = await ReadRows(database);
        AssertNone(characters
            .Where(character => Text(SavedLooks.ReadCopy(rows[character.Name])!) != Text(character.Columns))
            .Select(character => $"{character.Name}: {Text(character.Columns)} was copied as {Text(SavedLooks.ReadCopy(rows[character.Name])!)}")
            .ToList(), "copy of the old columns");
        var back = characters.ToDictionary(character => character.Name, character => LoadAsBefore(rows[character.Name]));
        AssertNone(await Read(() => characters
            .SelectMany(character => FindDifferences(character.Name, back[character.Name], played[character.Name])
                .Concat(FindChanges(character, back[character.Name], played[character.Name])))
            .ToList()), "way back");

        // There it is saved, and this version opens it again.
        var between = await Read(() => characters.ToDictionary(character => character.Name,
            character => Converter.EnsureValidOld(back[character.Name], played[character.Name].Species, played[character.Name].Sex)));
        await using (var context = database.OpenContext())
        {
            foreach (var profile in await context.Profile.ToListAsync())
            {
                var looks = between[profile.CharacterName];
                SaveAsBefore(profile,
                    new SavedLooks.OldColumns(null, null, looks.Hair, looks.HairColor.ToHex(), looks.Beard, looks.BeardColor.ToHex(), looks.Eyes.ToHex(), looks.Skin.ToHex(),
                        JsonSerializer.SerializeToElement(looks.Markings.Select(LooksConverter.ToText))));
            }

            await context.SaveChangesAsync();
        }

        loaded = await Load(database, characters);
        played = await Read(() => MakePlayed(loaded));
        AssertNone(await Read(() => characters.SelectMany(character => FindDifferences(character.Name, back[character.Name], played[character.Name])).ToList()), "second start");
        await Save(database, characters, played);
        rows = await ReadRows(database);
        AssertNone(characters
            .Where(character => SavedLooks.ReadCopy(rows[character.Name])!.Earlier is not { } earlier || Text(earlier.Deserialize<SavedLooks.OldColumns>()!) != Text(character.Columns))
            .Select(character => character.Name)
            .ToList(), "the first copy is in the second one");
    }

    /// <summary>
    /// The version before shows somebody it took back as it did in the beginning.
    /// </summary>
    private IEnumerable<string> FindChanges(Character character, OldLooks back, HumanoidCharacterProfile played)
    {
        var first = ReadFirst(character);
        var wrongColors = first.Markings
            .Where(marking => _markings.TryGetMarking(marking, out var prototype) && prototype.Sprites.Count != marking.MarkingColors.Count)
            .Select(marking => marking.MarkingId)
            .ToHashSet();
        var crowded = GetCrowded(first, played.Species);
        var before = Describe(first);
        var after = Describe(back);
        if (before != after)
            yield return $"{character.Name}: the version before showed {before} and shows {after}";
        var bald = first.Hair == HairStyles.DefaultHairStyle && !first.Markings.Any(marking => IsKind(marking, MarkingCategories.Hair));
        if (bald && back.HairColor.ToHex() != HumanoidCharacterAppearance.ClampColor(first.HairColor).ToHex())
            yield return $"{character.Name}: the hair colour of somebody bald";

        bool IsKind(Marking marking, MarkingCategories category) => _markings.TryGetMarking(marking, out var prototype) && prototype.MarkingCategory == category;

        string Describe(OldLooks looks)
        {
            var (eyes, skin, markings) = Converter.GetWornNow(looks, played.Species, played.Sex, true);
            var layers = markings
                .Where(marking => !crowded.Contains(_markings.Markings[marking.MarkingId].MarkingCategory)) // FindDifferences has these.
                .Where(marking => !UnseenLayers.Contains(played.Species, _markings.Markings[marking.MarkingId].BodyPart))
                .GroupBy(marking => _markings.Markings[marking.MarkingId].BodyPart)
                .OrderBy(layer => layer.Key)
                .Select(layer => string.Join("; ", layer.Select(marking => wrongColors.Contains(marking.MarkingId) ? marking.MarkingId.Id : LooksConverter.ToText(marking))));
            return $"{eyes.ToHex()} {skin.ToHex()} {string.Join(" | ", layers)}";
        }
    }

    /// <summary>
    /// Where the command that lists the differences says something else than what loading the character does.
    /// </summary>
    private IEnumerable<string> FindLies(Profile row, HumanoidCharacterProfile loaded)
    {
        var (faults, differences) = SavedLooks.Check(row, Converter);
        var (species, sex) = Converter.GetPlayed(row.Species, Enum.Parse<Sex>(row.Sex));
        var old = SavedLooks.ReadOld(SavedLooks.OldColumns.Of(row), []);
        var real = Converter.CompareWorn(old, loaded.Appearance, species, sex);
        if (!differences.Where(difference => difference.Kind != LooksDifferenceKind.NotTheSameBack).SequenceEqual(real))
            yield return $"{row.CharacterName}: says {string.Join(" | ", differences)}, but it is {string.Join(" | ", real)}";

        var kept = LooksConverter.Flatten(loaded.Appearance.Markings).Select(marking => marking.MarkingId.Id).ToHashSet();
        foreach (var id in old.Markings.Select(marking => marking.MarkingId.Id).Append(old.Hair).Append(old.Beard))
        {
            if (id != string.Empty && id != HairStyles.DefaultHairStyle && id != HairStyles.DefaultFacialHairStyle && !kept.Contains(id) && !faults.Any(fault => fault.Text.StartsWith(id)))
                yield return $"{row.CharacterName}: {id} isn't loaded, and nobody says so";
        }
    }
}
