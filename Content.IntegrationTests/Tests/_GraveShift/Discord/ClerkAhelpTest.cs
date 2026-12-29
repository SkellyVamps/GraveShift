// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Ahelp;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Systems;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Utility;
using Robust.UnitTesting;
using ClientBwoinkSystem = Content.Client.Administration.Systems.BwoinkSystem;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// Shared set-up: the test player is no staff, and somebody on Discord is.
/// </summary>
public abstract class ClerkAhelpTestBase : ClerkTest
{
    protected const ulong AhelpChannel = 2021;
    protected const ulong StaffRole = 3021;
    protected const string StaffName = "Tes[t]er";
    protected const string StaffTitle = "Night Shift";

    /// <summary>
    /// A staff member on Discord whose account is not in the game.
    /// </summary>
    protected const ulong Staff = Stranger;

    [SidedDependency(Side.Server)] protected readonly BwoinkSystem Bwoink = default!;
    [SidedDependency(Side.Server)] protected readonly ServerGameTicker Ticker = default!;
    [SidedDependency(Side.Server)] protected readonly ILocalizationManager Loc = default!;

    /// <summary>
    /// What the client of the test player got, without what they wrote themselves.
    /// </summary>
    protected readonly List<SharedBwoinkSystem.BwoinkTextMessage> Received = new();

    protected NetUserId StaffAccount;

    private EventHandler<SystemChangedArgs>? _onLoaded;

    protected async Task Open()
    {
        await SetRights(AdminFlags.None);
        await MakeStaff();
        Received.Clear();

        // The systems of the client are made anew with each connection.
        void Listen(ClientBwoinkSystem system)
        {
            system.OnBwoinkTextMessageRecieved += (_, message) =>
            {
                if (message.TrueSender != message.UserId && message.TrueSender != SharedBwoinkSystem.SystemUserId)
                    Received.Add(message);
            };
        }

        _onLoaded = (_, args) =>
        {
            if (args.System is ClientBwoinkSystem system)
                Listen(system);
        };
        await Client.WaitPost(() =>
        {
            Client.EntMan.EntitySysManager.SystemLoaded += _onLoaded;
            Listen(Client.System<ClientBwoinkSystem>());
        });

        await Set(CCVars.DiscordAhelpMention, StaffRole.ToString());
        await Set(ClerkCVars.AhelpChannel, AhelpChannel.ToString());
        await ChangeState(ClerkState.Ready);
        await Pass(TimeSpan.FromSeconds(5));
        Assert.That(Bwoink.BotRelay, Is.EqualTo(BwoinkBotRelay.On));
    }

    public override async Task DoTeardown()
    {
        if (_onLoaded != null)
            await Client.WaitPost(() => Client.EntMan.EntitySysManager.SystemLoaded -= _onLoaded);
        await base.DoTeardown();
    }

    private async Task MakeStaff()
    {
        var account = StaffAccount = await AddAccount(StaffName);
        await OnServer(async () =>
        {
            await Db.AddAdminAsync(new Admin
            {
                UserId = account,
                Title = StaffTitle,
                Flags = AdminFlagsHelper.FlagsToNames(AdminFlags.Adminhelp | AdminFlags.Ban).Select(f => new AdminFlag { Flag = f }).ToList(),
            });
            await Db.AddDiscordLinkAsync(Staff, account, Player, "test", Clock.Now);
            await Db.ConfirmDiscordRightsAsync(account, Staff, Clock.Now);
            return true;
        });
    }

    protected async Task<NetUserId> AddAccount(string name)
    {
        var account = new NetUserId(Guid.NewGuid());
        MadeAccounts.Add(account);
        await OnServer(async () =>
        {
            await Db.UpdatePlayerRecordAsync(account, name, IPAddress.Loopback, null);
            return true;
        });
        return account;
    }

    /// <summary>
    /// The test player writes in the window for admin help, in their own conversation or as staff in that of somebody else.
    /// </summary>
    protected async Task Ask(string text, NetUserId? player = null, bool adminOnly = false)
    {
        await Client.WaitPost(() => Client.System<ClientBwoinkSystem>().Send(player ?? Player, text, true, adminOnly));
        await RunTicksSync(10);
        await Settle();
    }

    /// <summary>
    /// Somebody writes in a thread, and the client had time to hear of it.
    /// </summary>
    protected async Task<ClerkMessage> Reply(ulong thread, string text, ulong user = Staff, bool attachments = false)
    {
        var message = await Say(user, thread, text, attachments);
        await RunTicksSync(10);
        return message;
    }

    protected List<string> Texts(ulong thread) => Sent(thread).Select(m => m.Post.Text).ToList();

    protected string PlayerLine(string text)
    {
        return $"**[Game] {ClerkText.ToDiscord(ServerSession!.Name)}:** {ClerkText.ToDiscord(text)}";
    }

    protected static string StaffLine(string text, bool secret = false)
    {
        return $"**[Discord] [{StaffTitle}] {ClerkText.ToDiscord(StaffName)}{(secret ? " (staff only)" : "")}:** {ClerkText.ToDiscord(text)}";
    }

    protected string Hint(string id, ulong user = Staff) => $"<@{user}> {Loc.GetString(id)}";

    protected List<string> ReceivedTexts() => Received.Select(m => FormattedMessage.RemoveMarkupOrThrow(m.Text).Trim()).ToList();

    protected static string ReceivedLine(string text) => $"[Discord] [{StaffTitle}] {StaffName}: {text}";

    protected Task<List<AhelpOutboxLine>> Outbox() => OnServer(() => Db.GetAhelpOutboxAsync());

    protected Task<List<LateAhelpAnswer>> LateAnswers(NetUserId player) => OnServer(() => Db.GetLateAhelpAnswersAsync(player));

    protected bool IsWritten(ClerkMessage message) => Discord.Written.Any(m => m.Id == message.Id);

    protected FakeMessage Starter(FakeThread thread) => Discord.Messages.Single(m => m.Channel == AhelpChannel && m.Id == thread.Id);
}

/// <summary>
/// Admin help on Discord: from the game to a thread and back.
/// </summary>
[TestOf(typeof(ClerkAhelpSystem))]
public sealed class ClerkAhelpTest : ClerkAhelpTestBase
{
    private readonly List<string> _posts = new();
    private readonly Dictionary<string, string> _embeds = new();
    private volatile bool _webhookDown;
    private HttpListener? _listener;
    private bool _asked;

    [TearDown]
    public void StopListener()
    {
        _listener?.Close();
        _listener = null;
    }

    /// <summary>
    /// Sets a webhook for admin help, which is a small web server in this test. What it gets is in <see cref="_posts"/>, and what
    /// can be read there in the end in <see cref="_embeds"/>. Like Discord it refuses texts that are too long.
    /// </summary>
    private async Task StartWebhook()
    {
        // Any free port: other tests may be running beside this one.
        int port;
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            port = ((IPEndPoint) probe.LocalEndpoint).Port;
        }

        lock (_posts)
        {
            _posts.Clear();
            _embeds.Clear();
            _webhookDown = false;
            _asked = false;
        }

        _listener = new HttpListener();
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        _listener.Start();
        _ = Listen(_listener);

        // A custom address is warned about.
        await OverrideCVar(Side.Server, RTCVars.FailureLogLevel, LogLevel.Error);
        await Set(CCVars.DiscordAHelpWebhook, $"http://127.0.0.1:{port}/hook");
        await WaitFor(() => _asked, "The address was not asked what it is.");
    }

    private async Task Listen(HttpListener listener)
    {
        try
        {
            while (listener.IsListening)
            {
                var context = await listener.GetContextAsync().ConfigureAwait(false);
                using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
                var body = await reader.ReadToEndAsync().ConfigureAwait(false);
                var answer = Encoding.UTF8.GetBytes(Answer(context, body));
                await context.Response.OutputStream.WriteAsync(answer).ConfigureAwait(false);
                context.Response.Close();
            }
        }
        catch (Exception e) when (e is HttpListenerException or ObjectDisposedException)
        {
            // The test is over.
        }
    }

    private string Answer(HttpListenerContext context, string body)
    {
        lock (_posts)
        {
            var method = context.Request.HttpMethod;
            if (method == "GET")
            {
                _asked = true;
                return "This is no webhook.";
            }

            var text = JsonNode.Parse(body)!["embeds"]![0]!["description"]!.GetValue<string>();
            if (_webhookDown || text.Length > 4096)
            {
                context.Response.StatusCode = _webhookDown ? 503 : 400;
                return "{}";
            }

            _posts.Add(body);
            var id = method == "PATCH" ? context.Request.Url!.Segments[^1] : $"{1001 + _embeds.Count}";
            _embeds[id] = text;
            return $$"""{"id":"{{id}}"}""";
        }
    }

    private string ReadWebhook()
    {
        lock (_posts)
        {
            return string.Join('\n', _embeds.Values);
        }
    }

    private List<string> Posts()
    {
        lock (_posts)
        {
            return _posts.ToList();
        }
    }

    private async Task WaitFor(Func<bool> done, string message)
    {
        for (var i = 0; i < 500; i++)
        {
            if (done())
                return;

            await RunTicksSync(1);
            await Task.Delay(10);
        }

        Assert.Fail(message);
    }

    private async Task Leave()
    {
        await Client.ExecuteCommand("disconnect");
        await Pair.ReallyBeIdle();
        await Settle();
    }

    private async Task ComeBack(string name)
    {
        await Client.WaitIdleAsync();
        await Server.WaitIdleAsync();
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => ((IClientNetManager) Client.NetMan).ClientConnect(null!, 0, name));
        await Pair.ReallyBeIdle(30);
        await Settle();
        await RunTicksSync(10);
    }

    [Test]
    [Description("The first line opens a thread and pings staff once. The text of a player is only text.")]
    public async Task LinesOfThePlayer()
    {
        await Open();
        const string text = @"Help *me* @everyone <@1002> \ [x](https://example.com)";
        await Ask(text);

        var thread = Discord.Threads.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(thread.Parent, Is.EqualTo(AhelpChannel));
            Assert.That(thread.Name, Is.EqualTo($"{ServerSession!.Name}, round {Ticker.RoundId}"));
            Assert.That(Texts(thread.Id), Is.EqualTo(new[] { PlayerLine(text) }));
            Assert.That(Sent(thread.Id)[0].Post.PingRole, Is.EqualTo(StaffRole));
            Assert.That(Sent(AhelpChannel).Single().Post.Buttons, Has.Count.EqualTo(1));
        }

        await Ask("Hello?");
        Assert.That(Texts(thread.Id), Is.EqualTo(new[] { PlayerLine(text), PlayerLine("Hello?") }));
        Assert.That(Discord.Messages.Count(m => m.Post.PingRole != null), Is.EqualTo(1), "Staff were pinged again.");
        Assert.That(Discord.Threads, Has.Count.EqualTo(1));
        Assert.That(await Outbox(), Is.Empty);
    }

    [Test]
    [Description("The answer arrives once with title and name, and the bot posts it once in the place of the original.")]
    public async Task AnswersOfStaff()
    {
        await Open();
        await Ask("Help");
        var thread = Discord.Threads.Single().Id;

        const string text = @"[x] \ [bold]no[/bold]";
        var message = await Reply(thread, text);
        Assert.That(ReceivedTexts(), Is.EqualTo(new[] { ReceivedLine(text) }));
        Assert.That(Texts(thread), Is.EqualTo(new[] { PlayerLine("Help"), StaffLine(text) }));
        Assert.That(IsWritten(message), Is.False, "The original is still there.");

        // Other channels are left alone, and so is the one that the threads hang in.
        Discord.Write(Staff, OtherChannel, "This is no conversation");
        Discord.Write(Staff, AhelpChannel, "Neither is this");
        await Settle();
        await RunTicksSync(10);
        Assert.That(Received, Has.Count.EqualTo(1));
        Assert.That(Sent(OtherChannel), Is.Empty);
        Assert.That(Sent(AhelpChannel), Has.Count.EqualTo(1));
    }

    [Test]
    [Description("The name that hides staff from players works here too, but staff on Discord see who it was.")]
    public async Task HiddenNames()
    {
        await Open();
        await Set(CCVars.AdminAhelpOverrideClientName, "Somebody");
        await Ask("Help");
        var thread = Discord.Threads.Single().Id;
        await Reply(thread, "Hello");
        Assert.That(ReceivedTexts().Single(), Does.Contain("Somebody").And.Not.Contain(StaffName));
        Assert.That(Texts(thread).Last(), Is.EqualTo(StaffLine("Hello")));
    }

    [Test]
    [Description("Lines with // never reach the player. With the mark inside a line nothing is sent at all.")]
    public async Task NotesForStaff()
    {
        await Open();
        await Ask("Help");
        var thread = Discord.Threads.Single().Id;

        await Reply(thread, "// first\nhello\nthere\n> // quoted\n//last");
        Assert.That(ReceivedTexts(), Is.EqualTo(new[] { ReceivedLine("hello there") }));
        Assert.That(Texts(thread).Skip(1), Is.EqualTo(new[]
        {
            StaffLine("first", secret: true),
            StaffLine("hello there"),
            StaffLine("quoted last", secret: true),
        }));

        var refused = await Reply(thread, "hello // he is lying");
        Assert.That(Received, Has.Count.EqualTo(1));
        Assert.That(Texts(thread).Last(), Is.EqualTo(Hint("clerk-ahelp-mixed-mark")));
        Assert.That(IsWritten(refused));
    }

    [Test]
    [Description("Only linked staff who have confirmed their link get through. The others hear why, but not each time.")]
    public async Task WhoMayAnswer()
    {
        await Open();
        await Ask("Help");
        var thread = Discord.Threads.Single().Id;
        const ulong nobody = 1003;

        await Reply(thread, "one", nobody);
        var refused = await Reply(thread, "two", nobody);
        Assert.That(Texts(thread).Skip(1), Is.EqualTo(new[] { Hint("clerk-ahelp-need-link", nobody) }));
        Assert.That(IsWritten(refused));

        await LinkPlayer(confirm: false);
        await Reply(thread, "three", PlayerDiscord);
        Assert.That(Texts(thread).Last(), Is.EqualTo(Hint("clerk-ahelp-denied", PlayerDiscord)));

        await SetRights(AdminFlags.Adminhelp);
        await Reply(thread, "four", PlayerDiscord);
        Assert.That(Texts(thread).Last(), Is.EqualTo(Hint("clerk-ahelp-need-confirm", PlayerDiscord)));

        Clock.Now += TimeSpan.FromMinutes(11);
        await Reply(thread, "five", nobody);
        Assert.That(Texts(thread).Last(), Is.EqualTo(Hint("clerk-ahelp-need-link", nobody)));
        Assert.That(Texts(thread), Has.Count.EqualTo(5));
        Assert.That(Received, Is.Empty);
    }

    [Test]
    [Description("Staff who are banned from the game can neither answer nor close a conversation.")]
    public async Task BannedStaff()
    {
        await Open();
        await Ask("Help");
        var thread = Discord.Threads.Single();
        await Ban(StaffAccount);
        var refused = await Reply(thread.Id, "Hello");
        Assert.That(Received, Is.Empty);
        Assert.That(IsWritten(refused));
        Assert.That(Texts(thread.Id).Last(), Is.EqualTo(Hint("clerk-banned")));

        var click = await Click(Staff, Starter(thread).Post.Buttons.Single().Id, AhelpChannel);
        Assert.That(click.Text, Is.EqualTo(Loc.GetString("clerk-banned")));
        Assert.That(thread.Archived, Is.False);
    }

    [Test]
    [Description("Somebody who is connected but not in the game yet reads an answer once, when they are.")]
    public async Task PlayerOnTheWay()
    {
        await Open();
        await Ask("Help");
        var thread = Discord.Threads.Single().Id;
        var (player, name) = (Player, ServerSession!.Name);

        // Only the state, without what the game does at a new login. The engine keeps the method to itself.
        var setStatus = ServerSession!.GetType().GetMethod("SetStatus")!;
        await Server.WaitPost(() => setStatus.Invoke(ServerSession, [SessionStatus.Connected]));
        await Reply(thread, "one");
        await Server.WaitPost(() => setStatus.Invoke(ServerSession, [SessionStatus.InGame]));
        Assert.That(Received, Is.Empty, "It comes again later.");
        Assert.That(await LateAnswers(player), Has.Count.EqualTo(1));
        Assert.That(Texts(thread).Last(), Is.EqualTo(Loc.GetString("clerk-ahelp-on-the-way", ("name", ClerkText.ToDiscord(name)))));

        await Leave();
        await ComeBack(name);
        Assert.That(Received, Has.Count.EqualTo(1));
        Assert.That(await LateAnswers(player), Is.Empty);
    }

    [TestCase(ClerkErrorKind.Forbidden)]
    [TestCase(ClerkErrorKind.Rejected)]
    [Description("If the post with the ping does not arrive, the next try pings.")]
    public async Task PingIsNotLost(ClerkErrorKind kind)
    {
        await Open();
        await OverrideCVar(Side.Server, RTCVars.FailureLogLevel, LogLevel.Error);

        // The first one is the message in the channel.
        var sent = 0;
        Discord.Fail = method => method == nameof(IClerkDiscord.Send) && ++sent == 2 ? new ClerkException(kind, "No.") : null;
        await Ask("Help");
        await Pass(TimeSpan.FromSeconds(61));
        Assert.That(Discord.Messages.Count(m => m.Post.PingRole == StaffRole), Is.EqualTo(1));
        Assert.That(Texts(Discord.Threads.Single().Id), Has.Count.EqualTo(1).And.All.EndsWith(PlayerLine("Help")));
    }

    [Test]
    [Description("The bot loses a right before the ping arrives, so it does not count as done when the webhook takes over.")]
    public async Task WebhookRings()
    {
#if DEBUG
        Assert.Ignore("The relay only works in Release builds.");
#endif
        await Open();
        await StartWebhook();
        var sent = 0;
        Discord.Fail = method =>
        {
            if (method != nameof(IClerkDiscord.Send) || ++sent != 2)
                return null;

            Discord.Channels[AhelpChannel] = new ClerkChannelCheck(true, ClerkChannelKind.Text, "help", ClerkPermissions.ViewChannel);
            return new ClerkException(ClerkErrorKind.Forbidden, "No.");
        };
        await Ask("Help");
        await Pass(TimeSpan.FromSeconds(5));
        await WaitFor(() => ReadWebhook().Contains("Help"), "The webhook did not get the line.");
        var row = await OnServer(() => Db.GetDiscordMessageAsync(FakeClerkDiscord.Guild, ClerkAhelpSystem.Kind, ClerkAhelpSystem.MakeKey(Player, Ticker.RoundId)));
        Assert.That(row?.Pinged, Is.False);
    }

    [Test]
    [Description("If requests fail for a long time while the bot is connected, it still tries once a minute. The link to the last conversation is not lost.")]
    public async Task DiscordFails()
    {
        await Open();
        await OverrideCVar(Side.Server, RTCVars.FailureLogLevel, LogLevel.Error);
        const ulong last = 777;
        await OnServer(async () =>
        {
            await Db.SaveDiscordMessageAsync(new DiscordMessageInfo(FakeClerkDiscord.Guild, ClerkAhelpSystem.Kind, ClerkAhelpSystem.MakeKey(Player, 999_999))
            {
                Channel = AhelpChannel,
                Message = last,
                Thread = last,
                State = DiscordMessageState.Closed,
            }, Clock.Now);
            return true;
        });

        Discord.Fail = method => method == nameof(IClerkDiscord.OpenThread) ? new ClerkException(ClerkErrorKind.Unreachable, "Not now.") : null;
        await Ask("Help");
        for (var i = 0; i < 60; i++)
        {
            await Pass(TimeSpan.FromSeconds(15));
        }

        Discord.Fail = null;
        for (var i = 0; i < 6; i++)
        {
            await Pass(TimeSpan.FromSeconds(15));
        }

        var texts = Texts(Discord.Threads.Single().Id);
        Assert.That(texts, Has.Count.EqualTo(2));
        Assert.That(texts[0], Is.EqualTo(Loc.GetString("clerk-ahelp-previous", ("thread", $"<#{last}>"))));
        Assert.That(texts[1], Does.EndWith(PlayerLine("Help")));
    }

    [Test]
    [Description("One player can't fill the queue without end. Staff read that something was left out, and later lines arrive again.")]
    public async Task TooMuch()
    {
        await Open();
        await Set(CCVars.AhelpRateLimitCount, 10_000);
        await Ask("Help");
        var thread = Discord.Threads.Single().Id;
        await ChangeState(ClerkState.Connecting);
        await Client.WaitPost(() =>
        {
            for (var i = 0; i < 60; i++)
            {
                Client.System<ClientBwoinkSystem>().Send(Player, new string('a', 10_000), true, false);
            }
        });
        await RunTicksSync(20);
        await Settle();

        // Without a limit it would be 360,000 characters.
        var waiting = await Outbox();
        Assert.That(waiting.Sum(line => line.Text.Length), Is.InRange(190_000, 200_000));
        Assert.That(waiting.Max(line => line.Text.Length), Is.LessThanOrEqualTo(1900));

        await ChangeState(ClerkState.Ready);
        await Pass(TimeSpan.FromSeconds(5));
        await WaitFor(() => Texts(thread).Last().StartsWith("That was too much paper."), "Nobody says that something was left out.");
        await Settle();
        Assert.That(await Outbox(), Is.Empty);
        await Ask("Sorry");
        Assert.That(Texts(thread).Last(), Is.EqualTo(PlayerLine("Sorry")));
    }

    [Test]
    [Description("When staff close a conversation, they need not wait for a flood from the player.")]
    public async Task CloseDuringFlood()
    {
        await Open();
        await Set(CCVars.AhelpRateLimitCount, 10_000);
        await Ask("Help");
        var thread = Discord.Threads.Single();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Discord.Wait = method => method == nameof(IClerkDiscord.Send) ? gate.Task : Task.CompletedTask;
        await Client.WaitPost(() =>
        {
            for (var i = 0; i < 30; i++)
            {
                Client.System<ClientBwoinkSystem>().Send(Player, $"line {i}", true, false);
            }
        });
        await RunTicksSync(20);
        Discord.Interact(new FakeInteraction(Discord)
        {
            User = Staff,
            Channel = AhelpChannel,
            Kind = ClerkInteractionKind.Button,
            Route = Starter(thread).Post.Buttons.Single().Id,
        });
        for (var i = 0; i < 30; i++)
        {
            await RunTicksSync(1);
            await Task.Delay(5);
        }

        gate.SetResult();
        await Settle();
        Assert.That(thread.Archived);
        Assert.That(Texts(thread.Id), Is.EqualTo(new[]
        {
            PlayerLine("Help"),
            PlayerLine("line 0"),
            Loc.GetString("clerk-ahelp-left-out", ("count", 29)),
            Loc.GetString("clerk-ahelp-closed", ("name", ClerkText.ToDiscord(StaffName))),
        }));
        Assert.That(await Outbox(), Is.Empty);
    }

    [Test]
    [Description("A lot waits when the webhook takes over. Everything arrives in texts that Discord takes, also if the webhook fails at first.")]
    public async Task MuchForTheWebhook()
    {
#if DEBUG
        Assert.Ignore("The relay only works in Release builds.");
#endif
        await Open();
        await Set(CCVars.AhelpRateLimitCount, 10_000);
        await StartWebhook();
        await OverrideCVar(Side.Server, RTCVars.FailureLogLevel, LogLevel.Fatal);
        await ChangeState(ClerkState.Connecting);
        await Ask(new string('a', 6000));
        await Client.WaitPost(() =>
        {
            for (var i = 0; i < 60; i++)
            {
                Client.System<ClientBwoinkSystem>().Send(Player, $"line {i} {new string('b', 100)}", true, false);
            }
        });
        await RunTicksSync(20);
        await Settle();
        var count = (await Outbox()).Count;
        Assert.That(count, Is.EqualTo(64));

        _webhookDown = true;
        await Pass(TimeSpan.FromSeconds(70));
        for (var i = 0; i < 50; i++)
        {
            await RunTicksSync(1);
            await Task.Delay(10);
        }

        Assert.That(await Outbox(), Has.Count.EqualTo(count), "Nobody has them.");

        _webhookDown = false;
        await Pass(TimeSpan.FromSeconds(61));
        await WaitFor(() => ReadWebhook().Contains("line 59 "), "The webhook did not get the last line.");
        await RunTicksSync(10);
        await Settle();
        var text = ReadWebhook();
        Assert.That(text.Split('*').SelectMany(t => t.Split("b")).Sum(t => t.Contains("aaaa") ? t.Count(c => c == 'a') : 0), Is.EqualTo(6000));
        for (var i = 0; i < 60; i++)
        {
            Assert.That(text.Split($" line {i} b"), Has.Length.EqualTo(2), $"Line {i} must be there once.");
        }

        // The relay deletes them after the webhook has answered, on a thread that Settle does not know.
        for (var i = 0; i < 100 && (await Outbox()).Count > 0; i++)
        {
            await RunTicksSync(1);
            await Task.Delay(10);
        }

        Assert.That(await Outbox(), Is.Empty);
        Assert.That(Discord.Threads, Is.Empty);
    }

    [Test]
    [Description("A message with a picture stays, and the words are passed on.")]
    public async Task Pictures()
    {
        await Open();
        await Ask("Help");
        var thread = Discord.Threads.Single().Id;

        var both = await Reply(thread, "Look", attachments: true);
        Assert.That(ReceivedTexts(), Is.EqualTo(new[] { ReceivedLine("Look") }));
        Assert.That(IsWritten(both));
        Assert.That(Texts(thread).Skip(1), Is.EquivalentTo(new[] { StaffLine("Look"), Hint("clerk-ahelp-attachment") }));

        var picture = await Reply(thread, "", attachments: true);
        Assert.That(Received, Has.Count.EqualTo(1));
        Assert.That(IsWritten(picture));
        Assert.That(Texts(thread).Last(), Is.EqualTo(Hint("clerk-ahelp-only-attachment")));
    }

    [Test]
    [Description("An answer that is too long for the game arrives in several pieces.")]
    public async Task LongAnswers()
    {
        await Open();
        await Set(CCVars.ChatMaxMessageLength, 100);
        await Ask("Help");
        var words = string.Join(' ', Enumerable.Repeat("word", 50));
        await Reply(Discord.Threads.Single().Id, words);

        var start = ReceivedLine(string.Empty).Length;
        var pieces = ReceivedTexts().Select(t => t[start..]).ToList();
        Assert.That(pieces, Has.Count.EqualTo(3));
        Assert.That(string.Join(' ', pieces), Is.EqualTo(words));
    }

    [Test]
    [Description("Somebody who has left gets the answers once and in order when they come back, but no notes.")]
    public async Task PlayerComesBack()
    {
        await Open();
        await Ask("Help");
        var thread = Discord.Threads.Single().Id;
        var (player, name) = (Player, ServerSession!.Name);

        await Leave();
        Assert.That(Texts(thread).Last(), Does.StartWith("[Game] ").And.Contain("disconnected"));

        await Reply(thread, "one\n// a note");
        await Reply(thread, "two");
        Assert.That((await LateAnswers(player)).Select(a => a.Text), Is.EqualTo(new[] { "one", "two" }));
        Assert.That(Texts(thread).Count(t => t.EndsWith("I will hand them your answer when they come back.")), Is.EqualTo(1));

        Clock.Now += TimeSpan.FromHours(3);
        await ComeBack(name);
        Assert.That(Player, Is.EqualTo(player));

        var start = $"[Discord] [{StaffTitle}] {StaffName} (written 3 hours ago): ";
        Assert.That(ReceivedTexts(), Is.EqualTo(new[] { start + "one", start + "two" }));
        Assert.That(await LateAnswers(player), Is.Empty);
    }

    [Test]
    [Description("Staff in the game write to somebody who is not there: a thread opens, the answer is kept, and the note is not.")]
    public async Task StaffInTheGame()
    {
        await Open();
        await SetEntry(new Admin
        {
            Title = "Boss",
            Flags = AdminFlagsHelper.FlagsToNames(AdminFlags.Adminhelp | AdminFlags.Ban).Select(f => new AdminFlag { Flag = f }).ToList(),
        });
        var absent = await AddAccount("Absent");

        await Ask("Come back", absent);
        await Ask("He is lying", absent, adminOnly: true);

        var thread = Discord.Threads.Single();
        var name = ClerkText.ToDiscord(ServerSession!.Name);
        Assert.That(thread.Name, Does.StartWith("Absent, round "));
        Assert.That(Texts(thread.Id), Is.EqualTo(new[]
        {
            $"**[Game] [Boss] {name}:** Come back",
            Loc.GetString("clerk-ahelp-left", ("name", "Absent")),
            $"**[Game] [Boss] {name} (staff only):** He is lying",
        }));
        Assert.That(Discord.Messages.Select(m => m.Post.PingRole), Is.All.Null);

        var kept = (await LateAnswers(absent)).Single();
        Assert.That((kept.Text, kept.FromDiscord, kept.Title, kept.Sender), Is.EqualTo(("Come back", false, (string?) null, Player)));
    }

    [Test]
    [Description("The button puts the thread away. The next line opens it again, without another ping.")]
    public async Task CloseAndOpenAgain()
    {
        await Open();
        await Ask("Help");
        var thread = Discord.Threads.Single();
        var button = Starter(thread).Post.Buttons.Single().Id;

        await LinkPlayer();
        await Click(PlayerDiscord, button, AhelpChannel);
        Assert.That(thread.Archived, Is.False, "A player closed it.");

        var click = await Click(Staff, button, AhelpChannel);
        Assert.That(click.Text, Is.EqualTo(Loc.GetString("clerk-ahelp-closing")));
        Assert.That(thread.Archived);
        Assert.That(Starter(thread).Post.Buttons, Is.Empty);
        Assert.That(Texts(thread.Id).Last(), Is.EqualTo(Loc.GetString("clerk-ahelp-closed", ("name", ClerkText.ToDiscord(StaffName)))));

        click = await Click(Staff, button, AhelpChannel);
        Assert.That(click.Text, Is.EqualTo(Loc.GetString("clerk-ahelp-close-already")));
        click = await Click(Staff, ClerkId.Make(ClerkAhelpSystem.CloseButton, "nonsense"), AhelpChannel);
        Assert.That(click.Text, Is.EqualTo(Loc.GetString("clerk-ahelp-close-unknown")));

        await Ask("One more thing");
        Assert.That(Discord.Threads, Has.Count.EqualTo(1));
        Assert.That(thread.Archived, Is.False);
        Assert.That(Texts(thread.Id).Last(), Is.EqualTo(PlayerLine("One more thing")));
        Assert.That(Starter(thread).Post.Buttons, Has.Count.EqualTo(1));
        Assert.That(Discord.Messages.Count(m => m.Post.PingRole != null), Is.EqualTo(1));
    }

    [Test]
    [Description("Without a connection lines wait, and what staff wrote meanwhile is passed on afterwards. Nothing comes twice.")]
    public async Task ConnectionLost()
    {
        await Open();
        await Ask("Help");
        var thread = Discord.Threads.Single().Id;

        await ChangeState(ClerkState.Connecting);
        Assert.That(Bwoink.HasDiscordRelay, Is.False, "Players are told that staff on Discord read this.");
        await Ask("one");
        Discord.Write(Staff, thread, "answer", heard: false);
        Assert.That(Texts(thread), Has.Count.EqualTo(1));
        Assert.That(await Outbox(), Has.Count.EqualTo(1));

        var expected = new[] { PlayerLine("Help"), PlayerLine("one"), StaffLine("answer") };
        for (var i = 0; i < 2; i++)
        {
            await ChangeState(ClerkState.Ready);
            await Pass(TimeSpan.FromSeconds(5));
            await RunTicksSync(10);
            Assert.That(Texts(thread), Is.EquivalentTo(expected));
            Assert.That(ReceivedTexts(), Is.EqualTo(new[] { ReceivedLine("answer") }));
        }

        Assert.That(await Outbox(), Is.Empty);
    }

    [Test]
    [Description("Lines that wait for Discord survive a restart, and so does the thread.")]
    public async Task Restart()
    {
        await Open();
        await Ask("Help");
        var thread = Discord.Threads.Single().Id;
        await ChangeState(ClerkState.Connecting);
        await Ask("one");
        await Ask("two");

        // The bot forgets everything when its channel changes, as after a restart.
        await Set(ClerkCVars.AhelpChannel, string.Empty);
        Discord.Write(Staff, thread, "answer", heard: false);
        await Set(ClerkCVars.AhelpChannel, AhelpChannel.ToString());
        await ChangeState(ClerkState.Ready);
        await Pass(TimeSpan.FromSeconds(5));
        await RunTicksSync(10);

        Assert.That(Discord.Threads, Has.Count.EqualTo(1));
        Assert.That(Texts(thread).Where(t => t != StaffLine("answer")), Is.EqualTo(new[] { PlayerLine("Help"), PlayerLine("one"), PlayerLine("two") }));
        Assert.That(ReceivedTexts(), Is.EqualTo(new[] { ReceivedLine("answer") }));
        Assert.That(await Outbox(), Is.Empty);
        Assert.That(Discord.Messages.Count(m => m.Post.PingRole != null), Is.EqualTo(1));
    }

    [Test]
    [Description("If somebody deletes the thread, the next line gets a new one.")]
    public async Task ThreadDeleted()
    {
        await Open();
        await Ask("Help");
        Discord.Threads.Single().Deleted = true;
        await Ask("Hello?");
        Assert.That(Discord.Threads, Has.Count.EqualTo(2));
        Assert.That(Texts(Discord.Threads[1].Id).Last(), Is.EqualTo(PlayerLine("Hello?")));

        await Reply(Discord.Threads[1].Id, "Yes");
        Assert.That(ReceivedTexts(), Is.EqualTo(new[] { ReceivedLine("Yes") }));
    }

    [Test]
    [Description("When the bot is away for more than a minute, the webhook gets what waits. The thread says so when the bot is back.")]
    public async Task WebhookTakesOver()
    {
#if DEBUG
        Assert.Ignore("The relay only works in Release builds.");
#endif
        await Open();
        await Ask("Help");
        await StartWebhook();
        var thread = Discord.Threads.Single().Id;

        await Ask("With the bot");
        await ChangeState(ClerkState.Connecting);
        await Ask("In the gap");
        await RunTicksSync(30);
        Assert.That(Posts(), Is.Empty, "The webhook must be silent in a short gap.");

        await Pass(TimeSpan.FromSeconds(70));
        await WaitFor(() => Posts().Any(p => p.Contains("In the gap")), "The webhook did not get the line that waited.");
        await Ask("Without the bot");
        await WaitFor(() => Posts().Any(p => p.Contains("Without the bot")), "The webhook did not take the next line.");
        Assert.That(Posts(), Has.None.Contains("With the bot"));
        Assert.That(await Outbox(), Is.Empty);

        await ChangeState(ClerkState.Ready);
        await Pass(TimeSpan.FromSeconds(5));
        await Ask("Back again");
        var texts = Texts(thread);
        Assert.That(texts, Has.Count.EqualTo(4));
        Assert.That(texts.Take(2), Is.EqualTo(new[] { PlayerLine("Help"), PlayerLine("With the bot") }));
        Assert.That(texts[2], Does.StartWith("I was away."));
        Assert.That(texts[3], Is.EqualTo(PlayerLine("Back again")));
        await RunTicksSync(30);
        Assert.That(Posts(), Has.None.Contains("Back again"));
    }

    [Test]
    [Description("While the bot is there, the news that a player has left goes to the thread only. Nothing is left over for the webhook.")]
    public async Task LeavingIsNotForTheWebhook()
    {
#if DEBUG
        Assert.Ignore("The relay only works in Release builds.");
#endif
        await Open();
        await Ask("Help");
        await StartWebhook();
        var thread = Discord.Threads.Single().Id;
        var name = ServerSession!.Name;

        await Leave();
        Assert.That(Texts(thread).Last(), Does.StartWith("[Game] ").And.Contain("disconnected"));
        await ComeBack(name);

        await ChangeState(ClerkState.Connecting);
        await Pass(TimeSpan.FromSeconds(70));
        await RunTicksSync(30);
        Assert.That(Posts(), Is.Empty);

        // Now it is the turn of the webhook, or this proves nothing.
        var lines = Texts(thread).Count;
        await Leave();
        await WaitFor(() => Posts().Any(p => p.Contains("disconnected")), "The webhook did not hear that the player left.");
        Assert.That(Texts(thread), Has.Count.EqualTo(lines));
        Assert.That(await Outbox(), Is.Empty);
        await ComeBack(name);
    }
}

/// <summary>
/// Admin help on Discord over several rounds.
/// </summary>
[TestOf(typeof(ClerkAhelpSystem))]
public sealed class ClerkAhelpRoundTest : ClerkAhelpTestBase
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
        DummyTicker = false,
        InLobby = true,
    };

    [Test]
    [Description("A conversation closes some time after the round. The next one is a new thread that links to it.")]
    public async Task Rounds()
    {
        await Open();
        await Ask("Help");
        var first = Discord.Threads.Single();
        await Server.WaitPost(() => Ticker.StartRound());
        await Pass(TimeSpan.FromSeconds(5));
        await Server.WaitPost(() => Ticker.EndRound());
        await Pass(TimeSpan.FromMinutes(20));
        Assert.That(first.Archived, Is.False, "Too early.");
        await Pass(TimeSpan.FromMinutes(11));
        Assert.That(first.Archived);

        await Ask("Not yet");
        Assert.That(first.Archived, Is.False);
        await Pass(TimeSpan.FromMinutes(20));
        Assert.That(first.Archived, Is.False, "It was opened again, so it stays for a while.");

        await Server.WaitPost(() => Ticker.RestartRound());
        await Pass(TimeSpan.FromSeconds(5));
        Assert.That(first.Archived, "The round is over.");
        Assert.That(Texts(first.Id).Last(), Is.EqualTo(Loc.GetString("clerk-ahelp-closed-round")));

        await Ask("Again");
        Assert.That(Discord.Threads, Has.Count.EqualTo(2));
        var second = Discord.Threads[1];
        Assert.That(second.Name, Does.EndWith($", round {Ticker.RoundId}"));
        Assert.That(Texts(second.Id), Is.EqualTo(new[]
        {
            Loc.GetString("clerk-ahelp-previous", ("thread", $"<#{first.Id}>")),
            PlayerLine("Again"),
        }));

        // Staff answer in the old thread. It counts, but the thread does not stay open for it.
        await Reply(first.Id, "Late answer");
        Assert.That(ReceivedTexts(), Is.EqualTo(new[] { ReceivedLine("Late answer") }));
        Assert.That(Texts(first.Id), Does.Contain(StaffLine("Late answer")));
        Assert.That(Texts(second.Id), Has.Count.EqualTo(2));
        await Pass(TimeSpan.FromSeconds(5));
        Assert.That(first.Archived);
        Assert.That(second.Archived, Is.False);
    }
}
