// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.Rounds;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Roles;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Players;
using Robust.Shared;
using Robust.Shared.Asynchronous;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// The message and the thread of each round on Discord, in a real game.
/// </summary>
[TestOf(typeof(ClerkRoundSystem))]
public sealed class ClerkRoundTest : ClerkTest
{
    private const ulong Channel = 2031;
    private const string SecretWeights = "ClerkRoundTestSecret";

    private static readonly EntProtoId SecretRule = "Secret";
    private static readonly EntProtoId TraitorRule = "Traitor";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: gamePreset
  id: ClerkRoundTestPreset
  name: extended-title
  description: extended-description

- type: weightedRandom
  id: {SecretWeights}
  weights:
    ClerkRoundTestPreset: 1
";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
        DummyTicker = false,
        InLobby = true,
    };

    [SidedDependency(Side.Server)] private readonly IGameTiming _timing = default!;
    [SidedDependency(Side.Server)] private readonly ILocalizationManager _loc = default!;
    [SidedDependency(Side.Server)] private readonly ITaskManager _tasks = default!;
    [SidedDependency(Side.Server)] private readonly ClerkRoundSystem _rounds = default!;
    [SidedDependency(Side.Server)] private readonly ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private readonly RoleSystem _roles = default!;

    private ulong _role;

    #region Helpers

    /// <summary>
    /// Makes the role for new lobbies, and gives the bot its channel for rounds.
    /// </summary>
    private async Task Open()
    {
        _role = await Discord.CreateRole("New Lobby", 0, true);
        await OnServer(async () =>
        {
            await Db.SetDiscordRoleAsync(FakeClerkDiscord.Guild, ClerkRoundSystem.LobbyRole, _role);
            return true;
        });
        await Set(ClerkCVars.RoundChannel, Channel.ToString());
        await Settle();
        await Pass(TimeSpan.FromSeconds(5));
    }

    /// <summary>
    /// Does something with the round, and lets the bot catch up.
    /// </summary>
    private async Task Do(Action work)
    {
        await Server.WaitPost(work);
        await Settle();
    }

    /// <summary>
    /// The messages of rounds, without the one with the button.
    /// </summary>
    private List<FakeMessage> Rounds() => Sent(Channel).Where(m => m.Post.Embeds.Count > 0).ToList();

    private FakeThread Thread(FakeMessage message) => Discord.Threads.Single(t => t.Id == message.Id);

    private int Pings() => Discord.Messages.Count(m => m.Versions[0].PingRole == _role);

    private static string Title(ClerkPost post) => post.Embeds.Single().Title!;

    private static string Text(ClerkPost post) => post.Embeds.Single().Text!;

    private string? Field(ClerkPost post, string name)
    {
        var title = _loc.GetString($"clerk-round-field-{name}");
        return post.Embeds.Single().Fields.SingleOrDefault(f => f.Name == title)?.Value;
    }

    private string RoundTitle(string kind, int round) => _loc.GetString($"clerk-round-title-{kind}", ("round", round.ToString()));

    private Task<DiscordMessageInfo?> Row(int round)
    {
        return OnServer(() => Db.GetDiscordMessageAsync(FakeClerkDiscord.Guild, ClerkRoundSystem.Kind, round.ToString()));
    }

    #endregion

    [Test]
    [Description("One message goes with the round from the lobby to the end. Its thread is locked in between and ends with the next lobby.")]
    public async Task NormalRound()
    {
        await Open();
        var round = _ticker.RoundId;
        var message = Rounds().Single();
        var thread = Thread(message);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Title(message.Post), Is.EqualTo(RoundTitle("lobby", round)));
            Assert.That(message.Post.PingRole, Is.EqualTo(_role));
            Assert.That(thread.Locked, Is.False);
            Assert.That(_rounds.OpenThread, Is.EqualTo(thread.Id));
            Assert.That(_ticker.RoundMessagesByBot);
        }

        ulong? open = 0;
        await Do(() =>
        {
            _ticker.StartRound();
            open = _rounds.OpenThread;
        });
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
        Assert.That(open, Is.Null, "It must not wait for Discord.");
        Assert.That(thread.Locked);

        await Pass(RoundPlan.EditPause);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Title(message.Post), Is.EqualTo(RoundTitle("running", round)));
            Assert.That(Field(message.Post, "players"), Is.EqualTo("1"));
            Assert.That(Field(message.Post, "map"), Is.Not.Null);
            Assert.That(Field(message.Post, "time"), Is.Not.Null);
            Assert.That(Field(message.Post, "roleplay"), Is.Not.Null);
            Assert.That(message.Post.PingRole, Is.Null);
            Assert.That(message.Versions.Select(v => Field(v, "mode")), Is.All.Null, "The mode is a secret.");
        }

        // As the command "throwscoreboard" does.
        await Do(() => _ticker.ShowRoundEndScoreboard());
        Assert.That(Sent(thread.Id), Is.Empty, "The summary would give the antagonists away.");

        // Seven minutes go by, so that the results from now can be told from those at the end.
        var start = _ticker.GetType().GetProperty(nameof(_ticker.RoundStartTimeSpan))!;
        await Server.WaitPost(() => start.SetValue(_ticker, _ticker.RoundStartTimeSpan - TimeSpan.FromMinutes(7)));

        await Do(() =>
        {
            _ticker.EndRound();
            open = _rounds.OpenThread;
        });
        Assert.That(open, Is.Null, "The summary comes first.");
        var summary = Sent(thread.Id).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(thread.Locked, Is.False);
            Assert.That(_rounds.OpenThread, Is.EqualTo(thread.Id));
            Assert.That(Title(summary.Post), Is.EqualTo(RoundTitle("summary", round)));
            Assert.That(Field(summary.Post, "mode"), Is.Not.Null);
            Assert.That(Field(summary.Post, "time"), Is.EqualTo("7 min"), "These are not the results of the end.");
            Assert.That(Field(summary.Post, "antagonists"), Is.Not.Null);
        }

        await Do(() => _ticker.ShowRoundEndScoreboard());
        await Pass(RoundPlan.EditPause);
        Assert.That(Sent(thread.Id), Has.Count.EqualTo(1), "One summary for each round.");
        Assert.That(Title(message.Post), Is.EqualTo(RoundTitle("over", round)));
        Assert.That(Field(message.Post, "mode"), Is.EqualTo(Field(summary.Post, "mode")));

        await Do(() =>
        {
            _ticker.RestartRound();
            open = _rounds.OpenThread;
        });
        Assert.That(open, Is.Null, "The thread ends with the new lobby.");
        await Pass(TimeSpan.FromSeconds(5));
        var next = Rounds().Last();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Rounds(), Has.Count.EqualTo(2));
            Assert.That((thread.Locked, thread.Archived), Is.EqualTo((true, true)));
            Assert.That(Text(message.Post), Is.EqualTo(_loc.GetString("clerk-round-closed")));
            Assert.That(Title(next.Post), Is.EqualTo(RoundTitle("lobby", _ticker.RoundId)));
            Assert.That(_rounds.OpenThread, Is.EqualTo(next.Id));
            Assert.That(Pings(), Is.EqualTo(1), "The last ping was only a moment ago.");
        }

        Assert.That((await Row(round))?.State, Is.EqualTo(DiscordMessageState.Closed));
        Assert.That((await Row(_ticker.RoundId))?.State, Is.EqualTo(DiscordMessageState.Open));
    }

    [Test]
    [Description("A line of the server, such as the one about an update, also gets into the locked thread of a running round.")]
    public async Task LineInTheThread()
    {
        await Do(() => _rounds.AddLine("before there is a thread"));
        await Open();
        var thread = Thread(Rounds().Single());
        await Do(() =>
        {
            // The chat of the lobby that has not arrived yet is dropped at this moment, the line is not.
            _rounds.AddLine("one");
            _ticker.StartRound();
        });
        Assert.That(thread.Locked);
        await Do(() => _rounds.AddLine("two"));
        Assert.That(Sent(thread.Id).Select(m => m.Post.Text), Is.EqualTo(new[] { "one", "two" }));
        Assert.That(Sent(thread.Id).Select(m => m.Post.PingRole), Is.All.Null);

        await ChangeState(ClerkState.Connecting);
        await Do(() => _rounds.AddLine("three"));
        await ChangeState(ClerkState.Ready);
        Assert.That(Sent(thread.Id), Has.Count.EqualTo(2), "It would come too late.");
    }

    [Test]
    [Description("The summary has the mode that was drawn, and the antagonists as numbers. No name of a player or character is anywhere.")]
    public async Task SummaryHasNoNames()
    {
        await Set(CCVars.SecretWeightPrototype, SecretWeights);
        await Open();
        await Server.AddDummySessions(5);
        await RunTicksSync(5);
        await Pair.SetAntagPreference("Traitor", true);

        var names = new List<string> { ServerSession!.Name };
        await Do(() =>
        {
            _ticker.AddGameRule(SecretRule);
            var traitors = _ticker.AddGameRule(TraitorRule);
            _ticker.ToggleReadyAll(true);
            _ticker.StartRound();
            _ticker.StartGameRule(traitors!.Value.AsNullable());
        });
        await RunTicksSync(10);

        var objectives = 0;
        await Server.WaitAssertion(() =>
        {
            Assert.That(_roles.MindIsAntagonist(ServerSession!.GetMind()), "There is no traitor.");
            var query = SEntMan.EntityQueryEnumerator<MindComponent>();
            while (query.MoveNext(out var uid, out var mind))
            {
                if (mind.CharacterName is { } name)
                    names.Add(name);
                if (_roles.MindIsAntagonist(uid))
                    objectives += mind.Objectives.Count;
            }
        });
        Assert.That(names, Has.Count.GreaterThan(1));

        await Pass(RoundPlan.EditPause);
        var mode = _loc.GetString("extended-title");
        Assert.That(Rounds().Single().Versions.Select(v => Field(v, "mode")), Is.All.Null);

        await Do(() => _ticker.EndRound());
        await Pass(RoundPlan.EditPause);
        var summary = Sent(Rounds().Single().Id).Single().Post;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Field(summary, "mode"), Does.EndWith(ClerkText.ToDiscord(mode)));
            Assert.That(Field(summary, "antagonists"), Does.Contain(": 1"));
            if (objectives > 0)
                Assert.That(Field(summary, "antagonists"), Does.Contain($"of {objectives} "));

            foreach (var post in Discord.Messages.SelectMany(m => m.Versions))
            {
                var texts = post.Embeds.SelectMany(e => new[] { e.Title, e.Text }.Concat(e.Fields.Select(f => f.Value)));
                var all = string.Join('\n', texts.Append(post.Text));
                foreach (var name in names)
                {
                    Assert.That(all, Does.Not.Contain(name).And.Not.Contain(ClerkText.ToDiscord(name)));
                }
            }
        }
    }

    [Test]
    [Description("A lobby whose round never began goes on in the same message and thread, with the next number and without a ping.")]
    public async Task FailedStart()
    {
        await Open();
        var first = _ticker.RoundId;
        var message = Rounds().Single();

        // This is how a start ends that fails.
        await Do(() => _ticker.RestartRound());
        var second = _ticker.RoundId;
        Assert.That(second, Is.Not.EqualTo(first));
        Assert.That(_rounds.OpenThread, Is.EqualTo(message.Id));

        await Pass(RoundPlan.EditPause);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Rounds(), Is.EqualTo(new[] { message }));
            Assert.That(Title(message.Post), Is.EqualTo(RoundTitle("lobby", second)));
            Assert.That(Discord.Threads, Has.Count.EqualTo(1));
            Assert.That(Pings(), Is.EqualTo(1));
        }

        Assert.That((await Row(first))?.State, Is.EqualTo(DiscordMessageState.Closed));
        Assert.That((await Row(second))?.Thread, Is.EqualTo(message.Id));
    }

    [Test]
    [Description("Restarts in the middle of rounds do not ping again and again. After the pause the next lobby does.")]
    public async Task TwoRestartsOnePing()
    {
        await Open();
        for (var i = 0; i < 2; i++)
        {
            await Do(() => _ticker.StartRound());
            await Pass(RoundPlan.EditPause);
            await Do(() => _ticker.RestartRound());
            await Pass(TimeSpan.FromSeconds(5));
        }

        Assert.That(Rounds(), Has.Count.EqualTo(3));
        Assert.That(Rounds().Take(2).Select(m => Text(m.Post)), Is.All.EqualTo(_loc.GetString("clerk-round-ended-early")));
        Assert.That(Pings(), Is.EqualTo(1));

        await Do(() => _ticker.StartRound());
        await Pass(TimeSpan.FromMinutes(30));
        await Do(() => _ticker.RestartRound());
        await Pass(TimeSpan.FromSeconds(5));
        Assert.That(Pings(), Is.EqualTo(2));
    }

    [Test]
    [Description("The bot gets its channel in the middle of a round: a message without a ping, and a thread that is locked at once.")]
    public async Task ArrivesInTheMiddle()
    {
        await Server.WaitPost(() => _ticker.StartRound());
        await Open();

        var message = Rounds().Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Title(message.Post), Is.EqualTo(RoundTitle("running", _ticker.RoundId)));
            Assert.That(Thread(message).Locked);
            Assert.That(_rounds.OpenThread, Is.Null);
            Assert.That(Pings(), Is.Zero);
        }

        // A new login makes nothing twice.
        await ChangeState(ClerkState.Connecting);
        await ChangeState(ClerkState.Ready);
        Assert.That(Rounds(), Is.EqualTo(new[] { message }));
    }

    [Test]
    [Description("What was left open by a restart of the server is ended. A round that was over already keeps its message. The last ping still counts.")]
    public async Task Leftovers()
    {
        const int crashed = 900_001;
        const int over = 900_002;
        foreach (var number in new[] { crashed, over })
        {
            var message = await Discord.Send(Channel, new ClerkPost("old"));
            var thread = await Discord.OpenThread(Channel, "old", message);
            await OnServer(async () =>
            {
                await Db.SaveDiscordMessageAsync(new DiscordMessageInfo(FakeClerkDiscord.Guild, ClerkRoundSystem.Kind, number.ToString())
                {
                    Channel = Channel,
                    Message = message,
                    Thread = thread,
                    Round = number,
                    Pinged = true,
                    LastHandled = number == over ? message : null,
                }, Clock.Now);
                return true;
            });
        }

        await Open();
        var old = Discord.Messages.Where(m => m.Versions[0].Text == "old").ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Title(old[0].Post), Is.EqualTo(RoundTitle("early", crashed)));
            Assert.That(old[1].Post.Text, Is.EqualTo("old"));
            Assert.That(old.Select(m => (Thread(m).Locked, Thread(m).Archived)), Is.All.EqualTo((true, true)));
            Assert.That(Title(Rounds().Last().Post), Is.EqualTo(RoundTitle("lobby", _ticker.RoundId)));
            Assert.That(Pings(), Is.Zero, "The last ping was only a moment ago.");
        }

        Assert.That((await Row(crashed))?.State, Is.EqualTo(DiscordMessageState.Closed));
        Assert.That((await Row(over))?.State, Is.EqualTo(DiscordMessageState.Closed));
    }

    [Test]
    [Description("A deleted message comes back with a new thread and without a ping. Without its thread, a round gets its summary in the channel.")]
    public async Task Deleted()
    {
        await Open();
        var first = Rounds().Single();
        first.Deleted = true;
        await Do(() => _ticker.StartRound());
        await Pass(RoundPlan.EditPause);

        var second = Rounds().Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(second.Id, Is.Not.EqualTo(first.Id));
            Assert.That(Thread(first).Archived);
            Assert.That(Thread(second).Locked);
            Assert.That(Pings(), Is.EqualTo(1));
        }

        Thread(second).Deleted = true;
        await Do(() => _ticker.EndRound());
        Assert.That(Title(Rounds().Last().Post), Is.EqualTo(RoundTitle("summary", _ticker.RoundId)));
        Assert.That(_rounds.OpenThread, Is.Null);
    }

    [Test]
    [Description("An empty server is paused and has no ticks. The message still says so, and an end of the round arrives too.")]
    public async Task EmptyServer()
    {
        await Open();
        await Do(() => _ticker.StartRound());
        await Pass(RoundPlan.EditPause);
        var message = Rounds().Single();
        Assert.That(Text(message.Post), Is.EqualTo(_loc.GetString("clerk-round-running")));

        var name = ServerSession!.Name;
        await Set(CVars.GameAutoPauseEmpty, true);
        await Client.WaitPost(() => ((IClientNetManager) Client.NetMan).ClientDisconnect("For testing"));
        await RunTicksSync(10);
        await Settle();
        Assert.That(_timing.Paused);

        // From here on without a single tick, as on a paused server.
        var tick = _timing.CurTick;
        async Task WaitFor(Func<bool> done, string text)
        {
            Clock.Now += RoundPlan.EditPause;
            await Server.WaitPost(() => _ = Clerk.Beat());
            for (var i = 0; i < 1000 && !(done() && Clerk.IsIdle); i++)
            {
                await Server.WaitPost(_tasks.ProcessPendingTasks);
                await Task.Delay(1);
            }

            Assert.That(done(), text);
        }

        await WaitFor(() => Text(message.Post) == _loc.GetString("clerk-round-empty"), "The message does not say that nobody is there.");
        Assert.That(Field(message.Post, "players"), Is.EqualTo("0"));

        await Server.WaitPost(() => _ticker.EndRound());
        await WaitFor(() => Text(message.Post) == _loc.GetString("clerk-round-over-empty"), "The end of the round did not arrive.");
        Assert.That(Sent(message.Id), Has.Count.EqualTo(1), "There is no summary.");
        Assert.That(_timing.CurTick, Is.EqualTo(tick), "The server was not standing still.");

        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => ((IClientNetManager) Client.NetMan).ClientConnect(null!, 0, name));
        await RunTicksSync(20);
        await Pass(RoundPlan.EditPause);
        Assert.That(Text(message.Post), Is.EqualTo(_loc.GetString("clerk-round-over")));
    }

    [Test]
    [Description("The button gives the role and takes it back. A role that the owner chose is not handed out.")]
    public async Task LobbyButton()
    {
        await Open();
        var button = Sent(Channel).Single(m => m.Post.Buttons.Count > 0).Post.Buttons.Single();

        var given = await Click(Stranger, button.Id, Channel);
        Assert.That(given.Text, Is.EqualTo(_loc.GetString("clerk-lobby-role-given")));
        Assert.That(Discord.Members[Stranger].Roles, Does.Contain(_role));

        Clock.Now += TimeSpan.FromSeconds(5);
        var taken = await Interact(new FakeInteraction(Discord)
        {
            User = Stranger,
            Channel = Channel,
            Kind = ClerkInteractionKind.Button,
            Route = button.Id,
            Roles = Discord.Members[Stranger].Roles,
        });
        Assert.That(taken.Text, Is.EqualTo(_loc.GetString("clerk-lobby-role-taken")));
        Assert.That(Discord.Members[Stranger].Roles, Does.Not.Contain(_role));

        var own = await Discord.CreateRole("Night Watch", 0, true);
        await Set(CCVars.DiscordRoundEndRoleWebhook, own.ToString());
        Clock.Now += TimeSpan.FromSeconds(5);
        var refused = await Click(Stranger, button.Id, Channel);
        Assert.That(refused.Text, Is.EqualTo(_loc.GetString("clerk-lobby-panel-staff")));
        Assert.That(Discord.Members[Stranger].Roles, Is.Empty);
    }
}
