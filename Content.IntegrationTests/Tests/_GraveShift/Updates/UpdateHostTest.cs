// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Threading;
using Content.Goobstation.Server._GraveShift.Updates;
using Content.Server._GraveShift.Database;

namespace Content.IntegrationTests.Tests._GraveShift.Updates;

/// <summary>
/// The files between the game and the scripts, and the scripts as the game starts them. Both sides are the real ones. Only the programs from
/// which a script gets something from outside (curl, dotnet, pg_dump) are stand-ins.
/// </summary>
[TestOf(typeof(UpdateHost))]
[Platform(Include = "Linux", Reason = "The scripts only run on Linux.")]
[SupportedOSPlatform("linux")]
[Parallelizable(ParallelScope.All)]
public sealed class UpdateHostTest
{
    private const string Secret = "p\"a$s 'w=rd#1`id`ä";

    private static readonly UpdateVersion Current = new(41);
    private static readonly UpdateVersion Next = new(42);
    private static readonly string Sum = new('b', 64);

    private static readonly PostgresSettings Postgres = new("db.internal", 5439, "ss14", "ss14user", Secret, PostgresSettings.Prefer, null);

    /// <summary>
    /// A server with the real scripts, version 41 in use.
    /// </summary>
    private sealed class World : IDisposable
    {
        public UpdateFolder Folder { get; } = new();
        public GateLog Log { get; } = new();
        public UpdateHost Host { get; }

        /// <summary>
        /// Cancelled when somebody presses Stop.
        /// </summary>
        public CancellationTokenSource Stop { get; } = new();

        public string Program => At("versions/graveshift-41");

        /// <param name="stopDelay">So long a failure waits for Stop. By default hardly at all.</param>
        public World(TimeSpan? stopDelay = null)
        {
            Host = new UpdateHost(Folder.Marks, Log.Sawmill, Program, Stop.Token) { StopDelay = stopDelay ?? TimeSpan.FromMilliseconds(10) };
            File.Copy(UpdateMarksScriptTest.ScriptPath(), At("start.sh"));
            Write("server_config.toml", "[database]\nengine = \"postgres\"\npg_password = \"hunter2\"\n[log]\nlevel = 2\n");
            Write("versions/graveshift-41/Robust.Server", "x");
            Write("versions/graveshift-41/.verified", $"{new string('9', 64)}\n");
            Write("versions/graveshift-41/build.json", "{}");
            Directory.CreateDirectory(At("data/updates"));
        }

        public string At(string file) => Folder.At(file);

        public void Write(string file, string text) => Folder.Write(file, text);

        /// <summary>
        /// Runs commands with the functions of start.sh.
        /// </summary>
        public Task<string> Script(string commands) => UpdateMarksScriptTest.Run(Folder, commands);

        public string? Mode(string file) => File.Exists(At(file)) ? Convert.ToString((int) File.GetUnixFileMode(At(file)), 8) : null;

        /// <summary>
        /// A program for the scripts that are started by the game. It wins over the one of the system.
        /// </summary>
        public void Stand(string name, string script)
        {
            Write($"programs/{name}", $"#!/bin/bash\n{script}\n");
            Runnable($"programs/{name}");
        }

        public void Runnable(string file) => File.SetUnixFileMode(At(file), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        public void Dispose()
        {
            Assert.That(Log.Text, Does.Not.Contain("hunter2").And.Not.Contain(Secret).And.Not.Contain("very-secret"));
            Folder.Dispose();
        }
    }

    #region The order

    private static UpdateOrder Order(string config, CopySize? copy = null)
    {
        return new UpdateOrder(Next, Sum, config, UpdateFolder.Sum, 0, DateTimeOffset.UtcNow, copy);
    }

    private const string Check =
        """
        read_current
        NEW=$(value "$U/ready" VERSION "$VERSION")
        check_order && echo "$NEW $WANTS_COPY" || echo "$WHY"
        """;

    [Test]
    public async Task ScriptTakesTheOrder([Values] bool copy)
    {
        using var world = new World();
        world.Write("versions/graveshift-42/Robust.Server", "x");
        world.Write("versions/graveshift-42/.verified", $"{Sum}\n");
        var config = await world.Host.GetConfigSum();
        Assert.That(config, Is.EqualTo((await world.Script("database_sum")).Trim()).And.Length.EqualTo(64));

        world.Host.WriteOrder(Order(config!, copy ? new CopySize(5_000_001, 7) : null) with { LimitMb = 100_000 });
        Assert.That(world.Host.ReadState().Ordered, Is.EqualTo(Next));
        Assert.That(await world.Script(Check), Is.EqualTo($"graveshift-42 {(copy ? "yes" : "no")}\n"));
        var numbers = await world.Script(
            """
            for key in COPY_MB COPY_SECONDS LIMIT_MB; do echo "$(value "$U/ready" $key "$NUMBER")"; done
            value "$U/ready" DATABASE "$SHA"
            """);
        Assert.That(numbers, Is.EqualTo($"{(copy ? "5\n7" : "\n")}\n100000\n{UpdateFolder.Sum}"));

        // Changing a password counts, changing something else does not.
        world.Write("server_config.toml", "[database]\nengine = \"postgres\"\npg_password = \"hunter2\"\n[log]\nlevel = 3\n");
        Assert.That(await world.Host.GetConfigSum(), Is.EqualTo(config));
        world.Write("server_config.toml", "[database]\nengine = \"postgres\"\npg_password = \"hunter2!\"\n");
        Assert.That(await world.Host.GetConfigSum(), Is.Not.EqualTo(config));
        Assert.That(await world.Script(Check), Is.EqualTo("config\n"));

        world.Host.DeleteOrder();
        Assert.That(File.Exists(world.At("update/ready")), Is.False);
        Assert.That(world.Host.ReadState().Ordered, Is.Null);
        world.Host.DeleteOrder();
    }

    // The game says no before the script would, so the reasons are those of the script.
    [Test]
    public async Task ScriptRefusesTheOrder()
    {
        using var world = new World();
        world.Write("versions/graveshift-42/Robust.Server", "x");
        world.Write("versions/graveshift-42/.verified", $"{new string('c', 64)}\n");
        var good = Order((await world.Host.GetConfigSum())!);
        world.Host.WriteOrder(good);
        Assert.That(await world.Script(Check), Is.EqualTo("files\n"));

        world.Write("versions/graveshift-42/.verified", $"{Sum}\n");
        world.Host.WriteOrder(good with { Made = DateTimeOffset.UtcNow.AddDays(-7).AddMinutes(-1) });
        Assert.That(await world.Script(Check), Is.EqualTo("old\n"));

        world.Host.WriteOrder(good with { Version = Current });
        Assert.That(await world.Script(Check), Is.EqualTo("older\n"));

        world.Host.WriteOrder(good with { LimitMb = 1, Copy = new CopySize(1, 0) });
        Assert.That(await world.Script(Check), Is.EqualTo("space\n"));
    }

    [Test]
    public void NothingElseGetsIntoTheOrder()
    {
        using var world = new World();
        var good = Order(Sum);
        world.Host.WriteOrder(good);
        var before = File.ReadAllText(world.At("update/ready"));
        UpdateOrder[] wrong =
        [
            good with { Version = default },
            good with { Sha256 = Sum + "\nCOPY=no" },
            good with { Sha256 = Sum + "\n" },
            good with { Sha256 = "" },
            good with { Config = Sum.ToUpperInvariant() },
            good with { Database = "x" },
            good with { LimitMb = -1 },
            good with { Copy = new CopySize(0, 5) },
            good with { Copy = new CopySize(5, -1) },
        ];
        foreach (var order in wrong)
        {
            Assert.Throws<ArgumentException>(() => world.Host.WriteOrder(order), $"{order}");
        }

        Assert.That(File.ReadAllText(world.At("update/ready")), Is.EqualTo(before));
        Assert.That(Directory.GetFiles(world.At("update")), Has.Length.EqualTo(1));
    }

    // A folder in the way stands for a disk that can't be written.
    [Test]
    public void CannotBeWritten()
    {
        using var world = new World();
        foreach (var name in new[] { "ready", "db", "webhook", "settings", "approvals.json" })
        {
            Directory.CreateDirectory(world.At($"update/{name}/x"));
        }

        Action[] all =
        [
            () => world.Host.WriteOrder(Order(Sum)),
            () => world.Host.DeleteOrder(),
            () => world.Host.WriteDatabase(Postgres, 16),
            () => world.Host.DeleteDatabase(),
            () => world.Host.WriteWebhook(WebhookAddress.Read(FakeUpdateWebhook.Address)),
            () => world.Host.WriteWebhook(null),
            () => world.Host.WriteSettings(null, 90),
            () => world.Host.WriteApprovals("x"),
        ];
        foreach (var write in all)
        {
            Assert.That(() => write(), Throws.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
        }

        Assert.That(world.Host.ReadApprovals(), Is.Null);
        Assert.That(world.Host.ReadState().Ordered, Is.Null);
        Assert.That(Directory.GetFiles(world.At("update")), Is.Empty, "No file with a password stays behind.");
    }

    #endregion

    #region Other files for the script

    private static string Field(string key, string pattern) => $"value \"$U/db\" {key} '{pattern}' && echo || echo NOTHING";

    [Test]
    public async Task ScriptReadsTheDatabase()
    {
        using var world = new World();
        // An older file with the rights of everybody must not leave its rights to the new one.
        world.Write("update/db", "x");
        world.Host.WriteDatabase(Postgres with { SslMode = PostgresSettings.VerifyFull, RootCertificate = "/a b/root.crt" }, 16);
        Assert.That(world.Mode("update/db"), Is.EqualTo("600"));
        var read = await world.Script(string.Join('\n',
            Field("HOST", "[A-Za-z0-9._:/%-]+"),
            Field("PORT", "[0-9]{1,5}"),
            Field("NAME", ".+"),
            Field("USER", ".+"),
            Field("PASSWORD", ".*"),
            Field("MAJOR", "[0-9]{1,3}"),
            Field("SSLMODE", "prefer|require|verify-full"),
            Field("SSLROOTCERT", ".+")));
        Assert.That(read, Is.EqualTo($"db.internal\n5439\nss14\nss14user\n{Secret}\n16\nverify-full\n/a b/root.crt\n"));

        world.Host.DeleteDatabase();
        Assert.That(File.Exists(world.At("update/db")), Is.False);
    }

    // Without a file, both sides trust what the system trusts. PostgreSQL's programs only can since 16.
    [Test]
    public void CertificatesOfTheSystem()
    {
        using var world = new World();
        var settings = Postgres with { SslMode = PostgresSettings.VerifyFull };
        world.Host.WriteDatabase(settings, 16);
        Assert.That(File.ReadAllLines(world.At("update/db")), Does.Contain("SSLMODE=verify-full").And.Contain("SSLROOTCERT=system"));
        world.Host.DeleteDatabase();
        Assert.That(() => world.Host.WriteDatabase(settings, 15), Throws.ArgumentException.With.Message.Contains("graveshift_ssl_root_certificate"));
        Assert.That(File.Exists(world.At("update/db")), Is.False);

        world.Host.WriteDatabase(Postgres, 15);
        Assert.That(File.ReadAllText(world.At("update/db")), Does.Contain("SSLMODE=prefer\n").And.Not.Contain("SSLROOTCERT"));
    }

    [Test]
    public void DatabaseThatWouldBreakTheFormat()
    {
        using var world = new World();
        PostgresSettings[] wrong =
        [
            Postgres with { Password = "hunter2\nHOST=example.org" },
            Postgres with { Password = "hunter2\r" },
            Postgres with { Password = "hunter2\0" },
            Postgres with { User = "" },
            Postgres with { User = "a\nb" },
            Postgres with { Database = "" },
            Postgres with { Host = "" },
            Postgres with { Host = "a b" },
            Postgres with { Host = "a,b" },
            Postgres with { Host = "a\n" },
            Postgres with { Port = 0 },
            Postgres with { Port = 70000 },
            Postgres with { SslMode = "disable" },
            Postgres with { SslMode = PostgresSettings.VerifyFull, RootCertificate = "a\nb" },
        ];
        foreach (var settings in wrong)
        {
            Assert.That(() => world.Host.WriteDatabase(settings, 16), Throws.ArgumentException.With.Message.Not.Contains("hunter2"));
        }

        Assert.That(() => world.Host.WriteDatabase(Postgres, 0), Throws.ArgumentException);
        Assert.That(Directory.GetFiles(world.At("update")), Is.Empty);
    }

    [Test]
    public async Task ScriptReadsWebhookAndSettings()
    {
        using var world = new World();
        const string read =
            """
            [[ $(word "$U/webhook" | tr -d '[:space:]') =~ $WEBHOOK ]] && echo "${BASH_REMATCH[0]}" || echo none
            setting PING '[0-9]{15,22}' nobody; echo
            setting COPY_DAYS '[0-9]{1,4}' 7; echo
            """;
        Assert.That(await world.Script(read), Is.EqualTo("none\nnobody\n7\n"));

        world.Host.WriteWebhook(WebhookAddress.Read(FakeUpdateWebhook.Address));
        world.Host.WriteSettings(ulong.MaxValue, 90);
        Assert.That(await world.Script(read), Is.EqualTo($"{FakeUpdateWebhook.Address}\n{ulong.MaxValue}\n90\n"));
        Assert.That((world.Mode("update/webhook"), world.Mode("update/settings")), Is.EqualTo(("600", "600")));

        world.Host.WriteWebhook(null);
        world.Host.WriteWebhook(null);
        world.Host.WriteSettings(null, 0);
        Assert.That(await world.Script(read), Is.EqualTo("none\nnobody\n0\n"));
        world.Host.WriteSettings(5, 1);
        Assert.That(File.ReadAllText(world.At("update/settings")), Is.EqualTo("COPY_DAYS=1\n"));
    }

    #endregion

    #region Files from the script

    [Test]
    public async Task WhatTheScriptSays()
    {
        using var world = new World();
        Assert.That(world.Host.ReadState(), Is.EqualTo(new ScriptState(Current, null, null, null, null, false, world.Host.ReadState().Blocked)).Using<ScriptState>(Same));

        await world.Script("CUR=graveshift-41 NEW=graveshift-42 COPY=; echo x >$U/ready; drop_order copy; block graveshift-42 failed; block graveshift-42 taken-back");
        var state = world.Host.ReadState();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(state.Result, Is.EqualTo(new UpdateResult(Next, false, "copy")));
            Assert.That(state.Ordered, Is.Null);
            Assert.That(state.Blocked, Is.EqualTo(new[] { new BlockedVersion(Next, false) }));
        }

        world.Folder.Trial("none");
        Assert.That(world.Host.ReadState(), Has.Property("OnTrial").True.And.Property("Trial").EqualTo(Current).And.Property("Previous").EqualTo(new UpdateVersion(40)));

        await world.Script("CUR=graveshift-41 from=graveshift-41 to=graveshift-40 copy=none; switch_back");
        state = world.Host.ReadState();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(state.Current, Is.EqualTo(new UpdateVersion(40)));
            Assert.That(state.OnTrial, Is.False);
            Assert.That(state.Result, Is.EqualTo(new UpdateResult(Current, true, null)));
            Assert.That(state.Blocked, Is.EqualTo(new[] { new BlockedVersion(Next, false), new BlockedVersion(Current, true) }));
        }

        static bool Same(ScriptState a, ScriptState b)
        {
            return a with { Blocked = [] } == b with { Blocked = [] } && a.Blocked.SequenceEqual(b.Blocked);
        }
    }

    // An order that can't be read has no version, and then the script can't name one either.
    [Test]
    public async Task ResultWithoutAVersion()
    {
        using var world = new World();
        await world.Script("CUR=graveshift-41 NEW= COPY=; drop_order order");
        Assert.That(world.Host.ReadState().Result, Is.Null);
    }

    [TestCase("", null)]
    [TestCase("RESULT=not-installed\n", null)]
    [TestCase("RESULT=not-installed\nVERSION=graveshift-42\nWHY=space\n", "42 space")]
    [TestCase("\0RESULT=not-installed\r\nVERSION=graveshift-42\r\nWHY=space\r\n", "42 space")]
    [TestCase("RESULT=not-installed\nVERSION=graveshift-42\nWHY=@everyone <b>\n", "42 ")]
    [TestCase("RESULT=not-installed\nVERSION=graveshift-42\n", "42 ")]
    [TestCase("RESULT=not-installed\nVERSION=graveshift-41\nVERSION=graveshift-42\nWHY=copy", "42 copy")]
    [TestCase("RESULT=not-installed\nVERSION=graveshift-42\nVERSION=x\nWHY=copy\n", null)]
    [TestCase("RESULT=not-installed\nVERSION=graveshift-042\nWHY=copy\n", null)]
    [TestCase("RESULT=not-installed\nVERSION=../graveshift-42\nWHY=copy\n", null)]
    [TestCase("RESULT=other\nVERSION=graveshift-42\nWHY=copy\n", null)]
    [TestCase("\uFEFFRESULT=not-installed\nVERSION=graveshift-42\nWHY=copy\n", null)]
    public void StrangeResult(string text, string? expected)
    {
        using var world = new World();
        world.Write("update/result", text);
        var result = world.Host.ReadState().Result;
        Assert.That(result == null ? null : $"{result.Version.Number} {result.Why}", Is.EqualTo(expected));
    }

    [Test]
    public void StrangeContents()
    {
        using var world = new World();
        // Whatever stands behind the name of a version there, the version was no good.
        world.Write("data/updates/blocked",
            "graveshift-42 failed 20270103-201500\r\n\ngraveshift-42\nx\ngraveshift-43 what\ngraveshift-43 taken-back x\n graveshift-44 failed\ngraveshift-45;id failed\ngraveshift-46 taken-back");
        Assert.That(world.Host.ReadState().Blocked, Is.EqualTo(new[]
        {
            new BlockedVersion(Next, false),
            new BlockedVersion(new UpdateVersion(43), false),
            new BlockedVersion(new UpdateVersion(46), true),
        }));

        foreach (var text in new[] { "", "VERSION=graveshift-42;id\n", " VERSION=graveshift-42\n", "VERSION=\n" })
        {
            world.Write("update/ready", text);
            Assert.That(world.Host.ReadState().Ordered, Is.Null, text);
        }

        world.Write("versions/current.txt", "../graveshift-41\n");
        Assert.That(world.Host.ReadState().Current, Is.Null);
        Directory.Delete(world.At("update"), true);
        Directory.Delete(world.At("versions"), true);
        Directory.Delete(world.At("data"), true);
        Assert.That(world.Host.ReadState(), Has.Property("Current").Null.And.Property("Result").Null.And.Property("Blocked").Empty);
        world.Host.DeleteOrder();
        world.Host.DeleteDatabase();
    }

    [Test]
    public void RunningVersion()
    {
        using var world = new World();
        Assert.That(world.Host.ReadRunning(), Is.Null);
        Assert.That(world.Log.Text, Is.Empty, "An older release is nothing wrong.");

        File.WriteAllBytes(world.At("versions/graveshift-41/release-info.json"), ReleaseMaker.Bytes(ReleaseMaker.Make(41)));
        Assert.That(world.Host.ReadRunning()?.Version, Is.EqualTo(Current));

        File.Delete(world.At("versions/graveshift-41/build.json"));
        Assert.That(world.Host.ReadRunning(), Is.Null);
        world.Write("versions/graveshift-41/build.json", "{}");
        world.Write("versions/graveshift-41/release-info.json", "{\"format\": 1");
        Assert.That(world.Host.ReadRunning(), Is.Null);
        Assert.That(world.Log.Text, Does.Contain("release-info.json"));

        // This test is no release of ours.
        Assert.That(new UpdateHost(world.Folder.Marks, world.Log.Sawmill).ReadRunning(), Is.Null);
    }

    [Test]
    public void Approvals()
    {
        using var world = new World();
        Assert.That(world.Host.ReadApprovals(), Is.Null);
        world.Host.WriteApprovals("{\"by\": \"ä\"}");
        Assert.That(world.Host.ReadApprovals(), Is.EqualTo("{\"by\": \"ä\"}"));
        Assert.That(world.Mode("update/approvals.json"), Is.EqualTo("600"));
    }

    [Test]
    [Description("The places of the cards on Discord. The folder may not be there yet, and the file is not in the one that a Reinstall deletes.")]
    public void Cards()
    {
        using var world = new World();
        Directory.Delete(world.At("data/updates"));
        Assert.That(world.Host.ReadCards(), Is.Null);
        world.Host.WriteCards("[1]");
        world.Host.WriteCards("[2]");
        Assert.That(world.Host.ReadCards(), Is.EqualTo("[2]"));
        Assert.That(File.ReadAllText(world.At("data/updates/cards.json")), Is.EqualTo("[2]"));
    }

    [Test]
    public void NewSettings()
    {
        using var world = new World();
        Assert.That(world.Host.GetNewSettings(Next), Is.Empty);
        world.Write("versions/graveshift-42/server_config.toml", "[database]\nengine = 1\npg_password = \"\"\nnew_one = 1\n[log]\nlevel = 1\n");
        Assert.That(world.Host.GetNewSettings(Next), Is.EqualTo(new[] { "database.new_one" }));
        File.Delete(world.At("server_config.toml"));
        Assert.That(world.Host.GetNewSettings(Next), Is.Empty);
    }

    #endregion

    #region Programs

    [Test]
    public async Task ScriptsAreMissingOrBroken()
    {
        using var world = new World();
        world.Write("start.sh", "echo hunter2; echo hunter2 >&2; exit 0\n");
        Assert.That(await world.Host.GetConfigSum(), Is.Null);
        Assert.That(await world.Host.TryCopy(), Is.Null);

        File.Delete(world.At("start.sh"));
        Assert.That(await world.Host.GetConfigSum(), Is.Null);
        Assert.That(await world.Host.TryCopy(), Is.Null);
        Assert.That(await world.Host.CancelFetch(Next), Is.False);
        Assert.That(await world.Host.Fetch(Request()), Is.EqualTo(FetchResult.Ended));
        Assert.That(world.Log.Text, Does.Contain("code 127"));

        var nowhere = new UpdateHost(new UpdateMarks(world.At("missing")), world.Log.Sawmill, world.Program);
        Assert.That(await nowhere.GetConfigSum(), Is.Null);
        Assert.That(await nowhere.MeasureSpace(), Is.Null);
    }

    // Stop is a SIGINT for the game and for all its programs. Some die of it, others end with a code of their own, and the game can hear of
    // that before it hears of Stop. SIGTERM stands for it here: whoever starts the tests in the background makes all programs deaf to SIGINT.
    [Test]
    public async Task StopEndsThePrograms([Values("kill -s TERM $$", "exit 1")] string end, [Values] bool before)
    {
        using (var other = new World())
        {
            other.Write("start.sh", $"{end}\n");
            Assert.That(await other.Host.TryCopy(), Is.Null, "Without Stop it is a failure.");
            Assert.That(other.Log.Text, Does.Contain("try-copy did not work"));
        }

        // Long, so that a busy computer can't make a failure of it.
        using var world = new World(TimeSpan.FromMinutes(5));
        world.Write("start.sh", $"echo x >>ran; {end}\n");
        if (before)
            await world.Stop.CancelAsync();
        var copy = world.Host.TryCopy();
        if (!before)
        {
            await Until(() => File.Exists(world.At("ran")));
            await world.Stop.CancelAsync();
        }

        Assert.CatchAsync<OperationCanceledException>(() => copy);
        Assert.CatchAsync<OperationCanceledException>(() => world.Host.MeasureSpace());
        Assert.CatchAsync<OperationCanceledException>(() => world.Host.GetConfigSum());
        Assert.That(world.Log.Text, Is.Empty);
        Assert.That(File.Exists(world.At("ran")), Is.EqualTo(!before));
    }

    // A program that says more than a pipe holds must not stand still.
    [Test]
    public async Task ProgramThatTalksMuch()
    {
        using var world = new World();
        world.Write("start.sh", "head -c 3000000 /dev/zero | tr '\\0' x | tee /dev/stderr; exit 0\n");
        Assert.That(await world.Host.GetConfigSum().WaitAsync(TimeSpan.FromSeconds(60)), Is.Null);
    }

    [Test]
    public async Task Space()
    {
        using var world = new World();
        using (var big = File.Create(world.At("data/big")))
        {
            big.SetLength(50 * 1024 * 1024);
        }

        var space = await world.Host.MeasureSpace();
        var script = await world.Script("du -sm --apparent-size . | cut -f 1; df --output=avail -m . | tail -n 1");
        var numbers = script.Split('\n').Take(2).Select(long.Parse).ToArray();
        Assert.That(space!.Value.UsedMb, Is.EqualTo(numbers[0]).And.InRange(50, 60));
        Assert.That(space.Value.FreeMb, Is.EqualTo(numbers[1]).Within(1000));
    }

    private static void FakePostgres(World world)
    {
        var tools = Path.Combine(Path.GetDirectoryName(UpdateMarksScriptTest.ScriptPath())!, "tests", "fake-postgres.sh");
        Directory.CreateDirectory(world.At("versions/graveshift-41/Tools/postgres/16"));
        File.Copy(tools, world.At("versions/graveshift-41/Tools/postgres/16/pg_dump"));
        world.Runnable("versions/graveshift-41/Tools/postgres/16/pg_dump");
    }

    [Test]
    public async Task TrialCopy()
    {
        using var world = new World();
        FakePostgres(world);
        Assert.That(await world.Host.TryCopy(), Is.Null, "Nothing works without update/db.");

        world.Host.WriteDatabase(Postgres with { SslMode = PostgresSettings.Require }, 16);
        var copy = await world.Host.TryCopy();
        Assert.That(copy, Is.Not.Null);
        Assert.That(copy.Value.Bytes, Is.GreaterThan(50));
        Assert.That(copy.Value.Seconds, Is.GreaterThan(0));
        Assert.That(copy.Value.Megabytes, Is.EqualTo(1));
        var asked = await File.ReadAllLinesAsync(world.At("dump-arguments"));
        Assert.That(asked, Does.Contain($"PASSWORD {Secret}").And.Contain("SSL require ").And.Contain("SERVER ss14user@db.internal:5439/ss14"));

        world.Write("dump-mode", "late-error");
        Assert.That(await world.Host.TryCopy(), Is.Null);
        Assert.That(world.Log.Text, Does.Not.Contain("secret row"));

        world.Host.WriteDatabase(Postgres, 15);
        Assert.That(await world.Host.TryCopy(), Is.Null, "There are no programs for 15.");
    }

    [Test]
    public async Task TrialCopyIsCancelled()
    {
        using var world = new World();
        FakePostgres(world);
        world.Host.WriteDatabase(Postgres, 16);
        world.Write("dump-mode", "hang");
        using var cancel = new CancellationTokenSource();
        var copy = world.Host.TryCopy(cancel.Token);
        await Until(() => File.Exists(world.At("dump-variables")));
        await cancel.CancelAsync();
        Assert.CatchAsync<OperationCanceledException>(() => copy);
        await Until(() => Running(world) == "");
    }

    /// <summary>
    /// The programs that were started in the folder of the server and still run.
    /// </summary>
    private static string Running(World world)
    {
        return string.Join(' ', Process.GetProcesses().Select(process =>
        {
            using (process)
            {
                try
                {
                    var line = File.ReadAllText($"/proc/{process.Id}/cmdline").Replace('\0', ' ');
                    return line.Contains(world.Folder.Home) ? line : "";
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    return "";
                }
            }
        })).Trim();
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 600; i++)
        {
            if (done())
                return;
            await Task.Delay(50);
        }

        Assert.Fail("It did not happen within 30 seconds.");
    }

    #endregion

    #region Download

    private static FetchRequest Request(byte[]? zip = null, long unpacked = 5, int limit = 0, params UpdateVersion[] keep)
    {
        using var maker = new ReleaseMaker();
        var json = ReleaseMaker.Make(42);
        json["size"] = zip?.Length ?? 5;
        json["sha256"] = Convert.ToHexStringLower(SHA256.HashData(zip ?? []));
        json["unpacked_size"] = unpacked;
        var files = maker.Sign(json);
        return new FetchRequest(SignedRelease.Open(Next, files.Info, files.Signature, maker.Keys), 1, limit, 8192, keep);
    }

    /// <summary>
    /// A small release as the workflow makes it, and the script of the version in use, with a stand-in for curl that hands it out.
    /// </summary>
    private static (byte[] Zip, long Unpacked) Release(World world, string curl)
    {
        var scripts = Path.GetDirectoryName(UpdateMarksScriptTest.ScriptPath())!;
        var fetch = File.ReadAllText(Path.Combine(scripts, "fetch-update.sh"));
        world.Write("versions/graveshift-41/fetch-update.sh", fetch.Replace("\nmain \"$@\"; exit $?", "\nPATH=$GRAVESHIFT_HOME/programs:$PATH\nmain \"$@\"; exit $?"));
        world.Stand("dotnet", "echo 'Microsoft.NETCore.App 10.0.1 [/usr/share/dotnet]'");
        world.Stand("curl",
            $$"""
            printf '%s\n' "$*" >>"$GRAVESHIFT_HOME/asked"
            while [[ $1 != -o ]]; do shift; done
            {{curl}}
            """);

        (string Name, string Text)[] files =
        [
            ("Robust.Server", "#!/bin/bash\n"),
            ("Robust.Server.dll", "x"),
            ("Robust.Server.runtimeconfig.json", """{"runtimeOptions": {"framework": {"name": "Microsoft.NETCore.App", "version": "10.0.0"}}}"""),
            ("Resources/Assemblies/Content.Server.dll", "x"),
            ("server_config.toml", "[database]\nnew_one = 1\n"),
            ("release-info.json", "{}"),
            ("build.json", """{"version": "graveshift-42"}"""),
            ("start.sh", File.ReadAllText(Path.Combine(scripts, "start.sh"))),
            ("fetch-update.sh", fetch),
            ("Tools/postgres/16/pg_dump", "x"),
            ("Tools/postgres/16/psql", "x"),
            ("Tools/postgres/16/libpq.so.5", "x"),
        ];
        using var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, true))
        {
            foreach (var (name, text) in files)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write(text);
            }
        }

        File.WriteAllBytes(world.At("server.zip"), memory.ToArray());
        return (memory.ToArray(), files.Sum(file => (long) System.Text.Encoding.UTF8.GetByteCount(file.Text)));
    }

    private const string Whole = "cp \"$GRAVESHIFT_HOME/server.zip\" \"$2\"; printf 200";

    [Test]
    public async Task Download()
    {
        using var world = new World();
        var (zip, unpacked) = Release(world, Whole);
        foreach (var old in new[] { 38, 39, 40 })
        {
            world.Write($"versions/graveshift-{old}/Robust.Server", "x");
        }

        var request = Request(zip, unpacked, 0, Current, new UpdateVersion(39));
        Assert.That(await world.Host.Fetch(request), Is.EqualTo(FetchResult.Ready), world.Log.Text);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Directory.GetDirectories(world.At("versions")).Select(Path.GetFileName).Order(),
                Is.EqualTo(new[] { "graveshift-39", "graveshift-41", "graveshift-42" }), "Only the versions to keep stay.");
            Assert.That(await world.Script("complete graveshift-42 && word versions/graveshift-42/.verified"), Is.EqualTo(request.Release.Sha256));
            var asked = await File.ReadAllLinesAsync(world.At("asked"));
            Assert.That(asked, Has.Length.EqualTo(1));
            Assert.That(asked[0], Does.EndWith($"--url {request.Release.Address}").And.Contain("--limit-rate 8192K").And.Contain($"--max-filesize {zip.Length} "));
            Assert.That(world.Host.GetProgress(Next), Is.EqualTo(new FetchProgress(null, false)));
            Assert.That(world.Host.GetNewSettings(Next), Is.EqualTo(new[] { "database.new_one" }));
        }

        // Once more: it is there already.
        Assert.That(await world.Host.Fetch(request), Is.EqualTo(FetchResult.Ready));
        Assert.That(await File.ReadAllLinesAsync(world.At("asked")), Has.Length.EqualTo(1));

        Assert.That(await world.Host.CancelFetch(Next), Is.True);
        Assert.That(Directory.Exists(world.At("versions/graveshift-42")), Is.False);

        // Never the one in use.
        Assert.That(await world.Host.CancelFetch(Current), Is.True);
        Assert.That(File.Exists(world.At("versions/graveshift-41/Robust.Server")));
        Assert.That(world.Log.Text, Is.Empty);
    }

    [Test]
    public async Task DownloadGoesWrong()
    {
        using var world = new World();
        var (zip, unpacked) = Release(world, Whole);
        Assert.That(await world.Host.Fetch(Request(zip, unpacked + 1)), Is.EqualTo(FetchResult.WrongContents));
        Assert.That(await world.Host.Fetch(Request([.. zip[..^1], (byte) (zip[^1] + 1)], unpacked)), Is.EqualTo(FetchResult.WrongFile));
        Assert.That(await world.Host.Fetch(Request(zip, unpacked, 5)), Is.EqualTo(FetchResult.NoSpace));
        Assert.That(await world.Host.Fetch(Request(zip, unpacked, -1)), Is.EqualTo(FetchResult.WrongContents), "An unknown limit is not taken for none.");
        world.Stand("dotnet", "echo 'Microsoft.NETCore.App 9.0.1 [/usr/share/dotnet]'");
        Assert.That(await world.Host.Fetch(Request(zip, unpacked)), Is.EqualTo(FetchResult.OtherDotnet));
        world.Stand("curl", "exit 23");
        Assert.That(await world.Host.Fetch(Request(zip, unpacked)), Is.EqualTo(FetchResult.Disk));
        world.Stand("sleep", ":");
        world.Stand("curl", "exit 6");
        Assert.That(await world.Host.Fetch(Request(zip, unpacked)), Is.EqualTo(FetchResult.Download));

        // A script that only says that it is ready is not believed.
        world.Write("versions/graveshift-41/fetch-update.sh", "echo ready; exit 0\n");
        Assert.That(await world.Host.Fetch(Request(zip, unpacked)), Is.EqualTo(FetchResult.Ended));
        world.Write("versions/graveshift-41/fetch-update.sh", "exit 1\n");
        Assert.That(await world.Host.Fetch(Request(zip, unpacked)), Is.EqualTo(FetchResult.Ended));
        Assert.That(Directory.Exists(world.At("versions/graveshift-42")), Is.False);
    }

    // Half of the file, then nothing more.
    private const string Slow = "head -c 1000 \"$GRAVESHIFT_HOME/server.zip\" >\"$2\"; exec -a \"$GRAVESHIFT_HOME/slow\" sleep 100";

    [Test]
    public async Task DownloadIsCancelled([Values] bool byScript)
    {
        using var world = new World();
        var (zip, unpacked) = Release(world, Slow);
        Assert.That(world.Host.GetProgress(Next), Is.EqualTo(new FetchProgress(null, false)));

        using var cancel = new CancellationTokenSource();
        var fetch = world.Host.Fetch(Request(zip, unpacked), cancel.Token);
        await Until(() => world.Host.GetProgress(Next).Bytes == 1000 && Running(world).Contains("slow"));
        Assert.That(await world.Host.Fetch(Request(zip, unpacked)), Is.EqualTo(FetchResult.AlreadyRunning));

        if (byScript)
        {
            Assert.That(await world.Host.CancelFetch(Next), Is.True);
            Assert.That(await fetch, Is.EqualTo(FetchResult.Ended));
        }
        else
        {
            await cancel.CancelAsync();
            Assert.CatchAsync<OperationCanceledException>(() => fetch);
            Assert.That(world.Host.GetProgress(Next).Bytes, Is.EqualTo(1000), "The part stays, so that it can go on.");
            Assert.That(await world.Host.CancelFetch(Next), Is.True);
        }

        Assert.That(Running(world), Is.Empty);
        Assert.That(world.Host.GetProgress(Next), Is.EqualTo(new FetchProgress(null, false)));
    }

    #endregion
}
