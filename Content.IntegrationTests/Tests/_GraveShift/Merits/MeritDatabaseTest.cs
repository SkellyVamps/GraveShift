// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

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

    [Test]
    [Description("A pass stored while there was one exam only is a command exam pass after the migration.")]
    public void StoredExamRowsBecomeCommandExamRows()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        var options = new DbContextOptionsBuilder<SqliteServerDbContext>()
            .UseSqlite(connection)
            .Options;
        using var context = new SqliteServerDbContext(options);

        // Opened after the context exists (it picks the SQLite library), and kept open: the database lives in it.
        connection.Open();
        var migrator = context.GetService<IMigrator>();

        // The last migration before there were several exams.
        migrator.Migrate("20261223013016_GraveShiftStandingDropMerits");

        // The rows are about the exam table alone, so no player rows are made for them.
        context.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");

        var passer = Guid.NewGuid();
        var failer = Guid.NewGuid();
        var when = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
        context.Database.ExecuteSqlInterpolated(
            $"INSERT INTO gs_exam (player_user_id, passed, passed_at, passed_note, last_failed_at, attempts) VALUES ({passer}, 1, {when}, '9/10', NULL, 2);");
        context.Database.ExecuteSqlInterpolated(
            $"INSERT INTO gs_exam (player_user_id, passed, passed_at, passed_note, last_failed_at, attempts) VALUES ({failer}, 0, NULL, NULL, {when}, 3);");

        migrator.Migrate();

        var rows = context.StandingExam.AsNoTracking().ToList();
        Assert.That(rows, Has.Count.EqualTo(2));
        var passed = rows.Single(row => row.PlayerUserId == passer);
        var failed = rows.Single(row => row.PlayerUserId == failer);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(passed.Exam, Is.EqualTo(MeritMath.ExamId));
            Assert.That((passed.Passed, passed.PassedNote, passed.Attempts), Is.EqualTo((true, "9/10", 2)));
            Assert.That(passed.PassedAt, Is.EqualTo(when));
            Assert.That(failed.Exam, Is.EqualTo(MeritMath.ExamId));
            Assert.That((failed.Passed, failed.Attempts), Is.EqualTo((false, 3)));
            Assert.That(failed.LastFailedAt, Is.EqualTo(when));
        }

        // Another exam gets a row of its own; a second row of the same exam is refused.
        context.StandingExam.Add(new StandingExam { PlayerUserId = passer, Exam = "Security", Attempts = 1 });
        Assert.That(() => context.SaveChanges(), Throws.Nothing);
        context.StandingExam.Add(new StandingExam { PlayerUserId = passer, Exam = MeritMath.ExamId, Attempts = 1 });
        Assert.That(() => context.SaveChanges(), Throws.InstanceOf<DbUpdateException>());
    }
}
