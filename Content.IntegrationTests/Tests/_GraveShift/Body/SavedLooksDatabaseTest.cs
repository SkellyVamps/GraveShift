// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Content.Goobstation.Server._GraveShift.Looks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Database;
using Content.Server.Administration;
using Content.Server.Database;
using Content.Shared._GraveShift.Humanoid;
using Content.Shared.Administration;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Configuration;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// The columns for official's form of looks: old databases get them and lose nothing, and the game writes them when it saves.
/// </summary>
[TestOf(typeof(SavedLooks))]
[Parallelizable(ParallelScope.Self)] // One after the other, so that they share a server.
[Description("Runs on SQLite, and also on PostgreSQL if " + CharacterDatabase.PostgresVariable + " holds a connection string. Without it nothing here covers PostgreSQL.")]
public sealed class SavedLooksDatabaseTest : GameTest
{
    private const string MigrationBefore = "GraveShiftCharacterVoice";
    private const string OrganColumn = "organ_markings";
    private const string CopyColumn = "old_looks";
    private const string UnusedColumn = "borg_name";

    private static IEnumerable<string> Engines => CharacterDatabase.Engines;

    [SidedDependency(Side.Server)] private readonly MarkingManager _markings = default!;
    [SidedDependency(Side.Server)] private readonly IConfigurationManager _cfg = default!;
    [SidedDependency(Side.Server)] private readonly ILogManager _log = default!;
    [SidedDependency(Side.Server)] private readonly IConsoleHost _console = default!;

    private MarkingCatalog Catalog => new(_markings);

    // The server's thread does the work, the asserts are on the thread of the test. See SavedCharacterTest.
    private async Task<T> Read<T>(Func<T> get)
    {
        var result = default(T)!;
        await Server.WaitPost(() => result = get());
        return result;
    }

    private LooksConverter MakeConverter() => new(SProtoMan, _markings);

    private static async Task<List<string>> ReadColumns(CharacterDatabase database)
    {
        await using var connection = await database.Connect();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM profile WHERE 1 = 0";
        await using var reader = await command.ExecuteReaderAsync();
        return Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToList();
    }

    private static void AssertSameRows(Dictionary<string, Dictionary<string, string?>> after, Dictionary<string, Dictionary<string, string?>> before)
    {
        Assert.Multiple(() =>
        {
            Assert.That(after.Keys, Is.EquivalentTo(before.Keys));
            foreach (var (name, row) in before)
            {
                foreach (var (column, value) in row)
                {
                    Assert.That(after[name][column], Is.EqualTo(value), $"{name}, {column}");
                }
            }
        });
    }

    [Test]
    [Description("A database of the version before, with characters, gets the columns when the server starts. Nothing else changes in it, also on the way back.")]
    public async Task ADatabaseOfTheVersionBeforeIsUpdated([ValueSource(nameof(Engines))] string engine)
    {
        var (rows, looks) = SavedCharacterTest.ReadOldCharacters();
        await using var database = await CharacterDatabase.Create(engine, _cfg, _log, _markings);
        await database.Migrate(MigrationBefore);
        Assert.That(await ReadColumns(database), Does.Not.Contain(OrganColumn).And.Not.Contain(CopyColumn));
        await database.Insert(rows);
        var before = await database.ReadCharacterRows();
        Assert.That(before, Has.Count.EqualTo(looks.Count));

        var loaded = await SavedCharacterTest.Load(database.Open());
        SavedCharacterTest.AssertSame(await Read(() => loaded.ToDictionary(entry => entry.Key, entry => Catalog.Describe(entry.Value, true))),
            looks.ToDictionary(look => look.Key, look => look.Value.Stored));
        var after = await database.ReadCharacterRows();
        AssertSameRows(after, before);
        Assert.That(after.Values.SelectMany(row => new[] { row[OrganColumn], row[CopyColumn] }), Is.All.Null);

        await database.Migrate(MigrationBefore);
        // SQLite makes the table anew on the way back, with the columns that the game knows. The game doesn't use this one.
        foreach (var row in before.Values)
        {
            row.Remove(UnusedColumn);
        }

        Assert.That((await ReadColumns(database)).Where(column => column != UnusedColumn), Is.EquivalentTo(before.Values.First().Keys));
        AssertSameRows(await database.ReadCharacterRows(), before);
    }

    [Test]
    public async Task AnEmptyDatabaseOfTheVersionBeforeIsUpdated([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await CharacterDatabase.Create(engine, _cfg, _log, _markings);
        await database.Migrate(MigrationBefore);
        var db = database.Open();
        Assert.That(await db.GetPlayerPreferencesAsync(SavedCharacterTest.User), Is.Null);
        Assert.That(await ReadColumns(database), Does.Contain(OrganColumn).And.Contain(CopyColumn));

        var character = await Read(() => SampleCharacters.Make(SProtoMan, Catalog)[0]);
        await db.InitPrefsAsync(SavedCharacterTest.User, character);
        Assert.That(await SavedCharacterTest.Load(database.Open()), Does.ContainKey(character.Name));
    }

    [Test]
    [Description("The game saves the new form. A new character has nothing to keep. If the version before saved over it, its columns are copied, once.")]
    public async Task SavingACharacterFillsTheNewColumn([ValueSource(nameof(Engines))] string engine)
    {
        var character = await Read(() => SampleCharacters.Make(SProtoMan, Catalog)[0]);
        await using var database = await CharacterDatabase.Create(engine, _cfg, _log, _markings);
        var db = database.Open();
        await db.InitPrefsAsync(SavedCharacterTest.User, character);
        await db.SaveCharacterSlotAsync(SavedCharacterTest.User, character, 0);
        var row = (await database.ReadCharacterRows())[character.Name];
        var first = LooksConverter.Flatten(character.Appearance.Markings)[0].MarkingId.Id;
        Assert.That(row[OrganColumn], Does.Contain(first));
        Assert.That(row[CopyColumn], Is.Null);

        await ForgetTheNewForm(database);
        await database.Open().SaveCharacterSlotAsync(SavedCharacterTest.User, character, 0);
        row = (await database.ReadCharacterRows())[character.Name];
        Assert.That(row[OrganColumn], Does.Contain(first));
        Assert.That(row[CopyColumn], Does.Contain(first));

        await database.Open().SaveCharacterSlotAsync(SavedCharacterTest.User, character.WithCharacterAppearance(character.Appearance.WithMarkings([])), 0);
        var after = (await database.ReadCharacterRows())[character.Name];
        Assert.That((after[OrganColumn], after[CopyColumn]), Is.EqualTo(("{}", row[CopyColumn])), "The copy of the old looks must stay.");
    }

    /// <summary>
    /// What the version before does when it saves: it empties the new column and writes the old ones.
    /// </summary>
    private static async Task ForgetTheNewForm(CharacterDatabase database, Action<Profile>? change = null)
    {
        await using var context = database.OpenContext();
        foreach (var profile in await context.Profile.ToListAsync())
        {
            profile.OrganMarkings = null;
            change?.Invoke(profile);
        }

        await context.SaveChangesAsync();
    }

    [Test]
    [Description("All old characters saved in the new form. The old values are copied once, and the version before still finds its characters.")]
    public async Task OldCharactersAreSavedInTheNewForm([ValueSource(nameof(Engines))] string engine)
    {
        var (rows, _) = SavedCharacterTest.ReadOldCharacters();
        await using var database = await CharacterDatabase.Create(engine, _cfg, _log, _markings);
        await database.Open().GetPlayerPreferencesAsync(SavedCharacterTest.User);
        await database.Insert(rows);
        var before = await database.ReadCharacterRows();
        Dictionary<string, List<string>> looks;
        await using (var context = database.OpenContext())
        {
            var profiles = await context.Profile.ToListAsync();
            looks = await Read(() => WriteAll(profiles));
            await context.SaveChangesAsync();
        }

        await using (var context = database.OpenContext())
        {
            var profiles = await context.Profile.ToListAsync();
            Assert.That(profiles, Has.Count.EqualTo(before.Count));
            Assert.Multiple(() =>
            {
                foreach (var profile in profiles)
                {
                    var row = before[profile.CharacterName];
                    var copy = SavedLooks.ReadCopy(profile)!;
                    Assert.That((copy.Species, copy.Sex, copy.HairName, copy.HairColor, copy.FacialHairName, copy.FacialHairColor, copy.EyeColor, copy.SkinColor),
                        Is.EqualTo((row["species"], row["sex"], row["hair_name"], row["hair_color"], row["facial_hair_name"], row["facial_hair_color"], row["eye_color"], row["skin_color"])),
                        profile.CharacterName);
                    var list = copy.Markings is { ValueKind: JsonValueKind.Array } markings ? markings.EnumerateArray().Select(marking => marking.ToString()).ToList() : null;
                    Assert.That(list, Is.EqualTo(row["markings"] is { } text ? JsonSerializer.Deserialize<List<string>>(text) : null), profile.CharacterName);
                }
            });

            // Read from the new column now, and saved again. The copy stays the first one.
            var copies = profiles.ToDictionary(profile => profile.CharacterName, profile => profile.OldLooks!.RootElement.GetRawText());
            var again = await Read(() => WriteAll(profiles));
            Assert.That(again.OrderBy(entry => entry.Key), Is.EqualTo(looks.OrderBy(entry => entry.Key)));
            Assert.That(profiles.ToDictionary(profile => profile.CharacterName, profile => profile.OldLooks!.RootElement.GetRawText()), Is.EqualTo(copies));
            await context.SaveChangesAsync();
        }

        // The list of markings is written as it was, also its order, without what can't be read or placed.
        var after = await database.ReadCharacterRows();
        Assert.Multiple(() =>
        {
            foreach (var (name, row) in before)
            {
                if (name is not ("unknown marking" or "broken markings") && row["markings"] is { } list)
                    Assert.That(after[name]["markings"], Is.EqualTo(list), name);
            }
        });

        // Read from the old columns alone, as the version before does.
        await ForgetTheNewForm(database);
        var loaded = await SavedCharacterTest.Load(database.Open());
        var shown = await Read(() =>
        {
            return loaded.ToDictionary(entry => entry.Key, entry => Describe(entry.Value.Appearance));
        });
        Assert.That(shown.OrderBy(entry => entry.Key), Is.EqualTo(looks.OrderBy(entry => entry.Key)));

        Dictionary<string, List<string>> WriteAll(List<Profile> profiles)
        {
            var converter = MakeConverter();
            return profiles.ToDictionary(profile => profile.CharacterName,
                profile =>
                {
                    var read = SavedLooks.Read(profile, converter, []);
                    SavedLooks.Write(profile, read, converter);
                    return Describe(read);
                });
        }

        static List<string> Describe(HumanoidCharacterAppearance looks)
        {
            return [looks.EyeColor.ToHex(), looks.SkinColor.ToHex(), ..LooksConverter.Flatten(looks.Markings).Select(LooksConverter.ToText)];
        }
    }

    [Test]
    [Description("This version, back to the one before, and this one again: what was chosen in between is copied too, and the untouched values stay.")]
    public async Task ASecondWayForwardMakesASecondCopy([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await CharacterDatabase.Create(engine, _cfg, _log, _markings);
        var character = await Read(() => SampleCharacters.Make(SProtoMan, Catalog).Single(sample => sample.Name == "beard in another colour"));
        var look = await Read(() => CharacterLook.Of(character));
        await database.Open().InitPrefsAsync(SavedCharacterTest.User, character);
        await ForgetTheNewForm(database);
        var first = await SaveInTheNewForm();
        Assert.That((first.HairName, first.HairColor, first.Earlier), Is.EqualTo((look.Hair, look.HairColor.ToHex(), (JsonElement?) null)));

        // Without a save in between nothing is copied again.
        Assert.That((await SaveInTheNewForm()).Earlier, Is.Null);

        await ForgetTheNewForm(database, profile => (profile.HairName, profile.HairColor) = ("HumanHairLongovereye", Color.Blue.ToHex()));
        var second = await SaveInTheNewForm();
        Assert.That((second.HairName, second.HairColor), Is.EqualTo(("HumanHairLongovereye", Color.Blue.ToHex())));
        var earlier = second.Earlier!.Value.Deserialize<SavedLooks.OldColumns>()!;
        Assert.That((earlier.HairName, earlier.HairColor, earlier.FacialHairColor, earlier.Earlier?.ValueKind is null or JsonValueKind.Null),
            Is.EqualTo((first.HairName, first.HairColor, first.FacialHairColor, true)));
        Assert.That((await SaveInTheNewForm()).HairColor, Is.EqualTo(Color.Blue.ToHex()));

        async Task<SavedLooks.OldColumns> SaveInTheNewForm()
        {
            await using var context = database.OpenContext();
            var profile = await context.Profile.SingleAsync();
            await Read(() =>
            {
                var converter = MakeConverter();
                SavedLooks.Write(profile, SavedLooks.Read(profile, converter, []), converter);
                return true;
            });
            await context.SaveChangesAsync();
            await using var again = database.OpenContext();
            return SavedLooks.ReadCopy(await again.Profile.SingleAsync())!;
        }
    }

    [Test]
    [Description("The command reads the characters in parts. None is left out or comes twice, also with numbers missing.")]
    public async Task AllCharactersAreReadInParts([ValueSource(nameof(Engines))] string engine)
    {
        var (rows, looks) = SavedCharacterTest.ReadOldCharacters();
        await using var database = await CharacterDatabase.Create(engine, _cfg, _log, _markings);
        var db = database.Open();
        await db.GetPlayerPreferencesAsync(SavedCharacterTest.User);
        await database.Insert(rows);
        var before = await database.ReadCharacterRows();
        var names = new List<string>();
        var last = 0;
        while (await db.GetCharactersAsync(last, 10) is { Count: > 0 } part)
        {
            Assert.That(part, Has.Count.LessThanOrEqualTo(10));
            Assert.That(part.Select(character => character.Preference.UserId), Is.All.EqualTo(SavedCharacterTest.User.UserId));
            names.AddRange(part.Select(character => character.CharacterName));
            last = part[^1].Id;
        }

        Assert.That(names, Is.Unique.And.EquivalentTo(looks.Keys));
        AssertSameRows(await database.ReadCharacterRows(), before);
    }

    [Test]
    [Description("Only for characters that are still in the old form. The ones that were saved since are counted.")]
    public async Task TheCommandListsDifferencesAndChangesNothing()
    {
        var (rows, looks) = SavedCharacterTest.ReadOldCharacters();
        await using var database = await CharacterDatabase.Create(CharacterDatabase.Sqlite, _cfg, _log, _markings);
        var db = database.Open();
        await db.GetPlayerPreferencesAsync(SavedCharacterTest.User);
        await database.Insert(rows);
        const string name = "unknown marking";
        const string saved = "broken markings";
        var characters = (await db.GetPlayerPreferencesAsync(SavedCharacterTest.User))!.Characters;
        var (slot, character) = characters.Single(entry => ((HumanoidCharacterProfile) entry.Value).Name == saved);
        await db.SaveCharacterSlotAsync(SavedCharacterTest.User, character, slot);
        var before = await database.ReadCharacterRows();

        // The command of the server, but with this database.
        var manager = DispatchProxy.Create<IServerDbManager, OneDatabase>();
        ((OneDatabase) manager).Database = db;
        var shell = new RecordingShell(_console);
        await Server.WaitPost(() =>
        {
            Assert.That(_console.AvailableCommands, Does.ContainKey("checksavedlooks"));
            var command = new CheckSavedLooksCommand();
            Server.InstanceDependencyCollection.InjectDependencies(command);
            var field = typeof(CheckSavedLooksCommand).GetFields(BindingFlags.Instance | BindingFlags.NonPublic).Single(field => field.FieldType == typeof(IServerDbManager));
            field.SetValue(command, manager);
            command.Execute(shell, "checksavedlooks", []);
        });
        for (var i = 0; i < 100 && shell.Lines.Count(line => line.Contains("Nothing was changed")) == 0 && shell.Errors.Count == 0; i++)
        {
            await RunTicksSync(5);
        }

        var lines = shell.Lines.ToList();
        var title = lines.FindIndex(line => line.Contains(name));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shell.Errors, Is.Empty);
            Assert.That(title, Is.GreaterThanOrEqualTo(0));
            Assert.That(lines[title], Does.Contain(SavedCharacterTest.User.UserId.ToString()));
            Assert.That(lines[title + 1], Does.Contain("There is no such marking").And.Contain("MarkingFromAnotherServer"));
            Assert.That(lines.Any(line => line.Contains(saved)), Is.False);
            Assert.That(lines[^1], Does.StartWith($"{looks.Count} characters checked"));
        }

        AssertSameRows(await database.ReadCharacterRows(), before);
    }

    /// <summary>
    /// A manager that can do nothing but read the characters of one database.
    /// </summary>
    [Robust.Shared.Analyzers.Virtual]
    public class OneDatabase : DispatchProxy
    {
        public ServerDbBase Database = default!;

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method?.Name != nameof(IServerDbManager.GetCharactersAsync))
                throw new NotSupportedException(method?.Name);

            return Database.GetCharactersAsync((int) args![0]!, (int) args[1]!);
        }
    }

    [Test]
    public void OnlyHostsMayUseTheCommand()
    {
        Assert.That(typeof(CheckSavedLooksCommand).GetCustomAttributes<AdminCommandAttribute>().Single().Flags, Is.EqualTo(AdminFlags.Host));
    }

    private sealed class RecordingShell(IConsoleHost host) : IConsoleShell
    {
        public readonly List<string> Lines = new();
        public readonly List<string> Errors = new();

        public IConsoleHost ConsoleHost => host;
        public bool IsLocal => true;
        public bool IsServer => true;
        public ICommonSession? Player => null;

        public void ExecuteCommand(string command) => host.ExecuteCommand(null, command);
        public void RemoteExecuteCommand(string command) { }
        public void WriteLine(string text) => Lines.Add(text);
        public void WriteLine(FormattedMessage message) => Lines.Add(message.ToString());
        public void WriteError(string text) => Errors.Add(text);
        public void Clear() { }
    }
}
