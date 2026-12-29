// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration;
using Content.Server.Administration.Systems;
using Content.Server.Database;
using Content.Server.Discord;
using Content.Server.GameTicking;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._GraveShift.Administration;

/// <summary>
/// Links in admin help: to earlier messages in the Discord relay, and on player names. The relay is tested with a custom
/// webhook address, which is a small web server in this test.
/// </summary>
[TestFixture, TestOf(typeof(BwoinkSystem))]
public sealed class BwoinkRelayTest : GameTest
{
    private const string Guild = "111";
    private const string DiscordChannel = "222";
    private const string Token = "secretword";
    private const string LinkStart = "https://discord.com/channels/";

    [SidedDependency(Side.Server)] private BwoinkSystem _bwoink = default!;
    [SidedDependency(Side.Server)] private IServerDbManager _db = default!;
    [SidedDependency(Side.Server)] private ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private SharedMindSystem _minds = default!;
    [SidedDependency(Side.Server)] private MetaDataSystem _meta = default!;
    [SidedDependency(Side.Server)] private ILocalizationManager _loc = default!;

    private readonly List<string> _posts = new();
    private HttpListener? _listener;
    private bool _likeDiscord;
    private int _asked;
    private int _failures;
    private int _received;
    private string _address = string.Empty;
    private TaskCompletionSource? _hold;

    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
        DummyTicker = false,
        Connected = true,
        Map = PoolManager.TestStation,
    };

    [TearDown]
    public void StopListener()
    {
        _hold?.TrySetResult();
        _hold = null;
        _listener?.Close();
        _listener = null;
    }

    /// <summary>
    /// The next test gets the same server.
    /// </summary>
    [TearDown]
    public async Task ResetRelay()
    {
        await Server.WaitPost(() => _bwoink.BotRelay = BwoinkBotRelay.Off);
    }

    [Test]
    public async Task EmbedsLinkToEarlierOnes()
    {
        IgnoreInDebug();
        await StartWebhook(true);

        await Send(new string('a', 2500));
        await WaitFor(() => _posts.Count == 1, "The first message was not relayed.");
        Assert.That(_posts[0], Does.Not.Contain(LinkStart), "There is nothing to link to yet.");
        await RunTicks(20);

        // Too long for the same embed.
        await Send(new string('b', 2500));
        await WaitFor(() => _posts.Count == 2, "The second message was not relayed.");
        Assert.That(_posts[1], Does.StartWith($"**[Go to previous embed of this round]({LinkStart}{Guild}/{DiscordChannel}/1001)**\n"));
        await RunTicks(20);

        await Server.WaitPost(() => _ticker.RestartRound());
        await RunTicks(20);
        await Send("c");
        await WaitFor(() => _posts.Count == 3, "The message of the next round was not relayed.");
        Assert.That(_posts[2], Does.StartWith($"**[Go to last round's conversation with this player]({LinkStart}{Guild}/{DiscordChannel}/1002)**\n"));
    }

    [Test]
    [Description("A message without a proper answer from Discord costs neither the others their links nor its player the relay.")]
    public async Task AFailedRequestOnlyCostsItsOwnMessage()
    {
        IgnoreInDebug();
        // Someone who has left again. The relay cannot look up the made-up players of a test.
        var other = new NetUserId(Guid.NewGuid());
        await _db.UpdatePlayerRecordAsync(other, "Other", IPAddress.Loopback, null);
        await StartWebhook(true);

        // The failure is logged as an error.
        await OverrideCVar(Side.Server, RTCVars.FailureLogLevel, LogLevel.Fatal);
        _failures = 1;
        await Send("lost");
        await WaitFor(() => _failures == 0, "The first message was not relayed.");
        await RunTicks(20);
        await Send("other", other);
        await WaitFor(() => _posts.Count == 1, "The message of the other player was not relayed.");
        await RunTicks(20);

        await Server.WaitPost(() => _ticker.RestartRound());
        await RunTicks(20);
        await Send("next round", other);
        await WaitFor(() => _posts.Count == 2, "The other player's message of the next round has no embed of its own.");
        Assert.That(_posts[1], Does.StartWith($"**[Go to last round's conversation with this player]({LinkStart}{Guild}/{DiscordChannel}/1001)**\n"));
        await RunTicks(20);

        await Send("again");
        await WaitFor(() => _posts.Count == 3, "The player whose message failed is not relayed anymore.");
        Assert.That(_posts[2], Does.Contain("again").And.Not.Contain(LinkStart));
    }

    [Test]
    [Description("The webhook is silent while the Discord bot is there or will be in a moment. When the bot is away, it takes what waits.")]
    public async Task SilentWhileTheBotDoesIt()
    {
        IgnoreInDebug();
        await StartWebhook(true);
        var player = ServerSession!.UserId;

        foreach (var relay in new[] { BwoinkBotRelay.On, BwoinkBotRelay.Waiting })
        {
            await Server.WaitPost(() => _bwoink.BotRelay = relay);
            await Send("for the bot");
            await RunTicks(20);
            Assert.That(await PassToWebhook(player, "for the bot too"), Is.EqualTo(0));
            await RunTicks(20);
            Assert.That(_posts, Is.Empty, $"{relay}");
        }

        await Server.WaitPost(() => _bwoink.BotRelay = BwoinkBotRelay.Off);
        Assert.That(await PassToWebhook(player, "first", "second"), Is.EqualTo(2));
        Assert.That(_posts, Has.Count.EqualTo(1));
        Assert.That(_posts[0], Does.Contain("first\nsecond").And.Not.Contain("for the bot"));
    }

    private async Task<int> PassToWebhook(NetUserId player, params string[] lines)
    {
        Task<int>? task = null;
        await Server.WaitPost(() => task = _bwoink.PassToWebhook(player, lines, false));
        await WaitFor(() => task!.IsCompleted, "The webhook did not answer.");
        return await task!;
    }

    [Test]
    [Description("An embed that is answered only after the round has ended belongs to that round.")]
    public async Task AnAnswerAfterTheRoundCountsForThatRound([Values] bool edited)
    {
        IgnoreInDebug();
        await StartWebhook(true);

        if (edited)
        {
            await Send("a");
            await WaitFor(() => _posts.Count == 1, "The first message was not relayed.");
            await RunTicks(20);
        }

        _hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var received = _received;
        await Send("b");
        await WaitFor(() => _received == received + 1, "The message was not relayed.");
        await Server.WaitPost(() => _ticker.RestartRound());
        await RunTicks(20);
        _hold.SetResult();
        _hold = null;
        await RunTicks(20);
        Assert.That(_posts, Has.Count.EqualTo(1));

        await Send("c");
        await WaitFor(() => _posts.Count == 2, "The message of the next round went into the old embed.");
        Assert.That(_posts[1], Does.StartWith($"**[Go to last round's conversation with this player]({LinkStart}{Guild}/{DiscordChannel}/1001)**\n"));
    }

    [Test]
    [Description("Messages at the old address are not linked to after the address was changed.")]
    public async Task ANewAddressStartsWithoutLinks([Values] bool newRound, [Values] bool whileWaiting)
    {
        IgnoreInDebug();
        await StartWebhook(true);

        if (whileWaiting)
            _hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        await Send(new string('a', 2500));
        await WaitFor(() => _received == 1, "The first message was not relayed.");
        if (!whileWaiting)
            await RunTicks(20);

        await Server.WaitPost(() => Server.CfgMan.SetCVar(CCVars.DiscordAHelpWebhook, _address + "2"));
        _hold?.SetResult();
        _hold = null;
        await WaitFor(() => _asked == 2, "The new address was not asked what it is.");
        await RunTicks(20);

        if (newRound)
        {
            await Server.WaitPost(() => _ticker.RestartRound());
            await RunTicks(20);
        }

        // Too long for the same embed.
        await Send(new string('b', 2500));
        await WaitFor(() => _posts.Count == 2, "The second message was not relayed.");
        Assert.That(_posts[1], Does.Not.Contain(LinkStart));
    }

    [Test]
    public async Task AnAddressThatDoesNotAnswerLikeDiscordGetsNoLinks()
    {
        IgnoreInDebug();
        await StartWebhook(false);

        await Send(new string('a', 2500));
        await WaitFor(() => _posts.Count == 1, "The first message was not relayed.");
        await RunTicks(20);
        await Send(new string('b', 2500));
        await WaitFor(() => _posts.Count == 2, "The second message was not relayed.");
        Assert.That(_posts, Has.None.Contains(LinkStart));
    }

    [Test]
    public void TheOnCallPingLinksToTheConversation()
    {
        var data = new WebhookData { Id = "1", Token = Token, GuildId = Guild, ChannelId = DiscordChannel };
        Assert.Multiple(() =>
        {
            Assert.That(BwoinkSystem.GetOnCallText("5", data, "1001"), Does.Contain("<@&5>").And.Contain($"**[Go to ahelp]({LinkStart}{Guild}/{DiscordChannel}/1001)**"));
            Assert.That(BwoinkSystem.GetOnCallText("5", null, "1001"), Does.Contain("<@&5>").And.Not.Contain(LinkStart));
            Assert.That(BwoinkSystem.GetOnCallText("5", data, null), Does.Not.Contain(LinkStart));
            data.GuildId = null;
            Assert.That(BwoinkSystem.GetOnCallText("5", data, "1001"), Does.Not.Contain(LinkStart));
        });
    }

    [Test]
    public void AnswersAreLoggedWithoutTheAddress()
    {
        var url = $"https://example.com/api/webhooks/123/{Token}";
        var hidden = BwoinkSystem.HideAddress($"Cannot GET /api/webhooks/123/{Token}. See {url} or {Token}. Too long.", url);
        Assert.Multiple(() =>
        {
            Assert.That(hidden, Does.Not.Contain(Token).And.Not.Contain("/api/webhooks"));
            Assert.That(hidden, Does.Contain("Too long."));
            Assert.That(BwoinkSystem.HideAddress("Too long.", string.Empty), Is.EqualTo("Too long."));
        });
    }

    [Test]
    public async Task OnlyLongEnoughWordsStartANameLink()
    {
        var link = await SpawnNamed();
        Assert.That(Server.CfgMan.GetCVar(CCVars.AhelpQuickInfoStartWordSize), Is.EqualTo(4));
        Assert.That(await GetLinks("Ann hit me"), Does.Not.Contain(link), "Three letters.");
        Assert.That(await GetLinks("Quillfeather hit me"), Does.Contain(link));

        // The setting is read for every message.
        await OverrideCVar(Side.Server, CCVars.AhelpQuickInfoStartWordSize, 3);
        Assert.That(await GetLinks("Ann hit me"), Does.Contain(link), "With the setting at three.");
        await OverrideCVar(Side.Server, CCVars.AhelpQuickInfoStartWordSize, 13);
        Assert.That(await GetLinks("Quillfeather hit me"), Does.Not.Contain(link), "With the setting at thirteen.");
    }

    [Test]
    [Description("The links are for the window of admins in the game, not for Discord.")]
    public async Task TheRelayGetsNoNameLinks()
    {
        IgnoreInDebug();
        var link = await SpawnNamed();
        await StartWebhook(true);

        await Send("Quillfeather hit me");
        await WaitFor(() => _posts.Count == 1, "The message was not relayed.");
        Assert.That(_posts[0], Does.Contain("Quillfeather hit me").And.Not.Contain(link));
    }

    /// <summary>
    /// Adds a player's body with a name to look for, and returns the text of the links to it.
    /// </summary>
    private async Task<string> SpawnNamed()
    {
        var map = await Pair.CreateTestMap();
        var link = string.Empty;
        await Server.WaitAssertion(() =>
        {
            link = _loc.GetString("bwoink-message-name-link");
            var body = SEntMan.SpawnAtPosition("MobHuman", map.GridCoords);
            _meta.SetEntityName(body, "Ann Quillfeather");
            _minds.TransferTo(_minds.CreateMind(null).Owner, body);
        });
        return link;
    }

    private async Task<string> GetLinks(string message)
    {
        Task<string>? task = null;
        await Server.WaitPost(() => task = _bwoink.GenerateNameLinks(message));
        await WaitFor(() => task!.IsCompleted, "The names were not looked up.");
        return await task!;
    }

    /// <summary>
    /// Debug builds never find a player by their id (PlayerLocator), so the relay sends nothing in them.
    /// </summary>
    private static void IgnoreInDebug()
    {
#if DEBUG
        Assert.Ignore("The relay only works in Release builds.");
#endif
    }

    private async Task StartWebhook(bool likeDiscord)
    {
        _likeDiscord = likeDiscord;
        _posts.Clear();
        _asked = 0;
        _received = 0;
        _failures = 0;

        // Any free port: other tests may be running beside this one.
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            var port = ((IPEndPoint) probe.LocalEndpoint).Port;
            probe.Stop();

            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            _listener.Start();
            _ = Listen(_listener);

            // A custom address is warned about.
            await OverrideCVar(Side.Server, RTCVars.FailureLogLevel, LogLevel.Error);
            _address = $"http://127.0.0.1:{port}/hooks/{Token}";
            await OverrideCVar(Side.Server, CCVars.DiscordAHelpWebhook, _address);
        }

        await WaitFor(() => _asked == 1, "The address was not asked what it is.");
        await Task.Delay(200);
        await RunTicks(20);
    }

    private async Task Listen(HttpListener listener)
    {
        try
        {
            while (listener.IsListening)
            {
                var context = await listener.GetContextAsync().ConfigureAwait(false);
                using var reader = new System.IO.StreamReader(context.Request.InputStream, Encoding.UTF8);
                var body = await reader.ReadToEndAsync().ConfigureAwait(false);
                if (context.Request.HttpMethod != "GET")
                {
                    if (_failures > 0)
                    {
                        context.Response.Abort();
                        _failures--;
                        continue;
                    }

                    _received++;
                    if (_hold is { } hold)
                        await hold.Task.ConfigureAwait(false);
                }

                var answer = "{}";
                switch (context.Request.HttpMethod)
                {
                    case "GET" when _likeDiscord:
                        answer = $$"""{"id":"1","type":1,"guild_id":"{{Guild}}","channel_id":"{{DiscordChannel}}","token":"{{Token}}"}""";
                        break;
                    case "GET":
                        answer = "This is no webhook.";
                        break;
                    case "POST":
                        answer = $$"""{"id":"{{1001 + _posts.Count}}"}""";
                        break;
                }

                var bytes = Encoding.UTF8.GetBytes(answer);
                await context.Response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
                context.Response.Close();

                if (context.Request.HttpMethod == "GET")
                    _asked++;
                else if (context.Request.HttpMethod == "POST")
                    _posts.Add(JsonNode.Parse(body)!["embeds"]![0]!["description"]!.GetValue<string>());
            }
        }
        catch (Exception e) when (e is HttpListenerException or ObjectDisposedException)
        {
            // The test is over.
        }
    }

    private async Task Send(string text, NetUserId? player = null)
    {
        await Server.WaitPost(() =>
        {
            var user = player ?? ServerSession!.UserId;
            _bwoink.OnWebhookBwoinkTextMessage(
                new SharedBwoinkSystem.BwoinkTextMessage(user, SharedBwoinkSystem.SystemUserId, text),
                new ServerApi.BwoinkActionBody
                {
                    Text = text,
                    Username = "Tester",
                    Guid = user.UserId,
                    WebhookUpdate = true,
                    RoleName = string.Empty,
                    RoleColor = "#ffffff",
                });
        });
    }

    /// <summary>
    /// Web requests run on real time, and their answers are handled in the server's ticks.
    /// </summary>
    private async Task WaitFor(Func<bool> condition, string message)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Server.WaitRunTicks(1);
            await Task.Delay(25);
        }

        Assert.That(condition(), Is.True, message);
    }

    /// <summary>
    /// Leaves time for the answer to the last request as well.
    /// </summary>
    private async Task RunTicks(int ticks)
    {
        await Task.Delay(200);
        await RunTicksSync(ticks);
    }
}
