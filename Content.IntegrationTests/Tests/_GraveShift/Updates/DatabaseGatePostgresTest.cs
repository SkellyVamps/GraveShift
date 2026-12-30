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
            Assert.That(error!.Reason, Is.EqualTo(DatabaseGate.NoDatabase));
            Assert.That(await _database.Exists(), Is.False);
            Assert.That(_folder.Refusals, Is.EqualTo(new[] { "update/refused: no-database\n" }));
            Assert.That(_log.Text, Does.Contain("no database with the name").And.Not.Contain(_database.Name));
        }
    }

    private const string RolePassword = "secretword";

    /// <summary>
    /// What a real PostgreSQL says to wrong settings, and what becomes of it. The normal times are used: if it waited, this would take ten minutes.
    /// </summary>
    /// <param name="code">The code that PostgreSQL has to give, so that nothing else is tested by accident.</param>
    private async Task WrongSetting(string how, string code, string reason, bool trial)
    {
        // Roles are the same for the whole PostgreSQL, so each test has its own. The name of the database is not used twice.
        var role = _database.Name.Replace("gate", "role");
        if (trial)
            _folder.Trial();
        await using (var older = _database.Open())
        {
            await older.Database.MigrateAsync();
        }

        var state = await _database.State();
        await _database.Run($"CREATE ROLE {role} LOGIN PASSWORD '{RolePassword}'");
        try
        {
            var connection = _database.Connection();
            connection.Username = role;
            connection.Password = RolePassword;
            switch (how)
            {
                case "wrong password":
                    connection.Password = "something else";
                    break;
                case "no such user":
                    connection.Username = "graveshift_nobody";
                    break;
                case "may not log in":
                    await _database.Run($"ALTER ROLE {role} NOLOGIN");
                    break;
                case "no such database":
                    connection.Database = "graveshift_nowhere";
                    break;
                case "may not connect":
                    await _database.Run($"REVOKE CONNECT ON DATABASE {_database.Name} FROM PUBLIC");
                    break;
                case "may not read":
                    break;
                case "takes no connections":
                    await Admin($"ALTER DATABASE {_database.Name} ALLOW_CONNECTIONS false");
                    break;
            }

            await using var db = GateDatabase.Open(connection.ConnectionString);
            var found = Assert.CatchAsync<PostgresException>(() => new DatabaseGate(_log.Sawmill).Migrate(db));
            Assert.That(found!.SqlState, Is.EqualTo(code));

            await using var again = GateDatabase.Open(connection.ConnectionString);
            var error = Assert.ThrowsAsync<DatabaseRefusedException>(() => Gate().Migrate(again).WaitAsync(TimeSpan.FromMinutes(1)));
            if (how == "takes no connections")
                await Admin($"ALTER DATABASE {_database.Name} ALLOW_CONNECTIONS true");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(error!.Reason, Is.EqualTo(reason));
                Assert.That(_folder.Refusals, Is.EqualTo(new[] { $"update/{(trial ? "trial/" : "")}refused: {reason}\n" }));
                Assert.That(_host.Ends, Is.EqualTo(new[] { 1 }));
                Assert.That(await _database.State(), Is.EqualTo(state), "The database was changed.");
                Assert.That(_log.Text, Does.Contain("Waiting would not help"));
                foreach (var secret in new[] { role, "graveshift_nobody", "graveshift_nowhere", _database.Name, RolePassword, "something else" })
                {
                    Assert.That(_log.Text + error, Does.Not.Contain(secret));
                }
            }
        }
        finally
        {
            await Admin($"DROP ROLE {role}");
        }
    }

    private static async Task Admin(string text)
    {
        await using var connection = new NpgsqlConnection(GateDatabase.Server);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(text, connection);
        await command.ExecuteNonQueryAsync();
    }

    [TestCase("may not log in", "28000", DatabaseGate.WrongLogin)]
    [TestCase("may not connect", "42501", DatabaseGate.NoRights)]
    [TestCase("may not read", "42501", DatabaseGate.NoRights)]
    // Can pass by itself, so the script goes on trying, as before.
    [TestCase("takes no connections", "55000", DatabaseGate.Unreachable)]
    public async Task WrongSettingKeepsTheServerOff(string how, string code, string reason)
    {
        await WrongSetting(how, code, reason, false);
    }

    [TestCase("may not log in", "28000", DatabaseGate.WrongLogin)]
    [TestCase("may not connect", "42501", DatabaseGate.NoRights)]
    public async Task WrongSettingOnTrial(string how, string code, string reason)
    {
        await WrongSetting(how, code, reason, true);
    }

    /// <summary>
    /// The user may connect and read, but the tables belong to somebody else. That only shows when the first step is made.
    /// </summary>
    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public async Task UserMayReadButNotChange(bool trial, bool script)
    {
        await MakeOlder(1);
        if (trial)
            _folder.Trial();
        await RefusedStep(role => $"GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO {role}", trial, script);
    }

    // An empty database that somebody has just made: since PostgreSQL 15 only its owner may make tables in it.
    [Test]
    public async Task UserMayNotMakeTables()
    {
        await RefusedStep(role => $"GRANT CONNECT ON DATABASE {_database.Name} TO {role}", false, true);
    }

    private async Task RefusedStep(Func<string, string> grant, bool trial, bool script)
    {
        var before = await _database.State();
        var role = _database.Name.Replace("gate", "role");
        await _database.Run($"CREATE ROLE {role} LOGIN PASSWORD '{RolePassword}'; {grant(role)}");
        try
        {
            var connection = _database.Connection();
            connection.Username = role;
            connection.Password = RolePassword;
            await using var db = GateDatabase.Open(connection.ConnectionString);
            var error = Assert.CatchAsync(() => Gate(script).Migrate(db));
            Assert.That(await _database.State(), Is.EqualTo(before));
            Assert.That(File.Exists(_folder.At("update/trial/migrating")), Is.False);
            if (!script)
            {
                // As before.
                Assert.That((error as PostgresException)?.SqlState, Is.EqualTo("42501"), error?.ToString());
                Assert.That(_folder.Refusals, Is.Empty);
                Assert.That(_host.Ends, Is.Empty);
                return;
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That((error as DatabaseRefusedException)?.Reason, Is.EqualTo(DatabaseGate.CannotChange), error?.ToString());
                Assert.That(_folder.Refusals, Is.EqualTo(new[] { $"update/{(trial ? "trial/" : "")}refused: cannot-change\n" }));
                Assert.That(_host.Ends, Is.EqualTo(new[] { 1 }));
                Assert.That(_log.Text, Does.Contain("no right to change").And.Not.Contain("was not changed"));
                Assert.That(_log.Text + error, Does.Not.Contain(role).And.Not.Contain(_database.Name).And.Not.Contain(RolePassword));
            }

            // With the right it goes on from there.
            await _database.Run($"ALTER ROLE {role} SUPERUSER");
            await using var again = GateDatabase.Open(connection.ConnectionString);
            await Gate().Migrate(again);
            Assert.That(await again.Database.GetPendingMigrationsAsync(), Is.Empty);
        }
        finally
        {
            await _database.Run($"REASSIGN OWNED BY {role} TO CURRENT_USER; DROP OWNED BY {role}; DROP ROLE {role}");
        }
    }

    [Test]
    public async Task WrongPasswordKeepsTheServerOff([Values("wrong password", "no such user")] string how, [Values] bool trial)
    {
        await NeedsPasswords();
        await WrongSetting(how, "28P01", DatabaseGate.WrongLogin, trial);
    }

    // Npgsql finds this out by itself and PostgreSQL gives no code.
    [Test]
    public async Task MissingPasswordKeepsTheServerOff([Values(null, "")] string? password)
    {
        await NeedsPasswords();
        var connection = _database.Connection();
        connection.Password = password;
        await using var db = GateDatabase.Open(connection.ConnectionString);
        var error = Assert.ThrowsAsync<DatabaseRefusedException>(() => Gate().Migrate(db).WaitAsync(TimeSpan.FromMinutes(1)));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(error!.Reason, Is.EqualTo(DatabaseGate.WrongLogin));
            Assert.That(_log.Text, Does.Contain("password is missing"));
        }
    }

    /// <summary>
    /// A PostgreSQL for tests often lets everybody in, and then no password is wrong.
    /// </summary>
    private async Task NeedsPasswords()
    {
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(GateDatabase.Server) { Password = "not the password", Pooling = false }.ConnectionString);
        try
        {
            await connection.OpenAsync();
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.InvalidPassword)
        {
            return;
        }

        Assert.Ignore($"The PostgreSQL in {CharacterDatabase.PostgresVariable} asks for no password.");
    }

    // Too many connections: the settings are right, and it goes on when others have left.
    [Test]
    public async Task FullDatabaseIsWaitedFor()
    {
        var role = _database.Name.Replace("gate", "role");
        await _database.Run($"CREATE ROLE {role} LOGIN PASSWORD '{RolePassword}' CONNECTION LIMIT 0");
        try
        {
            await _database.Run($"GRANT ALL ON SCHEMA public TO {role}");
            var connection = _database.Connection();
            connection.Username = role;
            connection.Password = RolePassword;
            await using var db = GateDatabase.Open(connection.ConnectionString);
            var start = Task.Run(() => Gate(times: new DatabaseGateTimes { Interval = TimeSpan.FromMilliseconds(100) }).Migrate(db));
            Assert.That(() => _log.Text, Does.Contain("too many connections").After(60000, 50));
            Assert.That(start.IsCompleted, Is.False);
            await _database.Run($"ALTER ROLE {role} CONNECTION LIMIT -1");
            await start.WaitAsync(TimeSpan.FromMinutes(2));
            Assert.That(_folder.Refusals, Is.Empty);
        }
        finally
        {
            await _database.Run($"DROP OWNED BY {role} CASCADE; DROP ROLE {role}");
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
    /// The normal limit is five seconds here, and a step has to wait longer than that because the list of steps is locked.
    /// </summary>
    /// <remarks>
    /// Not less than five: if all threads of a busy test run are blocked for longer than the normal limit, Npgsql can cut off a command by that
    /// limit although the command has a longer one of its own. See Docs/upstream-sync-review.md, "wrong database settings".
    /// </remarks>
    [TestCase(60, true)]
    [TestCase(1, false)]
    public async Task LongStepIsNotCutOff(int limit, bool works)
    {
        await MakeOlder(1);
        _folder.Trial();
        var before = await _database.State();
        var connection = _database.Connection();
        connection.CommandTimeout = 5;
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
        await Task.WhenAny(start, Task.Delay(TimeSpan.FromSeconds(works ? 9 : 60)));
        Assert.That(start.IsCompleted, Is.Not.EqualTo(works), start.Exception?.ToString());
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
