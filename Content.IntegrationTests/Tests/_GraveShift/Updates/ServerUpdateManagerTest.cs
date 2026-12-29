// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Chat.Managers;
using Content.Server.ServerUpdates;
using Content.Shared.CCVar;
using Moq;
using Robust.Server.Player;
using Robust.Server.ServerStatus;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Log;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._GraveShift.Updates;

/// <summary>
/// When the server restarts for an update or because of its uptime, and what the start script hears of it. Each test has a manager of its own
/// with everything around it made up, so nothing really ends.
/// </summary>
[TestOf(typeof(ServerUpdateManager))]
public sealed class ServerUpdateManagerTest : GameTest
{
    private const string Next = "graveshift-42";
    private static readonly TimeSpan Delay = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan OfficialDelay = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan Moment = TimeSpan.FromSeconds(1);

    /// <summary>
    /// A server program around one manager.
    /// </summary>
    private sealed class Program : IDisposable
    {
        private readonly Mock<IWatchdogApi> _watchdog = new();
        private readonly Mock<IPlayerManager> _players = new();
        private readonly List<ICommonSession> _sessions = new();

        public readonly ServerUpdateManager Manager = new();
        public readonly ManagerParts Parts;
        public readonly Mock<IChatManager> Chat = new();
        public readonly List<string> Failed = new();
        public int FirstUpdates;

        public Program(UpdateFolder? folder, int uptime = 0)
        {
            Parts = new ManagerParts(Manager, folder?.Marks);
            Parts.Set(_watchdog.Object);
            Parts.Set(Chat.Object);
            _players.SetupGet(p => p.Sessions).Returns(() => _sessions.ToArray());
            Parts.Set(_players.Object);

            var cfg = new Mock<IConfigurationManager>();
            cfg.Setup(c => c.OnValueChanged(CCVars.ServerUptimeRestartMinutes, It.IsAny<Action<int>>(), true))
                .Callback((CVarDef<int> _, Action<int> set, bool _) => set(uptime));
            cfg.Setup(c => c.GetCVar(CCVars.UpdateRestartDelay)).Returns((float) OfficialDelay.TotalSeconds);
            Parts.Set(cfg.Object);

            // A log of its own, because errors in the log of the server make a test fail.
            Parts.Set<ILogManager>(new LogManager());
            ((IPostInjectInit) Manager).PostInject();

            Manager.FirstUpdate += () => FirstUpdates++;
            Manager.LeavingFailed += Failed.Add;
            Manager.Initialize();
        }

        public void Watchdog() => _watchdog.Raise(w => w.UpdateReceived += null);

        public Mock<ICommonSession> Join()
        {
            var session = new Mock<ICommonSession>();
            session.SetupGet(s => s.Status).Returns(SessionStatus.InGame);
            _sessions.Add(session.Object);
            Change(session, SessionStatus.Connecting, SessionStatus.Connected);
            return session;
        }

        public void Leave(Mock<ICommonSession> session)
        {
            session.SetupGet(s => s.Status).Returns(SessionStatus.Disconnected);
            Change(session, SessionStatus.InGame, SessionStatus.Disconnected);
            _sessions.Remove(session.Object);
        }

        private void Change(Mock<ICommonSession> session, SessionStatus from, SessionStatus to)
        {
            _players.Raise(p => p.PlayerStatusChanged += null, this, new SessionStatusEventArgs(session.Object, from, to));
        }

        public void Pass(TimeSpan time)
        {
            Parts.Time += time;
            Manager.Update();
        }

        public void Dispose() => Parts.Dispose();
    }

    private static string? Leaving(UpdateFolder folder)
    {
        var file = folder.At("update/leaving");
        return File.Exists(file) ? File.ReadAllText(file) : null;
    }

    private static string[] Files(UpdateFolder folder)
    {
        return Directory.GetFileSystemEntries(folder.Home, "*", SearchOption.AllDirectories).Order().ToArray();
    }

    private Task Run(Action test) => Server.WaitAssertion(test);

    [Test]
    [Description("The official watchdog works as always. Under the start script it only hears in addition that the end was on purpose.")]
    public Task WatchdogAfterRound([Values] bool script) => Run(() =>
    {
        using var folder = new UpdateFolder();
        var files = Files(folder);
        using var program = new Program(script ? folder : null);
        var player = program.Join();
        Assert.That(program.Manager.RoundEnded(), Is.False, "Starting the server counts as the end of a round.");
        program.Pass(Moment);

        program.Watchdog();
        program.Chat.Verify(c => c.DispatchServerAnnouncement(Loc.GetString("server-updates-received"), It.IsAny<Color?>(), It.IsAny<ICommonSession?>()), Times.Once);
        program.Pass(TimeSpan.FromHours(1));
        Assert.That(program.Parts.Shutdowns, Is.Empty, "Somebody is playing.");

        Assert.That(program.Manager.RoundEnded());
        Assert.That(program.Parts.Shutdowns, Is.EqualTo(new[] { Loc.GetString("server-updates-shutdown") }));
        Assert.That(Leaving(folder), Is.EqualTo(script ? "uptime\n" : null));
        if (!script)
            Assert.That(Files(folder), Is.EqualTo(files));
        program.Leave(player);
    });

    [Test]
    public Task WatchdogOnEmptyServer([Values] bool script) => Run(() =>
    {
        using var folder = new UpdateFolder();
        using var program = new Program(script ? folder : null);
        program.Pass(Moment);

        // The watchdog can also come before anything else has happened.
        program.Watchdog();
        program.Pass(OfficialDelay - Moment);
        Assert.That(program.Parts.Shutdowns, Is.Empty);
        var player = program.Join();
        program.Pass(OfficialDelay);
        Assert.That(program.Parts.Shutdowns, Is.Empty, "Somebody has come.");

        program.Leave(player);
        program.Pass(OfficialDelay - Moment);
        Assert.That(program.Parts.Shutdowns, Is.Empty);
        program.Pass(Moment * 2);
        Assert.That(program.Parts.Shutdowns, Is.EqualTo(new[] { Loc.GetString("server-updates-shutdown") }));
    });

    [Test]
    public Task WatchdogBeforeTheFirstUpdate() => Run(() =>
    {
        using var program = new Program(null);
        program.Watchdog();
        Assert.That(program.Manager.RoundEnded(), "As without our changes.");
    });

    [Test]
    public Task Uptime([Values] bool script, [Values] bool empty) => Run(() =>
    {
        using var folder = new UpdateFolder();
        using var program = new Program(script ? folder : null, uptime: 60);
        if (!empty)
            program.Join();
        program.Pass(Moment);
        Assert.That(program.Manager.RoundEnded(), Is.False);

        program.Pass(TimeSpan.FromMinutes(60));
        program.Pass(OfficialDelay + Moment);
        if (!empty)
        {
            Assert.That(program.Parts.Shutdowns, Is.Empty);
            Assert.That(program.Manager.RoundEnded());
        }

        Assert.That(program.Parts.Shutdowns, Is.EqualTo(new[] { Loc.GetString("server-updates-shutdown-uptime") }));
        Assert.That(Leaving(folder), Is.EqualTo(script ? "uptime\n" : null));
    });

    [Test]
    public Task OursAfterRound() => Run(() =>
    {
        using var folder = new UpdateFolder();
        using var program = new Program(folder);
        program.Join();
        Assert.That(program.Manager.SetUpdate(Next, Delay), Is.False, "The first lobby is not there yet.");
        Assert.That(program.Manager.RoundEnded(), Is.False);

        program.Pass(Moment);
        Assert.That(program.Manager.RoundEnded(), Is.False);
        Assert.That(program.Manager.SetUpdate(UpdateFolder.Current, Delay), Is.False, "It is running already.");
        Assert.That(program.Manager.RoundEnded(), Is.False);

        Assert.That(program.Manager.SetUpdate(Next, Delay));
        Assert.That(program.Manager.Release, Is.EqualTo(Next));
        program.Pass(TimeSpan.FromHours(3));
        Assert.That(program.Parts.Shutdowns, Is.Empty);
        Assert.That(Leaving(folder), Is.Null);

        // The mark has to be there before the server ends.
        Assert.That(program.Manager.RoundEnded());
        Assert.That(program.Parts.Shutdowns, Is.EqualTo(new[] { Loc.GetString("server-updates-shutdown") }));
        Assert.That(Leaving(folder), Is.EqualTo($"update {Next}\n"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(program.Manager.Leaving);
            Assert.That(program.Manager.ClearUpdate(), Is.False, "Too late.");
            Assert.That(program.Manager.SetUpdate("graveshift-43", Delay), Is.False);
            Assert.That(program.Manager.Release, Is.EqualTo(Next));
            Assert.That(Leaving(folder), Is.EqualTo($"update {Next}\n"));
        }

        program.Chat.Verify(c => c.DispatchServerAnnouncement(It.IsAny<string>(), It.IsAny<Color?>(), It.IsAny<ICommonSession?>()), Times.Never, "Players hear of it from elsewhere.");
    });

    [Test]
    public Task OursNeedsTheStartScript() => Run(() =>
    {
        using var program = new Program(null);
        program.Pass(Moment);
        Assert.That(program.Manager.SetUpdate(Next, Delay), Is.False);
        Assert.That(program.Manager.RoundEnded(), Is.False);
    });

    [Test]
    public Task OursOnEmptyServer() => Run(() =>
    {
        using var folder = new UpdateFolder();
        using var program = new Program(folder);
        program.Pass(Moment);
        Assert.That(program.Manager.SetUpdate(Next, Delay));
        program.Pass(Delay - Moment);
        // Every minute it is said again. That does not start the time anew.
        Assert.That(program.Manager.SetUpdate(Next, Delay));
        Assert.That(program.Parts.Shutdowns, Is.Empty);

        var player = program.Join();
        program.Pass(Delay * 2);
        Assert.That(program.Parts.Shutdowns, Is.Empty, "Somebody has come.");
        program.Leave(player);
        program.Pass(Delay - Moment);
        Assert.That(program.Parts.Shutdowns, Is.Empty);

        // A newer version takes its place.
        Assert.That(program.Manager.SetUpdate("graveshift-43", Delay));
        program.Pass(Moment * 2);
        Assert.That(program.Parts.Shutdowns, Has.Count.EqualTo(1));
        Assert.That(Leaving(folder), Is.EqualTo("update graveshift-43\n"));
    });

    [Test]
    public Task OursTakenBack([Values] bool watchdogFirst, [Values] bool watchdog) => Run(() =>
    {
        using var folder = new UpdateFolder();
        using var program = new Program(folder);
        program.Pass(Moment);
        if (watchdog && watchdogFirst)
            program.Watchdog();
        Assert.That(program.Manager.SetUpdate(Next, Delay));
        if (watchdog && !watchdogFirst)
            program.Watchdog();

        Assert.That(program.Manager.ClearUpdate());
        Assert.That(program.Manager.Release, Is.Null);
        Assert.That(program.Manager.ClearUpdate(), "Once more does no harm.");
        if (watchdog)
        {
            program.Pass(OfficialDelay + Moment);
            Assert.That(program.Parts.Shutdowns, Has.Count.EqualTo(1), "What the watchdog wants stays.");
            Assert.That(Leaving(folder), Is.EqualTo("uptime\n"));
            return;
        }

        program.Pass(Delay * 3);
        Assert.That(program.Manager.RoundEnded(), Is.False);
        Assert.That(program.Parts.Shutdowns, Is.Empty);

        Assert.That(program.Manager.SetUpdate(Next, Delay));
        Assert.That(program.Manager.RoundEnded());
    });

    // Then the watchdog or the uptime decides when, but the update goes in all the same.
    [Test]
    public Task OursTogetherWithUptime() => Run(() =>
    {
        using var folder = new UpdateFolder();
        using var program = new Program(folder, uptime: 60);
        program.Pass(Moment);
        program.Pass(TimeSpan.FromMinutes(60));
        Assert.That(program.Manager.SetUpdate(Next, Delay));
        program.Pass(OfficialDelay + Moment);
        Assert.That(program.Parts.Shutdowns, Has.Count.EqualTo(1));
        Assert.That(Leaving(folder), Is.EqualTo($"update {Next}\n"));
    });

    [Test]
    [Description("If the script would not know that the end is on purpose, the server goes on, and the round after the end screen starts as always.")]
    public Task LeavingCannotBeWritten([Values] bool empty) => Run(() =>
    {
        using var folder = new UpdateFolder();
        using var program = new Program(folder);
        program.Pass(Moment);
        if (!empty)
            program.Join();
        Assert.That(program.Manager.SetUpdate(Next, Delay));
        Directory.Delete(folder.At("update"), true);

        if (empty)
            program.Pass(Delay + Moment);
        else
            Assert.That(program.Manager.RoundEnded(), Is.False);

        Assert.That(program.Failed, Is.EqualTo(new[] { Next }));
        Assert.That(program.Manager.Release, Is.Null);
        Assert.That(program.Manager.Leaving, Is.False);
        program.Pass(Delay * 2);
        Assert.That(program.Manager.RoundEnded(), Is.False);
        Assert.That(program.Parts.Shutdowns, Is.Empty);
        Assert.That(program.Failed, Has.Count.EqualTo(1));

        Directory.CreateDirectory(folder.At("update"));
        Assert.That(program.Manager.SetUpdate(Next, Delay));
        Assert.That(program.Manager.RoundEnded());
        Assert.That(Leaving(folder), Is.EqualTo($"update {Next}\n"));
    });

    [Test]
    [Description("A half-written mark would let the script end the game by force after 3 minutes.")]
    public Task NothingIsLeftOfAFailedMark() => Run(() =>
    {
        using var folder = new UpdateFolder();
        using var program = new Program(folder);
        program.Pass(Moment);
        Assert.That(program.Manager.SetUpdate(Next, Delay));
        // The last step fails: a folder is in the way.
        Directory.CreateDirectory(folder.At("update/leaving/something"));
        Assert.That(program.Manager.RoundEnded(), Is.False);
        Assert.That(Directory.GetFiles(folder.At("update"), "*", SearchOption.AllDirectories), Is.Empty);
    });

    [Test]
    [Description("The restart for uptime does not need the script, but a version on trial would lose one of its two tries.")]
    public Task UptimeWithoutMark([Values] bool trial) => Run(() =>
    {
        using var folder = new UpdateFolder();
        if (trial)
            folder.Trial();
        using var program = new Program(folder, uptime: 60);
        program.Pass(Moment);
        Directory.CreateDirectory(folder.At("update/leaving/something"));
        program.Pass(TimeSpan.FromMinutes(60));
        program.Pass(OfficialDelay + Moment);
        Assert.That(program.Parts.Shutdowns, Has.Count.EqualTo(trial ? 0 : 1));
        Assert.That(program.Failed, Is.Empty);
        if (!trial)
            return;

        Assert.That(program.Manager.RoundEnded(), Is.False);
        Directory.Delete(folder.At("update/leaving"), true);
        Assert.That(program.Manager.RoundEnded());
        Assert.That(Leaving(folder), Is.EqualTo("uptime\n"));
    });

    [Test]
    public Task FirstUpdateIsReportedOnce() => Run(() =>
    {
        using var folder = new UpdateFolder().Trial();
        folder.Write("update/trial/not-started", "");
        using var program = new Program(folder);
        Assert.That(File.Exists(folder.At("update/trial/not-started")));
        Assert.That(program.Manager.Started, Is.False);

        program.Pass(Moment);
        program.Pass(Moment);
        Assert.That(File.Exists(folder.At("update/trial/not-started")), Is.False);
        Assert.That(File.Exists(folder.At("update/trial/not-proven")), "That takes a round.");
        Assert.That(program.Manager.Started);
        Assert.That(program.FirstUpdates, Is.EqualTo(1));
    });

    [Test]
    public Task StartIsReportedAgainIfItFailed() => Run(() =>
    {
        using var folder = new UpdateFolder().Trial();
        // A folder can't be deleted like a file.
        Directory.CreateDirectory(folder.At("update/trial/not-started"));
        using var program = new Program(folder);
        program.Pass(Moment);
        Assert.That(program.FirstUpdates, Is.EqualTo(1), "The rest goes on.");

        Directory.Delete(folder.At("update/trial/not-started"));
        folder.Write("update/trial/not-started", "");
        program.Pass(Moment);
        Assert.That(File.Exists(folder.At("update/trial/not-started")), "Not with every frame.");
        program.Pass(TimeSpan.FromSeconds(10));
        Assert.That(File.Exists(folder.At("update/trial/not-started")), Is.False);
        Assert.That(program.FirstUpdates, Is.EqualTo(1));
    });
}
