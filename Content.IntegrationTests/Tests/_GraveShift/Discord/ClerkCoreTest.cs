// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Common._GraveShift.Updates;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Robust.Server.Console;
using Robust.Shared.Console;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// What the core of the Discord bot does for all features: the second click, the staff log, the stop switch, the limits and the set-up.
/// </summary>
[TestOf(typeof(ClerkSystem))]
public sealed class ClerkCoreTest : ClerkTest
{
    // The features added here can't be taken away again, so the server is thrown away.
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        DummyTicker = false, // Without a round there is no admin log to read.
        Fresh = true,
        Destructive = true,
        AdminLogsEnabled = true,
    };

    [SidedDependency(Side.Server)] private readonly ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private readonly IConsoleHost _console = default!;
    [SidedDependency(Side.Server)] private readonly IConGroupController _groups = default!;
    [SidedDependency(Side.Server)] private readonly IAdminLogManager _adminLog = default!;

    private int _done;
    private int? _round;

    private List<string> Log => Sent(StaffLogChannel).Select(m => m.Post.Text).ToList();

    /// <summary>
    /// Adds a staff command that asks for a second click, and gives the player the right for it.
    /// </summary>
    private async Task AddStaffCommand()
    {
        await SetRights(AdminFlags.Ban);
        await LinkPlayer();
        await Server.WaitPost(() => Clerk.AddCommand(new ClerkCommand("test", "Test."),
            call => Clerk.Confirm.Ask(call, new ClerkConfirmation(new ClerkPost("Really?"), click =>
            {
                _done++;
                Clerk.StaffLog.Before(click, "kicks *Bob*");
                Clerk.StaffLog.After(click, "done");
                return click.Answer("Done.");
            })
            {
                Round = _round,
                Dangerous = true,
            }),
            new ClerkRoute { Need = AdminFlags.Ban, StaffAction = true, StaffChannelOnly = true }));
    }

    private async Task<FakeInteraction> Ask()
    {
        // The limit for everything together has a test of its own.
        Clock.Now += TimeSpan.FromMinutes(5);
        var card = await Command(PlayerDiscord, "test");
        Assert.That(card.Text, Is.EqualTo("Really?"));
        return card;
    }

    [Test]
    [Description("A second click counts once, for the same person in the same channel, for 60 seconds and in the same round.")]
    public async Task SecondClick()
    {
        await AddStaffCommand();
        var card = await Ask();
        var id = card.Answers.Last().Buttons[0].Id;
        var forged = ClerkId.Make("confirm", "0123456789ABCDEF");
        foreach (var refused in new[]
                 {
                     await Click(Stranger, id),
                     await Click(PlayerDiscord, id, OtherChannel),
                     await Click(PlayerDiscord, forged),
                 })
        {
            Assert.That(refused.Answers, Is.Empty, "The card belongs to somebody else and has to stay.");
            Assert.That(refused.FollowUps.Single().Private);
        }

        Assert.That(_done, Is.Zero);

        var click = await ClickIn(card, "Confirm");
        Assert.That(click.Acknowledged, Is.EqualTo(ClerkAck.Update));
        Assert.That(click.Text, Is.EqualTo("Done."));
        Assert.That(click.Answers.Last().Buttons, Is.Empty);
        await ClickIn(card, "Confirm");
        Assert.That(_done, Is.EqualTo(1), "The second click must not count.");

        card = await Ask();
        Clock.Now += TimeSpan.FromSeconds(60);
        Assert.That((await ClickIn(card, "Confirm")).Text, Does.StartWith("That paper is too old"));

        card = await Ask();
        Assert.That((await ClickIn(card, "Cancel")).Text, Does.StartWith("Nothing happened."));
        await ClickIn(card, "Confirm");
        Assert.That(_done, Is.EqualTo(1));

        _round = _ticker.RoundId + 1;
        card = await Ask();
        Assert.That((await ClickIn(card, "Confirm")).Text, Does.StartWith("That was meant for another round."));
        _round = _ticker.RoundId;
        card = await Ask();
        Assert.That((await ClickIn(card, "Confirm")).Text, Is.EqualTo("Done."));
        Assert.That(_done, Is.EqualTo(2));
    }

    [Test]
    [Description("Everything is checked again at the second click: the right, the stop switch and the staff log.")]
    public async Task ChecksAgain()
    {
        await Set(ClerkCVars.StaffActions, true);
        await AddStaffCommand();

        var card = await Ask();
        await SetRights(AdminFlags.Admin);
        Assert.That((await ClickIn(card, "Confirm")).Text, Does.StartWith("That needs the right \"Ban\""));
        await SetRights(AdminFlags.Ban);

        card = await Ask();
        await Server.WaitPost(() => _console.ExecuteCommand("clerkstop"));
        await Settle();
        Assert.That((await ClickIn(card, "Confirm")).Text, Does.StartWith("Staff actions from Discord are switched off."));
        Assert.That((await Command(PlayerDiscord, "test")).Text, Does.StartWith("Staff actions from Discord are switched off."));
        await Server.WaitPost(() => _console.ExecuteCommand("clerkstart"));
        await Settle();

        card = await Ask();
        await Set(ClerkCVars.StaffLogChannel, "");
        Assert.That((await ClickIn(card, "Confirm")).Text, Does.StartWith("My staff log does not work"));
        Assert.That(_done, Is.Zero);

        await Set(ClerkCVars.StaffLogChannel, StaffLogChannel.ToString());
        card = await Ask();
        Assert.That((await ClickIn(card, "Confirm")).Text, Is.EqualTo("Done."));

        await Server.WaitAssertion(() =>
        {
            Assert.That(_groups.CanCommand(ServerSession!, "clerkstop"), Is.False, "It needs the right Admin.");
        });
        await SetRights(AdminFlags.Admin);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_groups.CanCommand(ServerSession!, "clerkstop"));
            Assert.That(_groups.CanCommand(ServerSession!, "clerkstart"), Is.False, "Only a host can allow it again.");
        });
    }

    [Test]
    [Description("Staff commands are written down on Discord and in the game, refused ones too, and names don't become formatting.")]
    public async Task StaffLog()
    {
        await AddStaffCommand();
        await Command(Stranger, "test");
        await CommandIn(PlayerDiscord, OtherChannel, "test");
        await ClickIn(await Ask(), "Confirm");

        Assert.That(Log, Has.Count.EqualTo(5));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Log[0], Does.StartWith($"<@{Stranger}> (not linked), \"test\", refused: I don't know who you are"));
            Assert.That(Log[1], Does.Contain(Player.ToString()).And.Contain($"<@{PlayerDiscord}>").And.Contain("refused: Not in here."));
            Assert.That(Log[2], Does.EndWith("used \"test\"."));
            Assert.That(Log[3], Does.EndWith("\"test\": kicks \\*Bob\\*"));
            Assert.That(Log[4], Does.EndWith("\"test\", result: done"));
        }

        await PoolManager.WaitUntil(Server, async () =>
        {
            await foreach (var message in _adminLog.CurrentRoundMessages(new LogFilter { Search = "kicks *Bob*" }))
            {
                return message.Contains(Player.ToString());
            }

            return false;
        });
    }

    [Test]
    [Description("An error in a handler is answered with a number and stays without consequences.")]
    public async Task HandlerThrows()
    {
        await Server.WaitPost(() =>
        {
            Clerk.AddCommand(new ClerkCommand("bad", "Test."), _ => throw new InvalidOperationException("test"));
            Clerk.AddCommand(new ClerkCommand("good", "Test."), call => call.Answer("Fine."));
        });

        var errors = 0;
        bool Expected(string sawmill, Serilog.Events.LogEvent log)
        {
            if (!log.RenderMessage().Contains("in the Discord bot at \"bad\""))
                return false;

            Interlocked.Increment(ref errors);
            return true;
        }

        Pair.ServerLogHandler.JudgeLog += Expected;
        try
        {
            Assert.That((await Command(Stranger, "bad")).Text, Does.Match("^That did not work, number [0-9A-F]{4}\\."));
        }
        finally
        {
            Pair.ServerLogHandler.JudgeLog -= Expected;
        }

        Assert.That(errors, Is.EqualTo(1));
        Assert.That((await Command(Stranger, "good")).Text, Is.EqualTo("Fine."));
    }

    [Test]
    [Description("One command in 2 seconds and 20 actions in 5 minutes for each person, and the smaller counters.")]
    [TestOf(typeof(ClerkFlood))]
    public async Task Flood()
    {
        await Server.WaitAssertion(() =>
        {
            var flood = Clerk.Flood;
            Assert.That(flood.Command(1, ClerkInteractionKind.Command));
            Assert.That(flood.Command(1, ClerkInteractionKind.Command), Is.False);
            Assert.That(flood.Command(1, ClerkInteractionKind.Button), "A quick click is no flood.");
            Assert.That(flood.Command(2, ClerkInteractionKind.Command), "Everybody has a count of their own.");

            Clock.Now += TimeSpan.FromSeconds(2);
            Assert.That(flood.Command(1, ClerkInteractionKind.Command));
            for (var i = 0; i < 17; i++)
            {
                Assert.That(flood.Command(1, ClerkInteractionKind.Form));
            }

            Assert.That(flood.Command(1, ClerkInteractionKind.Button), Is.False, "That is number 21.");
            Clock.Now += TimeSpan.FromMinutes(5);
            Assert.That(flood.Command(1, ClerkInteractionKind.Button));

            for (var i = 0; i < 5; i++)
            {
                Assert.That(flood.MayTryCode(1));
                flood.WrongCode(1);
            }

            Assert.That(flood.MayTryCode(1), Is.False);
            Clock.Now += TimeSpan.FromHours(1);
            Assert.That(flood.MayTryCode(1));

            Assert.That(flood.FirstIn(TimeSpan.FromMinutes(10), 1, "link"));
            Assert.That(flood.FirstIn(TimeSpan.FromMinutes(10), 1, "link"), Is.False);
            Assert.That(flood.FirstIn(TimeSpan.FromMinutes(10), 1, "right"));
            Clock.Now += TimeSpan.FromMinutes(10);
            Assert.That(flood.FirstIn(TimeSpan.FromMinutes(10), 1, "link"));

            var lines = Enumerable.Range(0, 100).Count(_ => flood.Chat(1));
            Assert.That(lines, Is.EqualTo(Server.CfgMan.GetCVar(CCVars.ChatRateLimitCount)));
        });

        await Server.WaitPost(() => Clerk.AddCommand(new ClerkCommand("test", "Test."), call => call.Answer("Fine.")));
        await Command(Stranger, "test");
        var tooFast = await Interact(new FakeInteraction(Discord)
        {
            User = Stranger,
            Channel = StaffChannel,
            Kind = ClerkInteractionKind.Command,
            Route = "test",
        });
        Assert.That(tooFast.Text, Does.StartWith("One thing at a time."));
    }

    private async Task<string> ReadCheck() => WholeText(await AsAdministrator("clerk check"));

    private Task<FakeInteraction> AsAdministrator(string route, ClerkInteractionKind kind = ClerkInteractionKind.Command)
    {
        Clock.Now += TimeSpan.FromSeconds(2);
        return Interact(new FakeInteraction(Discord)
        {
            User = Stranger,
            Channel = StaffChannel,
            DiscordAdministrator = true,
            Kind = kind,
            Route = route,
        });
    }

    [Test]
    [Description("A channel with a fault is reported once and shown by the check, and only its own feature stops.")]
    public async Task Channels()
    {
        // One setting that belongs to nobody else is enough.
        await Server.WaitPost(() => Clerk.AddChannel(ClerkCVars.LinkChannel, ClerkPermissions.EmbedLinks, "the test"));
        Discord.Channels[LinkChannel] = new ClerkChannelCheck(true, ClerkChannelKind.Text, "link", ClerkPermissions.ViewChannel);

        await ChangeState(ClerkState.Connecting);
        await ChangeState(ClerkState.Ready);
        await ChangeState(ClerkState.Connecting);
        await ChangeState(ClerkState.Ready);
        Assert.That(Log.Count(t => t.StartsWith("Out of order\\: the test") && t.Contains("Embed Links")), Is.EqualTo(1));
        Assert.That(Clerk.ChannelWorks(ClerkCVars.LinkChannel), Is.False);
        Assert.That(Clerk.ChannelWorks(ClerkCVars.StaffLogChannel));

        Assert.That((await Command(Stranger, "clerk check")).Text, Does.StartWith("I don't know who you are"));
        var check = await ReadCheck();
        Assert.That(check, Does.Contain("\u2713 the staff log: <#2001>").And.Contain("\u2717 the test: I am missing these rights: "));

        // Something fails because the channel is gone, so the bot looks again by itself.
        Discord.Channels[StaffLogChannel] = ClerkChannelCheck.Missing;
        Discord.Fail = method => method == nameof(IClerkDiscord.Send) ? new ClerkException(ClerkErrorKind.Gone, "test") : null;
        await Server.WaitPost(() => Clerk.StaffLog.Notice("test"));
        await Settle();
        Discord.Fail = null;
        Assert.That(Clerk.ChannelWorks(ClerkCVars.StaffLogChannel), Is.False);

        Discord.Channels.Clear();
        await ChangeState(ClerkState.Ready);
        Assert.That(Log, Has.Some.EqualTo("In order again\\: the test."));
        Assert.That(Clerk.ChannelWorks(ClerkCVars.LinkChannel));

        await Set(ClerkCVars.LinkChannel, "general");
        await Settle();
        Assert.That(Log.Last(), Does.Contain("holds no number of a channel"));
    }

    [Test]
    [Description("The check also names rights that are only nice to have, and roles from the settings that do not exist.")]
    public async Task CheckNamesWishesAndRoles()
    {
        await Server.WaitPost(() =>
        {
            Clerk.AddChannel(ClerkCVars.LinkChannel, ClerkPermissions.SendMessages, "the test", wants: ClerkPermissions.ManageMessages);
            Clerk.AddRoleSetting(CCVars.DiscordAhelpMention, "the test role");
        });
        Discord.Channels[LinkChannel] = new ClerkChannelCheck(true, ClerkChannelKind.Text, "link", ~ClerkPermissions.ManageMessages);
        await ChangeState(ClerkState.Ready);
        Assert.That(Clerk.ChannelWorks(ClerkCVars.LinkChannel), "It works without that right.");

        await Set(CCVars.DiscordAhelpMention, "77");
        var check = await ReadCheck();
        Assert.That(check, Does.Contain("This host has no entry in the permissions panel: "), "The test player is one until they get other rights.");
        Assert.That(check, Does.Contain("the test: it runs, but I could do more with these rights: Manage Messages.")
            .And.Contain($"the test role: there is no role with the number in {CCVars.DiscordAhelpMention.Name}."));

        Discord.Roles.Add(new FakeRole { Id = 77, Name = "Staff" });
        Assert.That(await ReadCheck(), Does.Contain("\u2713 the test role: <@&77>"));
        await Set(CCVars.DiscordAhelpMention, "");
        Assert.That(await ReadCheck(), Does.Contain("\u2713 the test role: no role is set"));
    }

    [Test]
    [Description("A button for staff can belong to a channel of its own. It counts nowhere else, and nowhere if the setting is empty.")]
    public async Task ButtonInItsOwnChannel()
    {
        await SetRights(AdminFlags.Server);
        await LinkPlayer();
        await Server.WaitPost(() => Clerk.AddButton("core-test",
            call => Clerk.Actions.Ask(call, new ClerkAction("Really?", "does it", _ =>
            {
                _done++;
                return Task.FromResult(new ClerkOutcome("Done."));
            })),
            new ClerkRoute { Need = AdminFlags.Server, StaffAction = true, OnlyIn = UpdateCVars.Channel }));
        var id = ClerkId.Make("core-test");

        async Task Refused(ulong channel)
        {
            var click = await Click(PlayerDiscord, id, channel);
            Assert.That(click.Answers.SelectMany(a => a.Buttons), Is.Empty);
            Assert.That(click.FollowUps.SelectMany(f => f.Post.Buttons), Is.Empty);
        }

        await Refused(UpdateChannel);
        await Set(UpdateCVars.Channel, UpdateChannel.ToString());
        await Refused(StaffChannel);

        var card = await Click(PlayerDiscord, id, UpdateChannel);
        Assert.That(card.Text, Does.Contain("Really?"));
        Assert.That((await ClickIn(card, "Confirm")).Text, Does.Contain("Done."));
        Assert.That(_done, Is.EqualTo(1));
        Assert.That(Log, Has.Some.Contains("does it"));
    }

    [Test]
    [Description("A feature can add lines of its own to the check.")]
    public async Task CheckWithMoreLines()
    {
        await Server.WaitPost(() => Clerk.AddCheck(() => Task.FromResult<IReadOnlyList<ClerkCheckLine>>([new(true, "All is well."), new(false, "All is lost.")])));
        await Set(ClerkCVars.OwnerIds, $"{Stranger}, {PlayerDiscord}");

        var text = await ReadCheck();
        Assert.That(text, Does.Contain("\u2713 All is well.").And.Contain("\u2717 All is lost."));
        Assert.That(text, Does.Contain($"\u2713 owners of the server, for whom these limits don't hold: <@{Stranger}>, <@{PlayerDiscord}>"));
    }

    [Test]
    [Description("The bot posts its messages with buttons by itself, and makes its roles once.")]
    public async Task PanelsAndRoles()
    {
        const string text = "A test panel.";
        List<FakeMessage> Panels() => Sent(LinkChannel).Where(m => m.Post.Text == text).ToList();

        await Server.WaitPost(() =>
        {
            Clerk.AddChannel(ClerkCVars.LinkChannel, ClerkPermissions.SendMessages, "the test");
            Clerk.AddPanel("core-test", ClerkCVars.LinkChannel, () => new ClerkPost(text));
            Clerk.AddRole("core-test", "Test role", 0x123456);
        });
        await ChangeState(ClerkState.Ready);
        var first = Panels().Single();
        await ChangeState(ClerkState.Ready);
        Assert.That(Panels(), Has.Count.EqualTo(1));

        var answer = await AsAdministrator("clerk panels");
        Assert.That(answer.Text, Does.Contain($"\"core-test\": hangs in <#{LinkChannel}> again."));
        Assert.That(Panels().Single().Id, Is.Not.EqualTo(first.Id));

        var card = await AsAdministrator("clerk roles");
        Assert.That(card.Text, Does.Contain("Test role"));
        Assert.That(Discord.Roles, Is.Empty);
        var made = await AsAdministrator(card.Answers.Last().Buttons[0].Id, ClerkInteractionKind.Button);
        Assert.That(made.Text, Does.StartWith("I have made"));
        var role = Discord.Roles.Single(r => r.Name == "Test role");
        Assert.That(role.Color, Is.EqualTo(0x123456));
        Assert.That(await OnServer(() => Clerk.GetRole("core-test")), Is.EqualTo(role.Id));
        Assert.That(Discord.Roles.Single(r => r.Name == "New Lobby").Mentionable, Is.False, "Every member could ring for all others.");
        Assert.That(Discord.Roles.Select(r => r.Name), Is.SupersetOf(new[] { "Engineering Newcomer", "Silicon Night Hand", "Service Old Guard", "Captain", "Quartermaster" }));
        Assert.That(Discord.Roles, Has.Count.EqualTo(8 * 3 + 7 + 3), "Three for each department, the command jobs, \"Linked\", \"New Lobby\" and the test role.");
        Assert.That(Discord.Roles.Select(r => r.Name), Is.Unique);
        Assert.That((await AsAdministrator("clerk roles")).Text, Does.StartWith("All my roles exist"));

        role.Position = 100;
        Assert.That(await ReadCheck(), Does.Contain("My own role has to stand above these"));

        Assert.That((await AsAdministrator("clerk stop")).Text, Does.StartWith("The desk is closed."));
        Assert.That(Server.CfgMan.GetCVar(ClerkCVars.StaffActions), Is.False);
        Assert.That(await ReadCheck(), Does.Contain("Staff actions from Discord are switched off."));
    }

    private const string PanelText = "A test panel.";

    private List<FakeMessage> Panels(ulong channel = LinkChannel) => Sent(channel).Where(m => m.Post.Text == PanelText).ToList();

    private Task AddPanel()
    {
        return Server.WaitPost(() => Clerk.AddPanel("core-test", ClerkCVars.LinkChannel, () => new ClerkPost(PanelText)));
    }

    [Test]
    [Description("If another bot had the place before, the bot can't change its messages. It posts one of its own and does not try for ever.")]
    public async Task PanelOfAnotherBot()
    {
        const ulong foreign = 12345;
        await OnServer(async () =>
        {
            await Db.SaveDiscordMessageAsync(new DiscordMessageInfo(FakeClerkDiscord.Guild, "panel", "core-test") { Channel = LinkChannel, Message = foreign }, Clock.Now);
            return true;
        });
        await AddPanel();
        Discord.Fail = method => method is nameof(IClerkDiscord.Edit) or nameof(IClerkDiscord.Delete)
            ? new ClerkException(ClerkErrorKind.Forbidden, "test")
            : null;
        Discord.Calls.Clear();
        await ChangeState(ClerkState.Ready);
        await Pass(TimeSpan.FromMinutes(5));
        Discord.Fail = null;

        var panel = Panels().Single();
        using (Assert.EnterMultipleScope())
        {
            // One for this panel, one for that of the linking, one for the staff menu.
            Assert.That(Discord.Calls.Count(c => c == nameof(IClerkDiscord.Edit)), Is.EqualTo(3));
            Assert.That(Discord.Calls.Count(c => c == nameof(IClerkDiscord.Delete)), Is.EqualTo(3));
        }

        await ChangeState(ClerkState.Ready);
        Assert.That(Panels().Single().Id, Is.EqualTo(panel.Id));
        Assert.That(panel.Versions, Has.Count.EqualTo(2), "Now it is the bot's own message.");
    }

    [Test]
    [Description("A panel that Discord refuses is tried again after a pause that gets longer, and comes when it works.")]
    public async Task PanelIsRefused()
    {
        await AddPanel();
        Discord.Fail = method => method == nameof(IClerkDiscord.Send) ? new ClerkException(ClerkErrorKind.Forbidden, "test") : null;
        int Tries() => Discord.Calls.Count(c => c == nameof(IClerkDiscord.Send));
        Discord.Calls.Clear();
        await ChangeState(ClerkState.Ready);
        Assert.That(Tries(), Is.EqualTo(1));
        await Pass(TimeSpan.FromSeconds(59));
        Assert.That(Tries(), Is.EqualTo(1));
        await Pass(TimeSpan.FromSeconds(1));
        Assert.That(Tries(), Is.EqualTo(2));
        await Pass(TimeSpan.FromMinutes(1));
        Assert.That(Tries(), Is.EqualTo(2));

        Discord.Fail = null;
        await Pass(TimeSpan.FromMinutes(1));
        Assert.That(Panels(), Has.Count.EqualTo(1));
    }

    [Test]
    [Description("A deleted panel comes back at the next login, and one follows its setting from channel to channel and back.")]
    public async Task PanelIsGone()
    {
        await AddPanel();
        await ChangeState(ClerkState.Ready);
        Panels().Single().Deleted = true;
        await ChangeState(ClerkState.Connecting);
        await ChangeState(ClerkState.Ready);
        Assert.That(Panels(), Has.Count.EqualTo(1));

        await Set(ClerkCVars.LinkChannel, OtherChannel.ToString());
        await Settle();
        Assert.That((Panels().Count, Panels(OtherChannel).Count), Is.EqualTo((0, 1)));
        await Set(ClerkCVars.LinkChannel, LinkChannel.ToString());
        await Settle();
        Assert.That((Panels().Count, Panels(OtherChannel).Count), Is.EqualTo((1, 0)));
    }

    [Test]
    [Description("However many people have the panels posted again at the same time, one of each is left.")]
    public async Task PanelsAtTheSameTime()
    {
        await AddPanel();
        Discord.Wait = method => method == nameof(IClerkDiscord.Send) ? Task.Delay(50) : Task.CompletedTask;
        Discord.SetState(ClerkState.Ready);
        foreach (var user in new[] { Stranger, PlayerDiscord })
        {
            Discord.Interact(new FakeInteraction(Discord)
            {
                User = user,
                Channel = StaffChannel,
                DiscordAdministrator = true,
                Kind = ClerkInteractionKind.Command,
                Route = "clerk panels",
            });
        }

        await Settle();
        Discord.Wait = null;
        Assert.That(Discord.Messages.Count(m => m.Post.Text == PanelText), Is.GreaterThanOrEqualTo(2));
        Assert.That(Panels(), Has.Count.EqualTo(1));
    }

    [Test]
    [Description("If Discord does not take the commands at the login, they are handed in again without another login.")]
    public async Task CommandsComeLater()
    {
        var errors = 0;
        bool Expected(string sawmill, Serilog.Events.LogEvent log)
        {
            if (!log.RenderMessage().StartsWith("Error in the Discord bot:"))
                return false;

            Interlocked.Increment(ref errors);
            return true;
        }

        var fresh = new FakeClerkDiscord
        {
            Fail = method => method == nameof(IClerkDiscord.RegisterCommands) ? new ClerkException(ClerkErrorKind.Unreachable, "test") : null,
        };
        Pair.ServerLogHandler.JudgeLog += Expected;
        try
        {
            await Server.WaitPost(() => Clerk.UseDiscord(fresh));
            await Settle();
            await Pass(TimeSpan.FromSeconds(59));
        }
        finally
        {
            Pair.ServerLogHandler.JudgeLog -= Expected;
        }

        Assert.That(errors, Is.EqualTo(1));
        Assert.That(fresh.Commands, Is.Empty);
        fresh.Fail = null;
        await Pass(TimeSpan.FromSeconds(1));
        await Pass(TimeSpan.FromMinutes(5));
        Assert.That(fresh.Commands, Is.Not.Empty);
        Assert.That(fresh.Calls.Count(c => c == nameof(IClerkDiscord.RegisterCommands)), Is.EqualTo(2));
    }

    [Test]
    [Description("The server waits for the last words of the bot, but never longer than about 3 seconds.")]
    [TestCase(false)]
    [TestCase(true)]
    public async Task Shutdown(bool forever)
    {
        var said = false;
        var gate = new TaskCompletionSource();
        await Server.WaitPost(() =>
        {
            Clerk.SetGoodbye("test", async discord =>
            {
                await discord.Send(OtherChannel, new ClerkPost("Goodbye."));
                said = true;
            });
        });
        Discord.Wait = _ => forever ? gate.Task : Task.Delay(300);

        // Measured on the server's thread, since other tests can hold up everything else. For the same reason the late answer gets more time.
        var waited = TimeSpan.Zero;
        await Server.WaitPost(() =>
        {
            if (!forever)
                Clerk.GoodbyeTime = TimeSpan.FromMinutes(2);

            var watch = Stopwatch.StartNew();
            Clerk.Shutdown();
            waited = watch.Elapsed;
        });
        if (forever)
            Assert.That(waited, Is.InRange(TimeSpan.FromSeconds(2.9), TimeSpan.FromSeconds(10)));
        Assert.That(said, Is.EqualTo(!forever));

        // The server is shut down once more when it is thrown away.
        gate.SetResult();
        Discord.Wait = null;
        await Server.WaitAssertion(() =>
        {
            Clerk.SetGoodbye("test", null);
            Assert.That(Clerk.Outbox.Send(OtherChannel, new ClerkPost("x")).IsCanceled, "Nothing can be sent any more.");
        });
    }
}
