// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using Content.IntegrationTests.Tests._GraveShift.Body;
using Content.Server._GraveShift.Database;
using Content.Server.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Content.IntegrationTests.Tests._GraveShift.Updates;

/// <summary>
/// The checks before the database is changed, on a real PostgreSQL with all real steps.
/// </summary>
[TestOf(typeof(DatabaseGate))]
[Description("Needs PostgreSQL: " + CharacterDatabase.PostgresVariable + " with a connection string. Without it these tests are left out.")]
[FixtureLifeCycle(LifeCycle.InstancePerTestCase)] // Each test has a database of its own.
public sealed class DatabaseGatePostgresTest
{
    private const string Newer = "29990101000000_FromTheFuture";

    private GateDatabase _database = default!;
    private UpdateFolder _folder = default!;
    private FakeGateHost _host = default!;
    private GateLog _log = default!;

    [OneTimeSetUp]
    public static void NeedsPostgres()
    {
        if (GateDatabase.Server == null)
            Assert.Ignore($"{CharacterDatabase.PostgresVariable} is not set.");
    }

    [SetUp]
    public async Task SetUp()
    {
        _database = new GateDatabase();
        _folder = new UpdateFolder();
        _host = new FakeGateHost();
        _log = new GateLog();
        await _database.Create();
    }

    [TearDown]
    public async Task TearDown()
    {
        _folder.Dispose();
        await _database.DisposeAsync();
    }

    private DatabaseGate Gate(bool script = true, DatabaseGateTimes? times = null, bool allowNewer = false)
    {
        return new DatabaseGate(_log.Sawmill, script ? _folder.Marks : null, _host, times, allowNewer);
    }

    private async Task<string[]> Steps()
    {
        await using var db = _database.Open();
        return db.Database.GetMigrations().ToArray();
    }

    /// <summary>
    /// The database of a version that had fewer steps.
    /// </summary>
    private async Task MakeOlder(int missing)
    {
        var steps = await Steps();
        await using var db = _database.Open();
        await db.GetService<IMigrator>().MigrateAsync(steps[^(missing + 1)]);
    }

    private Task AddStep(string name)
    {
        return _database.Run($"""INSERT INTO "__EFMigrationsHistory" VALUES ('{name}', '10.0.0')""");
    }

    private async Task Refused(DatabaseGate gate, string reason, string file)
    {
        var before = await _database.State();
        await using var db = _database.Open();
        var error = Assert.ThrowsAsync<DatabaseRefusedException>(() => gate.Migrate(db));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(error!.Reason, Is.EqualTo(reason));
            Assert.That(await _database.State(), Is.EqualTo(before), "The database was changed.");
            Assert.That(_folder.Refusals, Is.EqualTo(file == "" ? [] : new[] { $"{file}: {reason}\n" }));
            Assert.That(_host.Ends, Is.EqualTo(new[] { 1 }));
            Assert.That(File.Exists(_folder.At("update/trial/migrating")), Is.False);
        }
    }

    private async Task Migrates(DatabaseGate gate)
    {
        await using (var db = _database.Open())
        {
            await gate.Migrate(db);
        }

        await using var after = _database.Open();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await after.Database.GetPendingMigrationsAsync(), Is.Empty);
            Assert.That(await after.Player.CountAsync(), Is.Zero);
            Assert.That(_folder.Refusals, Is.Empty);
            Assert.That(_host.Ends, Is.Empty);
            Assert.That(_host.Stop, Is.Null);
        }
    }

    [Test]
    public async Task NormalStart([Values] bool script)
    {
        await Migrates(Gate(script));
        await Migrates(Gate(script));
        Assert.That(File.Exists(_folder.At("update/trial")), Is.False);
    }

    // A new server makes its database by itself, as before.
    [Test]
    public async Task DatabaseIsMadeWithoutTheStartScript()
    {
        await _database.DisposeAsync();
        Assert.That(await _database.Exists(), Is.False);
        await Migrates(Gate(false));
    }

    // Under the start script an empty new database would hide that the name is wrong.
    [Test]
    public async Task DatabaseIsNotMadeWithTheStartScript()
    {
        await _database.DisposeAsync();
        await using var db = _database.Open();
        var error = Assert.ThrowsAsync<DatabaseRefusedException>(() => Gate().Migrate(db));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(error!.Reason, Is.EqualTo(DatabaseGate.Unreachable));
            Assert.That(await _database.Exists(), Is.False);
            Assert.That(_folder.Refusals, Is.EqualTo(new[] { "update/refused: unreachable\n" }));
        }
    }

    [Test]
    public async Task UserWithoutRightsIsNotWaitedFor()
    {
        await using var db = GateDatabase.Open(new NpgsqlConnectionStringBuilder(_database.ConnectionString) { Username = "graveshift_nobody" }.ConnectionString);
        var error = Assert.ThrowsAsync<DatabaseRefusedException>(() => Gate().Migrate(db));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(error!.Reason, Is.EqualTo(DatabaseGate.Unreachable));
            Assert.That(_log.Text, Does.Contain("Waiting would not help").And.Not.Contain("graveshift_nobody"));
        }
    }

    [Test]
    public async Task DatabaseThatComesBackIsUsed()
    {
        var port = FakePostgres.FreePort();
        var there = _database.Connection();
        var here = _database.Connection();
        here.Host = "127.0.0.1";
        here.Port = port;
        await using var db = GateDatabase.Open(here.ConnectionString);

        var start = Task.Run(() => Gate(times: new DatabaseGateTimes { Interval = TimeSpan.FromMilliseconds(100) }).Migrate(db));
        Assert.That(() => _log.Text, Does.Contain("nothing answers").After(60000, 50));
        Assert.That(start.IsCompleted, Is.False);

        using var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        var forward = Forward(listener, there.Host!, there.Port);
        await start.WaitAsync(TimeSpan.FromMinutes(2));

        await using var after = _database.Open();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await after.Database.GetPendingMigrationsAsync(), Is.Empty);
            Assert.That(_log.Text, Does.Contain("can be reached again"));
            Assert.That(_folder.Refusals, Is.Empty);
            Assert.That(_host.Ends, Is.Empty);
        }

        listener.Stop();
        await forward;
    }

    private static async Task Forward(TcpListener listener, string host, int port)
    {
        try
        {
            while (true)
            {
                var client = await listener.AcceptTcpClientAsync();
                var server = new TcpClient();
                await server.ConnectAsync(host, port);
                _ = Copy(client, server);
                _ = Copy(server, client);
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException)
        {
            // Closed at the end of the test.
        }
    }

    private static async Task Copy(TcpClient from, TcpClient to)
    {
        try
        {
            await from.GetStream().CopyToAsync(to.GetStream());
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // One side was closed.
        }

        to.Dispose();
    }

    [Test]
    public async Task NewerDatabaseIsRefused([Values("alone", "script", "trial")] string how)
    {
        // Also steps of our own are missing: they must not be made.
        await MakeOlder(1);
        await AddStep(Newer);
        if (how == "trial")
            _folder.Trial();

        await Refused(Gate(how != "alone"),
            DatabaseGate.NewerDatabase,
            how switch { "alone" => "", "script" => "update/refused", _ => "update/trial/refused" });
        Assert.That(_log.Text, Does.Contain(Newer));
    }

    [Test]
    public async Task NewerDatabaseCanBeAllowed([Values] bool script)
    {
        await MakeOlder(1);
        await AddStep(Newer);
        await Migrates(Gate(script, allowNewer: true));
        Assert.That(_log.Text, Does.Contain(Newer).And.Contain("database.graveshift_allow_newer"));
    }

    // Goob took this step out again. Databases from that time are healthy and must still start.
    [Test]
    public async Task WithdrawnStepIsNoNewerDatabase([Values] bool script)
    {
        await MakeOlder(1);
        await AddStep("20250705002611_SpiderFriend");
        await Migrates(Gate(script));
        Assert.That(_log.Text, Does.Not.Contain("SpiderFriend"));

        // It doesn't cover up a step that is really unknown.
        await AddStep(Newer);
        await Refused(Gate(script), DatabaseGate.NewerDatabase, script ? "update/refused" : "");
        Assert.That(_log.Text, Does.Contain("1 step of it").And.Contain(Newer));
    }

    [Test]
    public async Task ChangeWithoutCopyIsRefusedOnTrial([Values("none", "", "data/other.sql.gz")] string copy)
    {
        await MakeOlder(2);
        _folder.Trial(copy);
        await Refused(Gate(), DatabaseGate.NoCopy, "update/trial/refused");
        Assert.That(_log.Text, Does.Contain("2 steps"));
    }

    [Test]
    public async Task NoCopyIsNeededWithoutChanges()
    {
        await MakeOlder(0);
        _folder.Trial("none");
        await Migrates(Gate());
        Assert.That(File.Exists(_folder.At("update/trial/migrating")), Is.False);
    }

    [Test]
    public async Task NoCopyIsNeededWithoutTrial()
    {
        await MakeOlder(1);
        _folder.Trial("none", version: UpdateFolder.Old);
        await Migrates(Gate());
        Assert.That(File.Exists(_folder.At("update/trial/migrating")), Is.False);
    }

    [Test]
    public async Task TimeLimitAndMarkWhenTheDatabaseIsChanged()
    {
        await MakeOlder(2);
        _folder.Trial();
        var mark = _folder.At("update/trial/migrating");
        var recorder = new CommandRecorder(() => File.Exists(mark) ? "mark" : "no mark");

        await using (var db = _database.Open(recorder))
        {
            await Gate().Migrate(db);
        }

        var changes = recorder.Commands.ToArray();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(changes.Count(c => c.Text.Contains("INSERT INTO \"__EFMigrationsHistory\"")), Is.GreaterThan(0));
            Assert.That(changes.Select(c => c.Limit).Distinct(), Is.EqualTo(new[] { 3600 }));
            Assert.That(changes.Select(c => c.State).Distinct(), Is.EqualTo(new[] { "mark" }));
            Assert.That(File.Exists(mark), Is.True, "The script would end the game after long steps, while it is still loading.");
        }

        // The game's other commands keep the normal limit.
        await using var after = _database.Open(recorder);
        recorder.Commands.Clear();
        await after.Database.ExecuteSqlRawAsync("SELECT 1");
        Assert.That(recorder.Commands.Single().Limit, Is.EqualTo(30));
    }

    /// <summary>
    /// The normal limit is one second here, and a step has to wait longer than that because the list of steps is locked.
    /// </summary>
    [TestCase(60, true)]
    [TestCase(1, false)]
    public async Task LongStepIsNotCutOff(int limit, bool works)
    {
        await MakeOlder(1);
        _folder.Trial();
        var before = await _database.State();
        var connection = _database.Connection();
        connection.CommandTimeout = 1;
        await using var db = GateDatabase.Open(connection.ConnectionString);

        await using var other = new NpgsqlConnection(_database.ConnectionString);
        await other.OpenAsync();
        var transaction = await other.BeginTransactionAsync();
        await using (var command = new NpgsqlCommand("""LOCK TABLE "__EFMigrationsHistory" IN SHARE MODE""", other, transaction))
        {
            await command.ExecuteNonQueryAsync();
        }

        var start = Gate(times: new DatabaseGateTimes { MigrationLimit = TimeSpan.FromSeconds(limit) }).Migrate(db);
        // The list stays locked all this time, so a step that ends here was cut off by its limit. A busy computer can need a while for that.
        await Task.WhenAny(start, Task.Delay(TimeSpan.FromSeconds(works ? 4 : 60)));
        Assert.That(start.IsCompleted, Is.Not.EqualTo(works));
        await transaction.RollbackAsync();

        if (works)
            await start.WaitAsync(TimeSpan.FromMinutes(1));
        else
            Assert.That(Assert.CatchAsync(() => start)!.GetBaseException(), Is.InstanceOf<TimeoutException>());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await _database.State(), works ? Is.Not.EqualTo(before) : Is.EqualTo(before));
            Assert.That(File.Exists(_folder.At("update/trial/migrating")), Is.EqualTo(works));
            Assert.That(_folder.Refusals, Is.Empty);
        }
    }

    // The release lists its steps by this rule. If a name here is missing there, a version would refuse its own database.
    [Test]
    public async Task ReleaseKnowsTheSameSteps()
    {
        var folder = default(string);
        for (var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); dir != null && folder == null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "Content.Server.Database", "Migrations", "Postgres");
            folder = Directory.Exists(candidate) ? candidate : null;
        }

        var files = Directory.GetFiles(folder!, "*.cs")
            .Select(file => Path.GetFileNameWithoutExtension(file)!)
            .Where(name => char.IsAsciiDigit(name[0]) && !name.EndsWith(".Designer", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);
        Assert.That(await Steps(), Is.EqualTo(files));
    }
}
