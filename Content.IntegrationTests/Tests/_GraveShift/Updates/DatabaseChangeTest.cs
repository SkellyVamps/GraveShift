// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.IO;
using System.Linq;
using Content.Goobstation.Common._GraveShift.Updates;
using Content.Goobstation.Server._GraveShift.Updates;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._GraveShift.Body;
using Content.Server._GraveShift.Database;
using Content.Server.Database;
using Content.Shared.CCVar;
using Content.Shared.Humanoid.Markings;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Robust.Shared.Configuration;
using Robust.Shared.Log;

namespace Content.IntegrationTests.Tests._GraveShift.Updates;

/// <summary>
/// What a release would do with the database.
/// </summary>
[TestOf(typeof(DatabaseChange))]
[Parallelizable(ParallelScope.All)]
public sealed class DatabaseChangeTest
{
    private static readonly string[] Names = ReleaseMaker.Steps.Select(step => step.Id).ToArray();

    private static DatabaseChange Compare(string[] applied, int release, int running, int? major = 16)
    {
        return DatabaseChange.Compare(new DatabaseSteps(applied, major), ReleaseMaker.Info(42, release), ReleaseMaker.Info(41, running));
    }

    [Test]
    public void Kinds()
    {
        var same = Compare(Names[..2], 2, 2);
        var more = Compare(Names[..2], 4, 2);
        var older = Compare(Names[..3], 2, 3);
        var withdrawn = Compare([.. Names[..2], DatabaseGate.WithdrawnSteps[0]], 2, 2);
        using (Assert.EnterMultipleScope())
        {
            Assert.That((same.Kind, same.CanInstall, same.NeedsCopy), Is.EqualTo((DatabaseChangeKind.None, true, false)));
            Assert.That((more.Kind, more.CanInstall, more.NeedsCopy), Is.EqualTo((DatabaseChangeKind.Steps, true, true)));
            Assert.That(more.Steps, Is.EqualTo(Names[2..]));
            Assert.That((older.Kind, older.CanInstall, older.NeedsCopy), Is.EqualTo((DatabaseChangeKind.Unknown, false, false)));
            Assert.That(older.Steps, Is.EqualTo(Names[2..3]));
            Assert.That(withdrawn.Kind, Is.EqualTo(DatabaseChangeKind.None), "The game accepts them too.");
        }
    }

    [Test]
    public void OtherContents()
    {
        var json = ReleaseMaker.Make(42, 3);
        json["migrations"]![0]!["checksum"] = "ffffffffffffffff";
        var release = ReleaseInfo.Read(ReleaseMaker.Bytes(json));
        var running = ReleaseMaker.Info(41, 3);

        var same = DatabaseChange.Compare(new DatabaseSteps(Names[..3], 16), release, running);
        Assert.That((same.Kind, same.CanInstall, same.NeedsCopy), Is.EqualTo((DatabaseChangeKind.OtherContents, true, true)));
        Assert.That(same.Changed, Is.EqualTo(Names[..1]));

        var more = DatabaseChange.Compare(new DatabaseSteps(Names[..2], 16), release, running);
        Assert.That(more.Kind, Is.EqualTo(DatabaseChangeKind.Steps));
        Assert.That(more.Changed, Is.EqualTo(Names[..1]));
    }

    [Test]
    public void NoProgramsForTheCopy()
    {
        Assert.That(Compare(Names[..2], 3, 2, major: 15).Kind, Is.EqualTo(DatabaseChangeKind.NoPrograms));
        Assert.That(Compare(Names[..2], 2, 2, major: 15).Kind, Is.EqualTo(DatabaseChangeKind.None), "No copy, no programs.");
    }

    // The steps in it have other names than those for PostgreSQL.
    [Test]
    public void Sqlite()
    {
        string[] applied = ["20200929113112_Init"];
        Assert.That(Compare(applied, 2, 2, major: null).Kind, Is.EqualTo(DatabaseChangeKind.None));
        Assert.That(Compare(applied, 3, 2, major: null).Kind, Is.EqualTo(DatabaseChangeKind.Sqlite));
        Assert.That(Compare(applied, 1, 2, major: null).Kind, Is.EqualTo(DatabaseChangeKind.Sqlite));
        Assert.That(Compare(applied, 3, 2, major: null).CanInstall, Is.False);
    }
}

/// <summary>
/// What the game reads from its database and its settings for an update.
/// </summary>
[TestOf(typeof(ServerDbManager))]
[Description("Also runs on PostgreSQL if " + CharacterDatabase.PostgresVariable + " holds a connection string. Without it nothing here covers PostgreSQL.")]
public sealed class DatabaseStepsTest : GameTest
{
    private const string Before = "Host=db.example;Port=5432;Database=game;Username=user;Password=secretword";

    [SidedDependency(Side.Server)] private readonly IConfigurationManager _cfg = default!;
    [SidedDependency(Side.Server)] private readonly ILogManager _log = default!;
    [SidedDependency(Side.Server)] private readonly MarkingManager _markings = default!;
    [SidedDependency(Side.Server)] private readonly IServerDbManager _manager = default!;

    [Test]
    public async Task StepsOfARealDatabase([ValueSource(typeof(CharacterDatabase), nameof(CharacterDatabase.Engines))] string engine)
    {
        await using var database = await CharacterDatabase.Create(engine, _cfg, _log, _markings);
        ServerDbBase db = default!;
        await Server.WaitPost(() => db = database.Open());
        var found = await db.GetDatabaseStepsAsync();
        await using var context = database.OpenContext();
        Assert.That(found.Steps, Is.EqualTo(context.Database.GetMigrations()));
        if (engine == CharacterDatabase.Sqlite)
        {
            Assert.That(found.PostgresMajor, Is.Null);
            return;
        }

        await using var connection = (NpgsqlConnection) await database.Connect();
        Assert.That(found.PostgresMajor, Is.EqualTo(connection.PostgreSqlVersion.Major));
    }

    // The database of the tests is made without steps, so there is no list of them.
    [Test]
    public async Task ManagerOfTheServer()
    {
        var found = await _manager.GetDatabaseStepsAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.Steps, Is.Empty);
            Assert.That(found.PostgresMajor, Is.Null);
            Assert.That(_manager.PostgresSettings, Is.Null);
            Assert.That(_manager.DatabaseIdentity, Is.EqualTo(DatabaseGate.Identity(_cfg)));
        }
    }

    [Test]
    public async Task Encryption()
    {
        await OverrideCVar(Side.Server, CCVars.DatabasePgUsername, "user");
        await OverrideCVar(Side.Server, CCVars.DatabasePgPassword, "secretword");
        var normal = PostgresSettings.Read(_cfg);
        Assert.That(normal.Encrypt(Before), Is.SameAs(Before), "Nothing changes unless somebody wants it.");
        Assert.That($"{normal}", Does.Not.Contain("secretword").And.Not.Contain("user"));

        await OverrideCVar(Side.Server, UpdateCVars.DatabaseSslRootCertificate, "root.crt");
        Assert.That(PostgresSettings.Read(_cfg).RootCertificate, Is.Null, "It would not be looked at.");

        await OverrideCVar(Side.Server, UpdateCVars.DatabaseSslMode, " Require ");
        var require = new NpgsqlConnectionStringBuilder(PostgresSettings.Read(_cfg).Encrypt(Before));
        Assert.That((require.SslMode, require.RootCertificate, require.Password), Is.EqualTo((SslMode.Require, (string?) null, "secretword")));

        await OverrideCVar(Side.Server, UpdateCVars.DatabaseSslMode, "verify-full");
        var full = new NpgsqlConnectionStringBuilder(PostgresSettings.Read(_cfg).Encrypt(Before));
        Assert.That((full.SslMode, full.RootCertificate), Is.EqualTo((SslMode.VerifyFull, Path.GetFullPath("root.crt"))));

        // A typing mistake must not end in a connection without encryption.
        await OverrideCVar(Side.Server, UpdateCVars.DatabaseSslMode, "requires");
        Assert.Throws<InvalidDataException>(() => PostgresSettings.Read(_cfg));
    }
}
