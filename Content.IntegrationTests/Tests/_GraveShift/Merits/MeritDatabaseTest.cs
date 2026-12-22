// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Database;
using Microsoft.EntityFrameworkCore;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

/// <summary>
/// The Sqlite migrations are checked by ServerDbSqliteTests. Nothing checked the Postgres snapshot against
/// the model, and a mismatch stops a Postgres server from starting.
/// </summary>
[TestFixture]
public sealed class MeritDatabaseTest
{
    [Test]
    [Description("The Postgres model snapshot matches the model, so the newest Postgres migration is complete.")]
    public void PostgresSnapshotMatchesModel()
    {
        // The same options the design-time factory uses. Comparing model and snapshot opens no connection.
        var options = new DbContextOptionsBuilder<PostgresServerDbContext>()
            .UseNpgsql("Server=localhost")
            .Options;

        using var context = new PostgresServerDbContext(options);

        Assert.That(context.Database.HasPendingModelChanges(), Is.False,
            "The Postgres model has changes that no migration covers. Add a migration for both database engines.");
    }
}
