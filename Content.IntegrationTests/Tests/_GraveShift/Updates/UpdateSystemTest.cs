// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Threading;
using Content.Goobstation.Common._GraveShift.Updates;
using Content.Goobstation.Server._GraveShift.Updates;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._GraveShift.Discord;
using Content.Server._GraveShift.Database;
using Content.Server.Chat.Managers;
using Content.Server.Database;
using Content.Server.ServerUpdates;
using Content.Shared.Administration;
using Moq;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._GraveShift.Updates;

/// <summary>
/// Shared set-up for the updates of the server: version 41 runs, and GitHub, the start script, the webhook, the database and the clock are
/// made up. The server never really ends.
/// </summary>
public abstract class UpdateSystemTest : ClerkTest
{
    protected static readonly UpdateVersion Running = new(41);
    protected static readonly UpdateVersion Next = new(42);
    protected static readonly UpdateVersion Later = new(43);
    protected static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);
    protected static readonly UpdateApprover Panel = new(ApproverKind.Console, "panel");

    [SidedDependency(Side.Server)] protected readonly ServerUpdateSystem Updates = default!;
    [SidedDependency(Side.Server)] protected readonly ILocalizationManager Loc = default!;

    protected readonly UpdateClock Time = new();
    protected FakeUpdateHost Host = default!;
    protected FakeReleaseSource Source = default!;
    protected FakeUpdateWebhook Webhook = default!;
    protected ReleaseMaker Maker = default!;
    protected ManagerParts Parts = default!;
    protected ServerUpdateManager Manager = default!;

    /// <summary>
    /// What the database says about itself. Null: it does not answer.
    /// </summary>
    protected DatabaseSteps? Database;

    /// <summary>
    /// What everybody on the server has heard, and what admins have heard.
    /// </summary>
    protected readonly List<string> Heard = new();
    protected readonly List<string> Staff = new();

    protected readonly List<UpdateReport> Found = new();

    private readonly Dictionary<FieldInfo, object?> _fields = new();
    private (TimeProvider Clock, IReleaseSource Source, IUpdateWebhook Webhook, IUpdateHost? Host, ReleaseKeys? Keys) _real;

    public override async Task DoSetup()
    {
        await base.DoSetup();

        Host = new FakeUpdateHost();
        Source = new FakeReleaseSource();
        Webhook = new FakeUpdateWebhook();
        Maker = new ReleaseMaker();
        Database = new DatabaseSteps(ReleaseMaker.Steps.Take(2).Select(s => s.Id).ToList(), 16);

        await Set(UpdateCVars.Webhook, FakeUpdateWebhook.Address);
        await Set(UpdateCVars.DiskLimitMb, 0);
        await Set(UpdateCVars.Watch, true);
        await Server.WaitPost(() =>
        {
            Manager = Server.ResolveDependency<ServerUpdateManager>();
            Parts = new ManagerParts(Manager, Host.Marks);
            _real = (Updates.Clock, Updates.Source, Updates.Webhook, Updates.Host, Updates.Keys);
            Updates.Clock = Time;
            Updates.Source = Source;
            Updates.Webhook = Webhook;
            Updates.Host = Host;
            Updates.Keys = Maker.Keys;
            Updates.Found += Found.Add;

            var chat = new Mock<IChatManager>();
            chat.Setup(c => c.DispatchServerAnnouncement(It.IsAny<string>(), It.IsAny<Color?>(), It.IsAny<ICommonSession?>()))
                .Callback((string text, Color? _, ICommonSession? _) => Heard.Add(text));
            chat.Setup(c => c.SendAdminAnnouncement(It.IsAny<string>(), It.IsAny<AdminFlags?>(), It.IsAny<AdminFlags?>()))
                .Callback((string text, AdminFlags? _, AdminFlags? _) => Staff.Add(text));
            Replace(chat.Object);

            var db = new Mock<IServerDbManager>();
            db.SetupGet(d => d.DatabaseIdentity).Returns(new string('d', 64));
            db.SetupGet(d => d.PostgresSettings)
                .Returns(new PostgresSettings("host", 5432, "ss14", "user", "secret", PostgresSettings.Prefer, null));
            db.Setup(d => d.GetDatabaseStepsAsync(It.IsAny<CancellationToken>()))
                .Returns(() => Database == null ? Task.FromException<DatabaseSteps>(new IOException("no answer")) : Task.FromResult(Database));
            db.Setup(d => d.GetBansAsync(It.IsAny<System.Net.IPAddress?>(),
                    It.IsAny<NetUserId?>(),
                    It.IsAny<System.Collections.Immutable.ImmutableArray<byte>?>(),
                    It.IsAny<System.Collections.Immutable.ImmutableArray<System.Collections.Immutable.ImmutableArray<byte>>?>(),
                    It.IsAny<bool>(),
                    It.IsAny<Content.Shared.Database.BanType>()))
                .Returns(() => Task.FromResult(new List<BanDef>()));
            Replace(db.Object);
        });
    }

    public override async Task DoTeardown()
    {
        if (Parts != null)
        {
            Host.Wait = Source.Wait = Task.CompletedTask;
            await Server.WaitPost(() =>
            {
                // Without a host everything is forgotten and nothing goes on.
                Updates.Host = null;
                _ = Updates.Start();
                Updates.Found -= Found.Add;
                Updates.Clock = _real.Clock;
                Updates.Source = _real.Source;
                Updates.Webhook = _real.Webhook;
                Updates.Host = _real.Host;
                Updates.Keys = _real.Keys;
                foreach (var (field, value) in _fields)
                {
                    field.SetValue(Updates, value);
                }

                Parts.Dispose();
            });
        }

        await base.DoTeardown();
        Host?.Dispose();
        Maker?.Dispose();
    }

    private void Replace<T>(T part) where T : class
    {
        var field = typeof(ServerUpdateSystem)
            .GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(f => f.FieldType == typeof(T));
        _fields.TryAdd(field, field.GetValue(Updates));
        field.SetValue(Updates, part);
    }

    #region What happens to the server

    /// <summary>
    /// The program starts, as after everything that has happened to the files before.
    /// </summary>
    protected async Task Boot()
    {
        await Server.WaitPost(() => Parts.Restart());
        await Rest();
        Assert.That(Manager.Started);
    }

    /// <summary>
    /// Waits until the updates and the bot have nothing left to do.
    /// </summary>
    protected async Task Rest()
    {
        var idle = 0;
        for (var i = 0; i < 2000 && idle < 3; i++)
        {
            await Server.WaitRunTicks(1);
            idle = Updates.IsIdle && Clerk.IsIdle ? idle + 1 : 0;
            if (idle == 0)
                await Task.Delay(1);
        }

        Assert.That(idle, Is.EqualTo(3), "The updates did not come to rest.");
    }

    /// <summary>
    /// Moves all clocks, a minute at a time, and lets the timer of the updates do what is due.
    /// </summary>
    protected async Task Wait(int minutes)
    {
        for (var i = 0; i < minutes; i++)
        {
            await Step(Minute);
        }
    }

    protected async Task Step(TimeSpan time, bool rest = true)
    {
        Time.Now += time;
        Clock.Now += time;
        await Server.WaitPost(() =>
        {
            Parts.Time += time;
            Time.Fire();
        });
        if (rest)
            await Rest();
        else
            await Server.WaitRunTicks(10);
    }

    /// <summary>
    /// The round is over, and the end screen too.
    /// </summary>
    /// <returns>Whether the server ends.</returns>
    protected async Task<bool> EndRound()
    {
        var ends = false;
        await Server.WaitPost(() => ends = Manager.RoundEnded());
        Assert.That(Parts.Shutdowns, Has.Count.EqualTo(ends ? 1 : 0));
        return ends;
    }

    #endregion

    #region What staff do

    protected void Publish(UpdateVersion version, int steps = 2, Action<JsonObject>? change = null)
    {
        var json = ReleaseMaker.Make(version.Number, steps);
        change?.Invoke(json);
        Source.Releases[version.Number] = Maker.Sign(json);
    }

    protected Task<UpdateQuestion> Ask(UpdateVersion version) => OnServer(() => Updates.Ask(version));

    /// <summary>
    /// Asks and confirms.
    /// </summary>
    protected async Task<UpdateAnswer> Install(UpdateVersion version, UpdateApprover? by = null, bool sure = false, bool rest = true)
    {
        var question = await Ask(version);
        var answer = await OnServer(() => Updates.Install(version, question.Sha256 ?? ReleaseMaker.Sum(version.Number), by ?? Panel, sure));
        if (rest)
            await Rest();
        else
            await Server.WaitRunTicks(10);
        return answer;
    }

    protected Task<UpdateAnswer> Cancel(UpdateVersion? version = null) => OnServer(() => Updates.Cancel(version, Panel));

    /// <summary>
    /// Version 42 is out, approved and ready.
    /// </summary>
    protected async Task MakeReady(UpdateApprover? by = null, int steps = 2)
    {
        Publish(Next, steps);
        await Boot();
        var answer = await Install(Next, by);
        Assert.That(answer.Done, answer.Text);
        AssertReady(Next);
    }

    #endregion

    protected UpdateReport Report(UpdateVersion version)
    {
        var report = Updates.GetReport(version);
        Assert.That(report, Is.Not.Null, $"Nothing is known about {version}.");
        return report!;
    }

    protected string Text(string id) => Loc.GetString(id);

    /// <summary>
    /// The order and the restart always belong together.
    /// </summary>
    protected void AssertReady(UpdateVersion version)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Report(version).Step, Is.EqualTo(UpdateStep.Ready), Report(version).Text);
            Assert.That(Host.Order?.Version, Is.EqualTo(version));
            Assert.That(Manager.Release, Is.EqualTo(version.ToString()));
        }
    }

    protected void AssertNoOrder()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Host.Order, Is.Null);
            Assert.That(Manager.Release, Is.Null);
            Assert.That(Host.Database, Is.Null, "The password must not stay.");
        }
    }
}
