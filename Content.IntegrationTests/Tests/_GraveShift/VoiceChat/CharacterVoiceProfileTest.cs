// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Database;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Robust.Shared.Configuration;
using Robust.Shared.IoC;
using Robust.Shared.Log;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The voice in saved characters and in character files, and characters from before there was one.
/// </summary>
[TestOf(typeof(HumanoidCharacterProfile))]
public sealed class CharacterVoiceProfileTest : GameTest
{
    private static readonly VoiceProfile Voice = new(-2.5f, 1.5f, -0.3f, 0.2f, 0.1f, 0.6f, 0.4f);

    [SidedDependency(Side.Server)] private SharedHumanoidAppearanceSystem _humanoids = default!;
    [SidedDependency(Side.Server)] private IDependencyCollection _dependencies = default!;

    [Test]
    public async Task ANewCharacterHasTheTouchOfTheirSpecies()
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var profile in new[]
                     {
                         HumanoidCharacterProfile.DefaultWithSpecies("Reptilian"),
                         HumanoidCharacterProfile.Random(),
                         HumanoidCharacterProfile.RandomWithSpecies("Moth"),
                     })
            {
                Assert.That((profile.CharacterVoice, profile.SpeciesVoiceEffect), Is.EqualTo((default(VoiceProfile), true)));
            }
        });
    }

    [Test]
    public async Task TheVoiceIsPartOfTheCharacter()
    {
        await Server.WaitAssertion(() =>
        {
            var plain = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            var voiced = plain.WithCharacterVoice(Voice);
            Assert.That(voiced.MemberwiseEquals(plain), Is.False);
            Assert.That(plain.WithSpeciesVoiceEffect(false).MemberwiseEquals(plain), Is.False);

            // Other changes leave it alone.
            var renamed = new HumanoidCharacterProfile(voiced).WithName("Somebody Else").WithSpeciesVoiceEffect(false).WithAge(40);
            Assert.That((renamed.CharacterVoice, renamed.SpeciesVoiceEffect), Is.EqualTo((Voice, false)));
        });
    }

    [Test]
    public async Task InvalidNumbersAreMadeValid()
    {
        await OverrideCVar(Side.Server, CharacterVoiceCVars.MaxPitch, 2f);
        await Server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            Assert.That(Valid(new VoiceProfile(-3f, -9f, 5f, 5f, float.PositiveInfinity, float.NaN, -1f)),
                Is.EqualTo(new VoiceProfile(-3f, -9f, 5f, 5f, float.PositiveInfinity, float.NaN, -1f).Clamped(2f, VoiceProfile.MaxFormant)));
            Assert.That(Valid(new VoiceProfile(-3f, 1f)).Pitch, Is.EqualTo(-2f));
            Assert.That(Valid(new VoiceProfile(1f, 1f)), Is.EqualTo(new VoiceProfile(1f, 1f)));

            VoiceProfile Valid(VoiceProfile voice)
            {
                var changed = profile.WithCharacterVoice(voice);
                changed.EnsureValid(ServerSession!, _dependencies);
                return changed.CharacterVoice;
            }
        });
    }

    [Test]
    public async Task AFileKeepsTheVoice()
    {
        await Server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCharacterVoice(Voice);
            var text = _humanoids.ToDataNode(profile).ToString();
            var back = Read(text);
            Assert.That((back.CharacterVoice, back.SpeciesVoiceEffect), Is.EqualTo((Voice, true)));

            // Numbers that no slider allows.
            var pitch = new Regex(@"pitch: \S+").Replace(text, "pitch: 500");
            Assert.That(pitch, Is.Not.EqualTo(text));
            Assert.That(Read(pitch).CharacterVoice.Pitch, Is.EqualTo(VoiceProfile.MaxPitch));

            // A file from before characters had voices: the player's real one, as for characters saved here back then.
            var old = new Regex(@"^  (characterVoice|speciesVoiceEffect):.*\n(    .*\n)*", RegexOptions.Multiline).Replace(text, string.Empty);
            Assert.That(old, Does.Not.Contain("pitch").And.Not.Contain("speciesVoiceEffect"));
            var oldProfile = Read(old);
            Assert.That((oldProfile.CharacterVoice, oldProfile.SpeciesVoiceEffect), Is.EqualTo((default(VoiceProfile), false)));
        });

        HumanoidCharacterProfile Read(string text)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
            return _humanoids.FromStream(stream, ServerSession!);
        }
    }

    [Test]
    public async Task TheDatabaseKeepsTheVoice()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var db = GetDb(connection);
        var user = new NetUserId(Guid.NewGuid());
        var profile = default(HumanoidCharacterProfile)!;
        await Server.WaitPost(() => profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithCharacterVoice(Voice));
        await db.InitPrefsAsync(user, profile);
        Assert.That(await Load(), Is.EqualTo((Voice, true)));

        await db.SaveCharacterSlotAsync(user, profile.WithCharacterVoice(default).WithSpeciesVoiceEffect(false), 0);
        Assert.That(await Load(), Is.EqualTo((default(VoiceProfile), false)));

        async Task<(VoiceProfile, bool)> Load()
        {
            var preferences = await db.GetPlayerPreferencesAsync(user, default);
            var loaded = (HumanoidCharacterProfile) preferences!.Characters.Single().Value;
            return (loaded.CharacterVoice, loaded.SpeciesVoiceEffect);
        }
    }

    [Test]
    public void AnOldCharacterKeepsTheirRealVoice()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        var options = new DbContextOptionsBuilder<SqliteServerDbContext>().UseSqlite(connection).Options;
        using var context = new SqliteServerDbContext(options);

        // Opened after the context exists (it picks the SQLite library), and kept open: the database lives in it.
        connection.Open();
        var migrator = context.GetService<IMigrator>();
        migrator.Migrate("20261224100000_GraveShiftStandingExams");
        var before = Columns(connection);
        Assert.That(before.Select(column => column.Name), Has.None.StartsWith("voice_"));

        // Whatever a row of that time must have, without knowing its columns.
        context.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");
        var needed = before.Where(column => column.Needed).ToList();
        using (var insert = connection.CreateCommand())
        {
            insert.CommandText = $"INSERT INTO profile ({string.Join(", ", needed.Select(column => column.Name))}) " +
                                 $"VALUES ({string.Join(", ", needed.Select(column => column.Type == "TEXT" ? "'x'" : "1"))});";
            Assert.That(insert.ExecuteNonQuery(), Is.EqualTo(1));
        }

        migrator.Migrate();

        using var read = connection.CreateCommand();
        read.CommandText = "SELECT voice_pitch, voice_formant, voice_brightness, voice_roughness, voice_breathiness, voice_nasality, " +
                           "voice_tremble, voice_species_effect FROM profile;";
        using var row = read.ExecuteReader();
        Assert.That(row.Read(), Is.True);
        for (var i = 0; i < row.FieldCount; i++)
        {
            Assert.That(row.GetDouble(i), Is.Zero, row.GetName(i));
        }
    }

    private static List<(string Name, string Type, bool Needed)> Columns(SqliteConnection connection)
    {
        var columns = new List<(string, string, bool)>();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA table_info(profile);";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            columns.Add((reader.GetString(1), reader.GetString(2), reader.GetInt32(3) == 1 && reader.IsDBNull(4)));
        }

        return columns;
    }

    private ServerDbSqlite GetDb(SqliteConnection connection)
    {
        var options = new DbContextOptionsBuilder<SqliteServerDbContext>().UseSqlite(connection).Options;
        return new ServerDbSqlite(() => options,
            true,
            Server.ResolveDependency<IConfigurationManager>(),
            true,
            Server.ResolveDependency<ILogManager>().GetSawmill("db.ops"),
            false,
            Server.ResolveDependency<Content.Shared.Humanoid.Markings.MarkingManager>());
    }
}
