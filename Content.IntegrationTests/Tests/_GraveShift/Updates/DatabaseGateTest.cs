// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Diagnostics;
using System.IO;
using Content.Server._GraveShift.Database;
using Npgsql;

namespace Content.IntegrationTests.Tests._GraveShift.Updates;

/// <summary>
/// The checks before the database is changed, as far as they need no PostgreSQL. The others are in <see cref="DatabaseGatePostgresTest"/>.
/// </summary>
[TestOf(typeof(DatabaseGate))]
[Parallelizable(ParallelScope.All)]
public sealed class DatabaseGateTest
{
    private const string User = "secretuser";
    private const string Password = "secretword";

    private static readonly DatabaseGateTimes Short = new()
    {
        Wait = TimeSpan.FromSeconds(1),
        Interval = TimeSpan.FromMilliseconds(50),
    };

    private static string Connect(int port, string? password = Password, int timeout = 60)
    {
        return new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1",
            Port = port,
            Username = User,
            Password = password,
            Database = "game",
            Pooling = false,
            Timeout = timeout,
        }.ConnectionString;
    }

    [TestCase(false, "update/refused: unreachable\n")]
    [TestCase(true, "update/trial/refused: unreachable\n")]
    public async Task DatabaseThatIsAwayIsWaitedFor(bool trial, string expected)
    {
        using var folder = new UpdateFolder();
        if (trial)
            folder.Trial();
        var host = new FakeGateHost();
        var log = new GateLog();
        var gate = new DatabaseGate(log.Sawmill, folder.Marks, host, Short);
        await using var db = GateDatabase.Open(Connect(FakePostgres.FreePort()));

        var time = Stopwatch.StartNew();
        var error = Assert.ThrowsAsync<DatabaseRefusedException>(() => gate.Migrate(db));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(error!.Reason, Is.EqualTo(DatabaseGate.Unreachable));
            Assert.That(time.Elapsed, Is.GreaterThanOrEqualTo(Short.Wait));
            Assert.That(folder.Refusals, Is.EqualTo(new[] { expected }));
            Assert.That(host.Ends, Is.EqualTo(new[] { 1 }));
            Assert.That(host.Stop, Is.Null, "It still listens to Stop.");
            Assert.That(log.Text, Does.Contain("nothing answers at its address").And.Contain("was not changed"));
            Assert.That(log.Text, Does.Not.Contain(User).And.Not.Contain(Password));
        }
    }

    // Everything that can pass by itself.
    [TestCase("57P03", "starting or stopping")]
    [TestCase("53300", "too many connections")]
    [TestCase(FakePostgres.Silent, "does not answer in time")]
    public async Task DatabaseThatIsNotReadyIsWaitedFor(string answer, string text)
    {
        using var folder = new UpdateFolder();
        using var server = new FakePostgres(answer);
        var host = new FakeGateHost();
        var log = new GateLog();
        var gate = new DatabaseGate(log.Sawmill, folder.Marks, host, new DatabaseGateTimes { Interval = TimeSpan.FromMilliseconds(50), News = TimeSpan.FromMilliseconds(1) });
        // Not disposed: a connection that is still being made can't be closed. The real game ends here.
        var db = GateDatabase.Open(Connect(server.Port, timeout: answer == FakePostgres.Silent ? 1 : 60));

        // It goes on asking until Stop is pressed.
        var waiting = Task.Run(() => gate.Migrate(db));
        Assert.That(() => server.Connections, Is.GreaterThan(3).After(60000, 50));
        Assert.That(() => log.Text, Does.Contain("Still waiting").After(60000, 50));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(waiting.IsCompleted, Is.False);
            Assert.That(folder.Refusals, Is.Empty);
            Assert.That(log.Text, Does.Contain(text).And.Not.Contain(User).And.Not.Contain(Password));
        }

        host.Stop!();
        Assert.That(async () => await waiting.WaitAsync(TimeSpan.FromSeconds(60)), Throws.InstanceOf<OperationCanceledException>());
    }

    [TestCase("28P01", "refuses the user or the password")]
    [TestCase("28000", "refuses the user or the password")]
    [TestCase("3D000", "no database with the name")]
    [TestCase(FakePostgres.AsksForPassword, "password is missing")]
    public async Task WrongSettingsAreNotWaitedFor(string answer, string text)
    {
        using var folder = new UpdateFolder();
        using var server = new FakePostgres(answer);
        var host = new FakeGateHost();
        var log = new GateLog();
        // The normal times: if it waited, this would take ten minutes.
        var gate = new DatabaseGate(log.Sawmill, folder.Marks, host);
        await using var db = GateDatabase.Open(Connect(server.Port, answer == FakePostgres.AsksForPassword ? null : Password));

        var error = await Refused(gate.Migrate(db));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(error.Reason, Is.EqualTo(DatabaseGate.Unreachable));
            Assert.That(folder.Refusals, Is.EqualTo(new[] { "update/refused: unreachable\n" }));
            Assert.That(host.Ends, Is.EqualTo(new[] { 1 }));
            Assert.That(log.Text, Does.Contain(text).And.Contain("Waiting would not help").And.Not.Contain(User).And.Not.Contain(Password));
        }
    }

    private static async Task<DatabaseRefusedException> Refused(Task task)
    {
        try
        {
            await task.WaitAsync(TimeSpan.FromSeconds(60));
        }
        catch (DatabaseRefusedException e)
        {
            return e;
        }

        throw new AssertionException("The version was not refused.");
    }

    [Test]
    public async Task StopEndsTheWaiting()
    {
        using var folder = new UpdateFolder();
        var host = new FakeGateHost();
        var log = new GateLog();
        var gate = new DatabaseGate(log.Sawmill, folder.Marks, host);
        await using var db = GateDatabase.Open(Connect(FakePostgres.FreePort()));

        var waiting = Task.Run(() => gate.Migrate(db));
        Assert.That(() => log.Text, Does.Contain("Stop ends this").After(60000, 50));
        host.Stop!();

        Assert.That(async () => await waiting.WaitAsync(TimeSpan.FromSeconds(60)), Throws.InstanceOf<OperationCanceledException>());
        using (Assert.EnterMultipleScope())
        {
            Assert.That(host.Ends, Is.EqualTo(new[] { 0 }));
            Assert.That(folder.Refusals, Is.Empty, "Stop is no reason to stay off.");
        }
    }

    // Also while a connection is just being made.
    [Test]
    public async Task StopEndsTheWaitingForAnAnswer()
    {
        using var folder = new UpdateFolder();
        using var server = new FakePostgres(FakePostgres.Silent);
        var host = new FakeGateHost();
        var gate = new DatabaseGate(new GateLog().Sawmill, folder.Marks, host);
        // Not disposed: a connection that is still being made can't be closed. The real game ends here.
        var db = GateDatabase.Open(Connect(server.Port, timeout: 600));

        var waiting = Task.Run(() => gate.Migrate(db));
        Assert.That(() => server.Connections, Is.EqualTo(1).After(60000, 50));
        host.Stop!();

        Assert.That(async () => await waiting.WaitAsync(TimeSpan.FromSeconds(60)), Throws.InstanceOf<OperationCanceledException>());
        Assert.That(host.Ends, Is.EqualTo(new[] { 0 }));
    }

    [Test]
    public async Task WithoutTheStartScriptNothingWaits()
    {
        var host = new FakeGateHost();
        var log = new GateLog();
        var gate = new DatabaseGate(log.Sawmill, null, host);
        await using var db = GateDatabase.Open(Connect(FakePostgres.FreePort()));

        Assert.That(async () => await gate.Migrate(db).WaitAsync(TimeSpan.FromSeconds(60)), Throws.InstanceOf<NpgsqlException>());
        using (Assert.EnterMultipleScope())
        {
            Assert.That(gate.Waits, Is.False);
            Assert.That(host.Ends, Is.Empty);
            Assert.That(host.Stop, Is.Null);
            Assert.That(log.Text, Is.Empty);
        }
    }

    [Test]
    public void OtherDatabaseIsRefusedOnTrial()
    {
        using var folder = new UpdateFolder().Trial();
        var host = new FakeGateHost();
        var gate = new DatabaseGate(new GateLog().Sawmill, folder.Marks, host);

        Assert.That(() => gate.CheckIdentity(UpdateFolder.Sum), Throws.Nothing);
        Assert.That(host.Ends, Is.Empty);

        var error = Assert.Throws<DatabaseRefusedException>(() => gate.CheckIdentity(new string('b', 64)));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(error!.Reason, Is.EqualTo(DatabaseGate.OtherDatabase));
            Assert.That(folder.Refusals, Is.EqualTo(new[] { "update/trial/refused: other-database\n" }));
            Assert.That(host.Ends, Is.EqualTo(new[] { 1 }));
        }
    }

    // If it isn't known for which database the update was approved, it isn't the right one.
    [Test]
    public void UnknownDatabaseIsRefusedOnTrial()
    {
        using var folder = new UpdateFolder().Trial(database: "nonsense");
        var gate = new DatabaseGate(new GateLog().Sawmill, folder.Marks);
        Assert.That(() => gate.CheckIdentity(UpdateFolder.Sum), Throws.InstanceOf<DatabaseRefusedException>());
    }

    [Test]
    public void OtherDatabaseIsFineWithoutTrial()
    {
        var other = new string('b', 64);
        var host = new FakeGateHost();
        var log = new GateLog().Sawmill;
        using var never = new UpdateFolder();
        using var proven = new UpdateFolder().Trial();
        File.Delete(proven.At("update/trial/not-proven"));
        using var wentBack = new UpdateFolder().Trial(version: "graveshift-42");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => new DatabaseGate(log, null, host).CheckIdentity(other), Throws.Nothing);
            Assert.That(() => new DatabaseGate(log, never.Marks, host).CheckIdentity(other), Throws.Nothing);
            Assert.That(() => new DatabaseGate(log, proven.Marks, host).CheckIdentity(other), Throws.Nothing);
            Assert.That(() => new DatabaseGate(log, wentBack.Marks, host).CheckIdentity(other), Throws.Nothing);
            Assert.That(host.Ends, Is.Empty);
        }
    }

    [Test]
    public void NormalTimes()
    {
        // As agreed, and shorter than the 11 minutes after which the start script speaks up.
        Assert.That(new DatabaseGateTimes(), Is.EqualTo(new DatabaseGateTimes
        {
            Wait = TimeSpan.FromMinutes(10),
            Interval = TimeSpan.FromSeconds(5),
            News = TimeSpan.FromMinutes(1),
            MigrationLimit = TimeSpan.FromMinutes(60),
        }));
    }
}
