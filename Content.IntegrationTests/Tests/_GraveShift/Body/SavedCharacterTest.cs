// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Database;
using Content.Shared.CCVar;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Station.Systems;
using Npgsql;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// Saved characters keep their looks: in the database, in rows written by the version from before the new body system, and in files.
/// </summary>
[TestOf(typeof(ServerDbBase))]
[Parallelizable(ParallelScope.Self)] // One after the other, so that they share a server.
[Description("Runs on SQLite, and also on PostgreSQL if " + CharacterDatabase.PostgresVariable + " holds a connection string. Without it nothing here covers PostgreSQL.")]
public sealed class SavedCharacterTest : GameTest
{
    private const string OldRowsFile = "old-character-rows.json";
    private const string OldLooksFile = "old-character-looks.txt";
    private const string OldExportFile = "old-character-export.yml";
    private const string OldExportLookFile = "old-character-export-look.txt";

    private const string OldWornLooksFile = "old-character-worn-looks.txt";

    private const string StoredTitle = "== stored: ";
    private const string PlayedTitle = "== played: ";
    private const string WornTitle = "== worn: ";

    // Their list of markings isn't what the game writes, or a part of it isn't kept.
    private static readonly string[] OddRows = ["unknown marking", "too many and too few colours", "marking of another species", "above the limits", "no list of markings", "broken markings",
        "no body markings", "skin of no human", "too large and too thin", "hair and beard that are gone", "hair of another species", "marking of another sex", "above the limits of an IPC"];

    internal static readonly NetUserId User = new(new Guid("640bd619-fc8d-4fe2-bf3c-4a5fb17d6ddd"));

    // What the server's thread has to do goes into Read, and the asserts are on the thread of the test: on the server's, NUnit writes
    // them down for the test that started the server, which can be over already.
    private async Task<T> Read<T>(Func<T> get)
    {
        var result = default(T)!;
        await Server.WaitPost(() => result = get());
        return result;
    }

    private static IEnumerable<string> Engines => CharacterDatabase.Engines;

    [SidedDependency(Side.Server)] private readonly SharedHumanoidAppearanceSystem _humanoids = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _maps = default!;
    [SidedDependency(Side.Server)] private readonly StationSpawningSystem _spawning = default!;
    [SidedDependency(Side.Server)] private readonly MarkingManager _markings = default!;
    [SidedDependency(Side.Server)] private readonly IConfigurationManager _cfg = default!;
    [SidedDependency(Side.Server)] private readonly ILogManager _log = default!;
    [SidedDependency(Side.Server)] private readonly IDependencyCollection _dependencies = default!;

    private MarkingCatalog Catalog => new(SProtoMan, _markings);

    private Task<CharacterDatabase> CreateDatabase(string engine) => CharacterDatabase.Create(engine, _cfg, _log);

    internal static async Task<Dictionary<string, HumanoidCharacterProfile>> Load(ServerDbBase db)
    {
        var preferences = await db.GetPlayerPreferencesAsync(User);
        Assert.That(preferences, Is.Not.Null);
        return preferences!.Characters.Values.Cast<HumanoidCharacterProfile>().ToDictionary(profile => profile.Name);
    }

    /// <summary>
    /// The look of a character after the checks that the server does before anybody plays it.
    /// </summary>
    private string DescribePlayed(HumanoidCharacterProfile stored)
    {
        return Catalog.Describe(MakePlayed(stored), false, GetWrongColors(stored));
    }

    private HumanoidCharacterProfile MakePlayed(HumanoidCharacterProfile stored)
    {
        var played = new HumanoidCharacterProfile(stored);
        played.EnsureValid(ServerSession!, _dependencies);
        return played;
    }

    /// <summary>
    /// Markings with a wrong number of colours turn white today, which is to become better. Only the marking itself counts.
    /// </summary>
    private HashSet<string> GetWrongColors(HumanoidCharacterProfile stored)
    {
        var catalog = Catalog;
        return CharacterLook.Of(stored).Markings.Where(marking => catalog.GetColorCount(marking.Id) != marking.Colors.Length).Select(marking => marking.Id).ToHashSet();
    }

    [Test]
    public async Task EveryMarkingOnEverySpeciesIsKept([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await CreateDatabase(engine);
        var characters = new List<(SpeciesPrototype Species, Sex Sex, NetUserId User, HumanoidCharacterProfile Profile, string Text)>();
        var covered = 0;
        await Server.WaitPost(() =>
        {
            foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>().OrderBy(species => species.ID, StringComparer.Ordinal))
            {
                var done = new HashSet<string>();
                foreach (var sex in species.Sexes)
                {
                    // Another sex only adds what the ones before may not wear.
                    var groups = Catalog.GetGroups(species, sex).Select(group => group with { Markings = group.Markings.Where(done.Add).ToList() }).ToList();
                    var hair = Catalog.GetHair(species, sex);
                    var beards = Catalog.GetBeards(species, sex);
                    var count = groups.Count == 0 ? 0 : groups.Max(group => (int) ((group.Markings.Count + group.Limit - 1L) / group.Limit));
                    covered += groups.Sum(group => group.Markings.Count);
                    for (var i = 0; i < count; i++)
                    {
                        var color = i;
                        var markings = groups
                            .SelectMany(group => group.Markings.Skip((int) Math.Min((long) i * group.Limit, int.MaxValue)).Take(group.Limit))
                            .Select(marking => SampleCharacters.MakeMarking(Catalog, marking, ref color))
                            .ToList();
                        var number = characters.Count;
                        var look = new CharacterLook(hair.Count > 0 ? hair[number % hair.Count] : HairStyles.DefaultHairStyle.Id,
                            SampleCharacters.MakeColor(number % 250),
                            beards.Count > 0 ? beards[number % beards.Count] : HairStyles.DefaultFacialHairStyle.Id,
                            SampleCharacters.MakeColor((number + 1) % 250),
                            SampleCharacters.MakeColor((number + 2) % 250),
                            HumanoidCharacterAppearance.DefaultWithSpecies(species.ID).SkinColor,
                            markings);
                        var profile = look.ApplyTo(new HumanoidCharacterProfile().WithSpecies(species.ID).WithSex(sex).WithHeight(species.MinHeight).WithWidth(species.MaxWidth));
                        characters.Add((species, sex, new NetUserId(Guid.NewGuid()), profile, Catalog.Describe(profile, true)));
                    }
                }
            }
        });
        Assert.That(covered, Is.GreaterThan(5000), "Hardly any marking is allowed any more.");

        var first = database.Open();
        foreach (var character in characters)
        {
            await first.InitPrefsAsync(character.User, character.Profile);
        }

        var second = database.Open();
        var loaded = new List<HumanoidCharacterProfile>();
        foreach (var character in characters)
        {
            var preferences = await second.GetPlayerPreferencesAsync(character.User);
            loaded.Add((HumanoidCharacterProfile) preferences!.Characters.Single().Value);
        }

        AssertNone(await Read(() =>
        {
            var faults = new List<string>();
            for (var i = 0; i < characters.Count; i++)
            {
                var (species, sex, _, _, text) = characters[i];
                var name = $"{species.ID}, {sex}, character {i}";
                var stored = Catalog.Describe(loaded[i], true);
                if (stored != text)
                    faults.Add($"{name} was saved as\n{text}and came back as\n{stored}");

                // The check before the character is played keeps every marking too, and all colours but those that follow the skin.
                var before = CharacterLook.Of(loaded[i]);
                var after = CharacterLook.Of(CharacterLook.Validate(loaded[i], species, sex));
                if (Head(after) != Head(before))
                    faults.Add($"{name}: {Head(before)} became {Head(after)}");

                var played = after.Markings.ToLookup(marking => marking.Id, marking => marking.Colors);
                foreach (var (id, colors) in before.Markings)
                {
                    var skin = Enumerable.Repeat(after.Skin.ToHexNoAlpha(), colors.Length);
                    if (!played[id].Any(now => now.SequenceEqual(colors) || now.Select(color => color.ToHexNoAlpha()).SequenceEqual(skin)))
                        faults.Add($"{name}: {id} {string.Join(' ', colors)} became {string.Join(" or ", played[id].Select(now => string.Join(' ', now)))}");
                }
            }

            return faults;
        }));
        await TestContext.Progress.WriteLineAsync($"{engine}: {characters.Count} characters, {covered} pairs of a species and a marking.");
    }

    [Test]
    public async Task EveryHairAndBeardOnEverySpeciesIsAllowed()
    {
        var covered = 0;
        var faults = await Read(() =>
        {
            var faults = new List<string>();
            foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>())
            {
                foreach (var sex in species.Sexes)
                {
                    var hair = Catalog.GetHair(species, sex);
                    var beards = Catalog.GetBeards(species, sex);
                    covered += hair.Count + beards.Count;
                    var look = CharacterLook.Of(HumanoidCharacterProfile.DefaultWithSpecies(species.ID));
                    for (var i = 0; i < Math.Max(hair.Count, beards.Count); i++)
                    {
                        var wanted = look with
                        {
                            Hair = i < hair.Count ? hair[i] : look.Hair,
                            HairColor = SampleCharacters.MakeColor(i % 250).WithAlpha(1f),
                            Beard = i < beards.Count ? beards[i] : look.Beard,
                            BeardColor = SampleCharacters.MakeColor((i + 1) % 250).WithAlpha(1f),
                        };
                        var played = CharacterLook.Of(CharacterLook.Validate(wanted.ApplyTo(new HumanoidCharacterProfile().WithSpecies(species.ID)), species, sex));
                        if (Head(played) != Head(wanted))
                            faults.Add($"{species.ID}, {sex}: {Head(wanted)} became {Head(played)}");
                    }
                }
            }

            return faults;
        });
        Assert.That(covered, Is.GreaterThan(10000), "Hardly any hair is allowed any more.");
        AssertNone(faults);
    }

    private static string Head(CharacterLook look)
    {
        return $"{look.Hair} {look.HairColor.ToHex()} {look.Beard} {look.BeardColor.ToHex()} {look.Eyes.ToHex()}";
    }

    private static void AssertNone(List<string> faults)
    {
        Assert.That(faults, Is.Empty, $"{faults.Count} faults, the first ones:\n{string.Join('\n', faults.Take(20))}");
    }

    internal static void AssertSame(Dictionary<string, string> now, Dictionary<string, string> before)
    {
        Assert.Multiple(() =>
        {
            Assert.That(now.Keys, Is.EquivalentTo(before.Keys));
            foreach (var (name, text) in before)
            {
                Assert.That(RecordedData.TrimLineEnds(now.GetValueOrDefault(name) ?? ""), Is.EqualTo(RecordedData.TrimLineEnds(text)), name);
            }
        });
    }

    [Test]
    public async Task SampleCharactersAreKept([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await CreateDatabase(engine);
        var characters = new List<HumanoidCharacterProfile>();
        var texts = new Dictionary<string, string>();
        await Server.WaitPost(() =>
        {
            characters = SampleCharacters.Make(SProtoMan, Catalog);
            texts = characters.ToDictionary(character => character.Name, character => Catalog.Describe(character, true));
        });

        // Every slot holds another character first, so that saving over an old one is covered as well.
        var db = database.Open();
        await db.InitPrefsAsync(User, characters[^1]);
        for (var i = 1; i < characters.Count; i++)
        {
            await db.SaveCharacterSlotAsync(User, characters[^(i + 1)], i);
        }

        for (var i = 0; i < characters.Count; i++)
        {
            await db.SaveCharacterSlotAsync(User, characters[i], i);
        }

        var loaded = await Load(database.Open());
        var after = await Read(() => loaded.ToDictionary(entry => entry.Key, entry => Catalog.Describe(entry.Value, true)));
        AssertSame(after, texts);
    }

    internal static (Dictionary<string, List<Dictionary<string, string?>>> Rows, Dictionary<string, (string Stored, string Played)> Looks) ReadOldCharacters()
    {
        var rows = JsonSerializer.Deserialize<Dictionary<string, List<Dictionary<string, string?>>>>(RecordedData.Read(OldRowsFile))!;
        var looks = new Dictionary<string, (string, string)>();
        foreach (var part in RecordedData.Read(OldLooksFile).Split(StoredTitle).Skip(1))
        {
            var texts = part.Split(PlayedTitle);
            looks.Add(texts[0][..texts[0].IndexOf('\n')], (texts[0][(texts[0].IndexOf('\n') + 1)..], texts[1][(texts[1].IndexOf('\n') + 1)..]));
        }

        return (rows, looks);
    }

    [Test]
    [Description("The rows were written on 2026-12-27, before the new body system. Never record them again: old databases stay as they are. Also covers what " + CharacterDatabase.PostgresVariable + " switches on.")]
    public async Task OldRowsLoadAsBefore([ValueSource(nameof(Engines))] string engine)
    {
        var (rows, looks) = ReadOldCharacters();
        await using var database = await CreateDatabase(engine);
        await database.Open().GetPlayerPreferencesAsync(User);
        await database.Insert(rows);
        var loaded = await Load(database.Open());
        AssertSame(await Read(() => loaded.ToDictionary(entry => entry.Key, entry => Catalog.Describe(entry.Value, true))), looks.ToDictionary(look => look.Key, look => look.Value.Stored));
        AssertSame(await Read(() => loaded.ToDictionary(entry => $"{entry.Key}, when played", entry => DescribePlayed(entry.Value))), looks.ToDictionary(look => $"{look.Key}, when played", look => look.Value.Played));
    }

    /// <summary>
    /// The looks of characters as they walk around, after the same steps that bring a player's character into a round.
    /// </summary>
    private async Task<Dictionary<string, string>> DescribeWorn(Dictionary<string, HumanoidCharacterProfile> characters)
    {
        return await Read(() =>
        {
            var map = _maps.CreateMap(out _);
            var result = characters.ToDictionary(entry => entry.Key, entry =>
            {
                var uid = _spawning.SpawnPlayerMob(new EntityCoordinates(map, 0, 0), null, MakePlayed(entry.Value), null);
                return Catalog.DescribeWorn(SEntMan, uid, GetWrongColors(entry.Value));
            });
            SEntMan.DeleteEntity(map);
            return result;
        });
    }

    [Test]
    [Description("The characters of the old rows look in a round as they did. The looks were written on 2026-12-27, before the new body system. Never record them again.")]
    public async Task OldCharactersAreWornAsBefore()
    {
        var (rows, _) = ReadOldCharacters();
        var looks = RecordedData.Read(OldWornLooksFile).Split(WornTitle).Skip(1).ToDictionary(text => text[..text.IndexOf('\n')], text => text[(text.IndexOf('\n') + 1)..]);
        await using var database = await CreateDatabase(CharacterDatabase.Sqlite);
        await database.Open().GetPlayerPreferencesAsync(User);
        await database.Insert(rows);
        AssertSame(await DescribeWorn(await Load(database.Open())), looks);
    }

    [Test]
    [Description("The columns of old rows are still written the same way, so the version before still finds its characters.")]
    public async Task OldColumnsAreStillWritten([ValueSource(nameof(Engines))] string engine)
    {
        var (rows, _) = ReadOldCharacters();
        await using var database = await CreateDatabase(engine);
        var db = database.Open();
        await db.GetPlayerPreferencesAsync(User);
        await database.Insert(rows);
        foreach (var (slot, character) in (await db.GetPlayerPreferencesAsync(User))!.Characters)
        {
            await db.SaveCharacterSlotAsync(User, character, slot);
        }

        var written = await database.ReadCharacterRows();
        // The list of all markings stays as it is, so another thread may read it.
        Assert.Multiple(() =>
        {
            foreach (var row in rows["profile"])
            {
                var name = row["char_name"]!;
                if (OddRows.Contains(name))
                    continue;

                foreach (var (column, value) in row)
                {
                    Assert.That(Compared(column, written[name][column]), Is.EqualTo(Compared(column, value)), $"{name}, {column}");
                }
            }
        });

        string? Compared(string column, string? value)
        {
            if (column == "markings")
                return Markings(value);

            // One engine stores more digits than the other. The game reads both as the same number.
            return float.TryParse(value, CultureInfo.InvariantCulture, out var number) ? number.ToString(CultureInfo.InvariantCulture) : value;
        }

        // Between the layers of the picture the order doesn't matter.
        string Markings(string? list)
        {
            return string.Join('\n',
                JsonSerializer.Deserialize<List<string>>(list!)!
                    .GroupBy(marking => _markings.Markings[marking.Split('@')[0]].BodyPart)
                    .OrderBy(layer => layer.Key)
                    .Select(layer => string.Join(' ', layer)));
        }
    }

    [Test]
    [Description("The server makes a new database by itself, set up through its own settings.")]
    public async Task AnEmptyDatabaseIsCreated([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await CreateDatabase(engine);
        await OverrideCVar(Side.Server, CCVars.DatabaseSnapshot, false);
        if (engine == CharacterDatabase.Postgres)
        {
            var connection = new NpgsqlConnectionStringBuilder(database.ConnectionString);
            // The first question to an empty PostgreSQL database is always logged as an error: the list of migrations isn't there yet.
            await OverrideCVar(Side.Server, RTCVars.FailureLogLevel, LogLevel.Fatal);
            await OverrideCVar(Side.Server, CCVars.DatabaseSynchronous, false);
            await OverrideCVar(Side.Server, CCVars.DatabaseEngine, "postgres");
            await OverrideCVar(Side.Server, CCVars.DatabasePgHost, connection.Host!);
            await OverrideCVar(Side.Server, CCVars.DatabasePgPort, connection.Port);
            await OverrideCVar(Side.Server, CCVars.DatabasePgDatabase, connection.Database!);
            await OverrideCVar(Side.Server, CCVars.DatabasePgUsername, connection.Username!);
            await OverrideCVar(Side.Server, CCVars.DatabasePgPassword, connection.Password ?? string.Empty);
        }

        var manager = new ServerDbManager();
        _dependencies.InjectDependencies(manager);
        manager.Init();
        try
        {
            Assert.That(await manager.GetPlayerPreferencesAsync(User, default), Is.Null);

            var character = default(HumanoidCharacterProfile)!;
            var text = string.Empty;
            await Server.WaitPost(() =>
            {
                character = SampleCharacters.Make(SProtoMan, Catalog)[0];
                text = Catalog.Describe(character, true);
            });
            await manager.InitPrefsAsync(User, character, default);
            var loaded = await manager.GetPlayerPreferencesAsync(User, default);
            Assert.That(await Read(() => Catalog.Describe((HumanoidCharacterProfile) loaded!.Characters.Single().Value, true)), Is.EqualTo(text));
        }
        finally
        {
            manager.Shutdown();
        }
    }

    private HumanoidCharacterProfile Import(string text)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        return _humanoids.FromStream(stream, ServerSession!);
    }

    [Test]
    public async Task ACharacterFileKeepsTheCharacter()
    {
        var characters = await Read(() => SampleCharacters.Make(SProtoMan, Catalog));
        // Reading a file includes the checks of a character that is played.
        AssertSame(await Read(() => characters.ToDictionary(character => character.Name, character => Catalog.Describe(Import(_humanoids.ToDataNode(character).ToString()), false, GetWrongColors(character)))),
            await Read(() => characters.ToDictionary(character => character.Name, DescribePlayed)));
    }

    [Test]
    [Description("The file was written on 2026-12-27, before the new body system. Never record it again.")]
    public async Task AnOldCharacterFileLoadsAsBefore()
    {
        Assert.That(await Read(() => Catalog.Describe(Import(RecordedData.Read(OldExportFile)), false)), Is.EqualTo(RecordedData.Read(OldExportLookFile)));
    }
}
