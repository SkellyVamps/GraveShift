// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Reflection;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Server.Database;
using Microsoft.Data.Sqlite;

namespace Content.IntegrationTests.Pair;

// GraveShift: what a pair must forget about the service record before another test gets it.
public sealed partial class TestPair
{
    private static readonly string[] StandingTables =
    {
        "gs_standing_change",
        "gs_standing",
        "gs_job_rounds",
        "gs_exam",
    };

    /// <summary>
    /// Empties the service record of this pair: the database lives as long as the server does, open exam
    /// attempts are kept across round restarts on purpose, and so is the copy of the admin log that tests read.
    /// Everything else is forgotten by the round restart.
    /// Runs while no player is connected, so that the next one loads an empty record.
    /// </summary>
    private async Task ClearStanding()
    {
        await Server.WaitPost(() =>
        {
            var manager = Server.ResolveDependency<IServerDbManager>();
            var field = manager.GetType().GetField("_sqliteInMemoryConnection", BindingFlags.Instance | BindingFlags.NonPublic);
            if (field?.GetValue(manager) is not SqliteConnection connection)
                throw new InvalidOperationException("The test server has no in-memory database, so its service record cannot be emptied.");

            foreach (var table in StandingTables)
            {
                using var command = connection.CreateCommand();
                command.CommandText = $"DELETE FROM {table};";
                command.ExecuteNonQuery();
            }

            Server.System<MeritExamSystem>().ForgetAttemptsForTest();
            Server.System<MeritSystem>().ForgetLogForTest();
        });
    }
}
