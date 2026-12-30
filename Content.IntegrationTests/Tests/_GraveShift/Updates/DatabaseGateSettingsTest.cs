// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using Content.Goobstation.Common._GraveShift.Updates;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Database;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;

namespace Content.IntegrationTests.Tests._GraveShift.Updates;

[TestOf(typeof(DatabaseGate))]
public sealed class DatabaseGateSettingsTest : GameTest
{
    [Test]
    public async Task ChecksumNamesTheDatabase()
    {
        var cfg = Server.ResolveDependency<IConfigurationManager>();
        var sqlite = DatabaseGate.Identity(cfg);

        await OverrideCVar(Side.Server, CCVars.DatabaseEngine, "postgres");
        await OverrideCVar(Side.Server, CCVars.DatabasePgHost, "db.example");
        await OverrideCVar(Side.Server, CCVars.DatabasePgPort, 5432);
        await OverrideCVar(Side.Server, CCVars.DatabasePgDatabase, "game");
        var normal = DatabaseGate.Identity(cfg);
        // Fixed: the version from before writes it, the new one compares it.
        Assert.That(normal, Is.EqualTo("f681861f0ac0ced1e1a799bad5c8325de32700c6404d215a127f59af5bb3981e"));
        Assert.That(sqlite, Does.Match("^[0-9a-f]{64}$").And.Not.EqualTo(normal));

        await OverrideCVar(Side.Server, CCVars.DatabasePgUsername, "somebody");
        await OverrideCVar(Side.Server, CCVars.DatabasePgPassword, "something");
        await OverrideCVar(Side.Server, CCVars.DatabaseEngine, "Postgres");
        await OverrideCVar(Side.Server, CCVars.DatabasePgHost, "DB.example");
        Assert.That(DatabaseGate.Identity(cfg), Is.EqualTo(normal), "It is still the same database.");

        await OverrideCVar(Side.Server, CCVars.DatabasePgPort, 5433);
        Assert.That(DatabaseGate.Identity(cfg), Is.Not.EqualTo(normal));
        await OverrideCVar(Side.Server, CCVars.DatabasePgPort, 5432);
        await OverrideCVar(Side.Server, CCVars.DatabasePgDatabase, "Game");
        Assert.That(DatabaseGate.Identity(cfg), Is.Not.EqualTo(normal));
        await OverrideCVar(Side.Server, CCVars.DatabasePgDatabase, "game");
        await OverrideCVar(Side.Server, CCVars.DatabasePgHost, "other.example");
        Assert.That(DatabaseGate.Identity(cfg), Is.Not.EqualTo(normal));
    }

    [Test]
    public void NewerDatabaseIsRefusedByDefault()
    {
        Assert.That(Server.ResolveDependency<IConfigurationManager>().GetCVar(UpdateCVars.AllowNewerDatabase), Is.False);
    }

    // This test was not started by start.sh, like a developer's server.
    [Test]
    public void NoMarksWithoutTheStartScript()
    {
        Assert.That(UpdateMarks.FromEnvironment(), Is.Null);
    }
}
