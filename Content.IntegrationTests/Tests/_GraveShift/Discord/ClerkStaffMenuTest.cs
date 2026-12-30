// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.StaffMenu;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// The staff menu: the message in the staff channels, the first page, the choice of a player, and the card with the buttons.
/// </summary>
[TestOf(typeof(ClerkStaffMenuSystem))]
public sealed class ClerkStaffMenuTest : ClerkMenuTest
{
    private const ulong SecondStaffDiscord = 1004;
    private const ulong SecondChannel = 2098;

    [SidedDependency(Side.Server)] private readonly IConsoleHost _console = default!;

    private List<FakeMessage> Panels(ulong channel = StaffChannel) => Sent(channel).Where(m => m.Post.Text.StartsWith("**Staff desk**")).ToList();

    #region The message in the channel

    [Test]
    [Description("The message hangs in every staff command channel, and goes when a channel is taken out of the setting.")]
    public async Task OneInEachChannel()
    {
        var first = Panels().Single();
        Assert.That(first.Post.Buttons, Is.Not.Empty);
        Assert.DoesNotThrow(() => NetCordMapping.ToMessage(first.Post));

        await Set(ClerkCVars.StaffCommandChannels, $"{StaffChannel}, {SecondChannel}");
        await Settle();
        Assert.That(Panels().Single().Id, Is.EqualTo(first.Id));
        Assert.That(Panels(SecondChannel), Has.Count.EqualTo(1));

        await Set(ClerkCVars.StaffCommandChannels, SecondChannel.ToString());
        await Settle();
        Assert.That((Panels().Count, Panels(SecondChannel).Count), Is.EqualTo((0, 1)));

        await Set(ClerkCVars.StaffCommandChannels, "");
        await Settle();
        Assert.That((Panels().Count, Panels(SecondChannel).Count), Is.EqualTo((0, 0)));

        await Set(ClerkCVars.StaffCommandChannels, StaffChannel.ToString());
        await Settle();
        Assert.That((Panels().Count, Panels(SecondChannel).Count), Is.EqualTo((1, 0)));
    }

    [Test]
    [Description("A login changes the message that is there. If somebody deletes it, it comes back within the hour, and nobody has two.")]
    public async Task ComesBack()
    {
        var first = Panels().Single();
        await ChangeState(ClerkState.Connecting);
        await ChangeState(ClerkState.Ready);
        Assert.That(Panels().Single().Id, Is.EqualTo(first.Id));

        first.Deleted = true;
        await Pass(TimeSpan.FromMinutes(59));
        Assert.That(Panels(), Is.Empty);
        await Pass(TimeSpan.FromMinutes(1));
        Assert.That(Panels(), Has.Count.EqualTo(1));
        await Pass(TimeSpan.FromHours(2));
        Assert.That(Panels(), Has.Count.EqualTo(1));
    }

    [Test]
    [Description("Where the bot may not write, only the message is missing. The commands and the other channels go on, and staff are told.")]
    public async Task ChannelWithFault()
    {
        await Prepare();
        Discord.Channels[SecondChannel] = new ClerkChannelCheck(true, ClerkChannelKind.Text, "staff", ClerkPermissions.ViewChannel);
        await Set(ClerkCVars.StaffCommandChannels, $"{StaffChannel}, {SecondChannel}");
        await Settle();
        Assert.That((Panels().Count, Panels(SecondChannel).Count), Is.EqualTo((1, 0)));
        Assert.That(Log.Last(), Does.Contain("the staff menu").And.Contain(SecondChannel.ToString()));

        var start = await CommandIn(StaffDiscord, SecondChannel, "staff");
        Assert.That(start.Text, Does.StartWith("**Staff desk.**"));
    }

    [Test]
    [Description("What a click on the message opens is private, and the message stays as it is.")]
    public async Task OpensPrivately()
    {
        await Prepare();
        var panel = Panels().Single();
        var button = panel.Post.Buttons.Single(b => b.Label == "Players");
        var page = await Click(StaffDiscord, button.Id, message: panel.Id);
        Assert.That(page.Acknowledged, Is.EqualTo(ClerkAck.Private));
        Assert.That(page.Text, Does.Contain("Who is it about?"));
        Assert.That(panel.Versions, Has.Count.EqualTo(1));

        var stranger = await Click(Stranger, button.Id, message: panel.Id);
        Assert.That(stranger.Acknowledged, Is.EqualTo(ClerkAck.Private));
        Assert.That(stranger.Text, Does.StartWith("I don't know who you are"));
        Assert.That(stranger.Answers.Last().Menus, Is.Empty);
    }

    #endregion

    #region Rights

    [Test]
    [Description("Everybody sees only the buttons for which they have the right, and without any right there is no menu.")]
    public async Task HidesButtons()
    {
        await Prepare(AdminFlags.Moderator);
        var start = await OpenMenu();
        Assert.That(start.Acknowledged, Is.EqualTo(ClerkAck.Private));
        Assert.That(Labels(start), Does.Contain("Players"));
        Assert.That(Labels(await OpenCard("Bob")), Does.Contain("Kick"));

        await GiveRights(Staff, AdminFlags.EditNotes);
        Assert.That(Labels(await OpenCard("Bob")), Does.Not.Contain("Kick"));

        await GiveRights(Staff, AdminFlags.Round);
        Assert.That(Labels(await OpenMenu()), Does.Not.Contain("Players"));

        await GiveRights(Staff, AdminFlags.Fun);
        var refused = await OpenMenu();
        Assert.That(refused.Text, Does.StartWith("That needs one of these rights"));
        Assert.That(refused.Answers.Last().Buttons, Is.Empty);

        Assert.That((await Command(Stranger, "staff")).Text, Does.StartWith("I don't know who you are"));
        Assert.That((await CommandIn(StaffDiscord, OtherChannel, "staff")).Text, Does.StartWith("Not in here."));
    }

    [Test]
    [Description("Somebody who loses a right while the menu is open can do nothing with it any more, with old buttons neither.")]
    public async Task LosesRight()
    {
        await Prepare(AdminFlags.Moderator | AdminFlags.EditNotes);
        var card = await OpenCard(ServerSession!.Name);
        var form = await ClickIn(card, "Kick");
        await GiveRights(Staff, AdminFlags.EditNotes);

        var refused = await Submit(form, ("reason", "Because"));
        Assert.That(refused.FollowUps.Single().Post.Text, Does.StartWith("That needs the right \"Moderator\""));
        Assert.That(refused.FollowUps.Single().Private);
        Assert.That(refused.Answers, Is.Empty, "The card stays.");

        await GiveRights(Staff, AdminFlags.Fun);
        foreach (var label in new[] { "Refresh", "Another player", "Main menu" })
        {
            var click = await ClickIn(card, label);
            Assert.That(click.Answers, Is.Empty, label);
            Assert.That(click.FollowUps.Single().Post.Text, Does.StartWith("That needs one of these rights"), label);
        }
    }

    [Test]
    [Description("The stop switch stops the menu like the commands.")]
    public async Task StopSwitch()
    {
        await Prepare();
        await Set(ClerkCVars.StaffActions, true);
        var card = await OpenCard("Bob");
        await Server.WaitPost(() => _console.ExecuteCommand("clerkstop"));
        await Settle();
        Assert.That((await OpenMenu()).Text, Does.StartWith("Staff actions from Discord are switched off."));
        Assert.That((await ClickIn(card, "Refresh")).FollowUps.Single().Post.Text, Does.StartWith("Staff actions from Discord are switched off."));
        await Server.WaitPost(() => _console.ExecuteCommand("clerkstart"));
        await Settle();
        Assert.That((await ClickIn(card, "Refresh")).Text, Does.Contain("Bob"), "The old menu works again.");
    }

    #endregion

    #region Choosing a player

    [Test]
    [Description("The list has everybody who is connected, 25 on a page, and a chosen name opens the card.")]
    public async Task ListWithPages()
    {
        await Prepare();
        var page = await ClickIn(await OpenMenu(), "Players");
        Assert.That(page.Answers.Last().Menus.Single().Options.Select(o => o.Label), Is.EqualTo(new[] { ServerSession!.Name }));
        Assert.That(Labels(page), Does.Not.Contain("Next page"));
        var card = await Choose(page, ServerSession.Name);
        Assert.That(card.Acknowledged, Is.EqualTo(ClerkAck.Update));
        Assert.That(card.Text, Does.Contain(Player.ToString()).And.Contain("They are on the server now."));

        await Server.AddDummySessions(30);
        page = await ClickIn(page, "Refresh the list");
        CheckLimits(page);
        var first = page.Answers.Last();
        Assert.That(first.Menus.Single().Options, Has.Count.EqualTo(25));
        Assert.That(first.Menus.Single().Placeholder, Does.EndWith("(page 1 of 2)"));
        Assert.That(first.Buttons.Single(b => b.Label == "Previous page").Disabled);

        page = await ClickIn(page, "Next page");
        CheckLimits(page);
        var second = page.Answers.Last();
        Assert.That(second.Menus.Single().Options, Has.Count.EqualTo(6));
        Assert.That(second.Menus.Single().Options.Concat(first.Menus.Single().Options).Select(o => o.Value).Distinct().Count(), Is.EqualTo(31));
        Assert.That(second.Buttons.Single(b => b.Label == "Next page").Disabled);

        // Neither a fresh look nor the way over a card leads back to the first page.
        var again = await ClickIn(page, "Refresh the list");
        CheckLimits(again);
        Assert.That(again.Answers.Last().Menus.Single().Placeholder, Does.EndWith("(page 2 of 2)"));
        card = await ClickIn(await Choose(again, second.Menus.Single().Options[0].Label), "Refresh");
        CheckLimits(card);
        Assert.That((await ClickIn(card, "Another player")).Answers.Last().Menus.Single().Placeholder, Does.EndWith("(page 2 of 2)"));

        // They leave while the second page is open.
        await Server.RemoveAllDummySessions();
        var next = second.Buttons.Single(b => b.Label == "Previous page").Id.Replace(":0", ":1");
        Assert.That((await Click(StaffDiscord, next)).Answers.Last().Menus.Single().Options, Has.Count.EqualTo(1));
    }

    [Test]
    [Description("A typed name has to be exact. Those that come close are offered, and players who are away can be found too.")]
    public async Task TypedName()
    {
        await Prepare();
        var card = await OpenCard("Bob");
        Assert.That(card.Text, Does.Contain(Bob.ToString()).And.Contain("They are not on the server now."));
        Assert.That(card.Answers.Last().Buttons.Single(b => b.Label == "Kick").Disabled);

        var none = await OpenCard("*Nobody*");
        Assert.That(none.Text, Does.Contain(@"I know nobody called \*Nobody\*"));
        Assert.That(Labels(none), Does.Contain("Type a name"));

        var name = ServerSession!.Name;
        var close = await OpenCard(name[..^1].ToUpperInvariant());
        Assert.That(close.Text, Does.Contain("These come close."));
        Assert.That(close.Text, Does.Not.Contain("there may be more"));
        Assert.That((await Choose(close, name)).Text, Does.Contain(Player.ToString()));

        // The search ends at 25, and says so.
        var guests = await Server.AddDummySessions(30);
        var start = guests[0].Name[..1];
        Assert.That(guests, Has.All.Matches<ICommonSession>(g => g.Name.StartsWith(start)), "The test needs names that begin alike.");
        var many = await OpenCard(start);
        Assert.That(many.Answers.Last().Menus.Single().Options, Has.Count.EqualTo(25));
        Assert.That(many.Text, Does.Contain("there may be more"));
        await Server.RemoveAllDummySessions();

        Assert.That((await OpenCard("\u200B")).Text, Does.StartWith("There is nothing in that text"));
    }

    [Test]
    [Description("Names with signs that Discord interprets stand in the list as they are, and change nothing on the card.")]
    public async Task OddNames()
    {
        await Prepare();
        const string name = "**@everyone** `x` <@1>";
        var account = await AddAccount(name);
        var card = await OpenCard(account.ToString());
        Assert.That(card.Text, Does.Not.Contain("**@everyone**").And.Not.Contain("<@1>"));
        Assert.That(ClerkStaffMenu.Option(name, "1").Label, Is.EqualTo(name));
        Assert.That(ClerkStaffMenu.Option("\u200B", "1").Label, Is.EqualTo("1"));
        Assert.That(ClerkStaffMenu.Option(new string('a', 300), "1").Label, Has.Length.LessThanOrEqualTo(100));
    }

    [Test]
    [Description("Ids that nobody could have clicked lead to a plain answer and never to an error.")]
    public async Task ForgedIds()
    {
        await Prepare();
        foreach (var id in new[] { "nc:staff-player", "nc:staff-player:Bob", $"nc:staff-player:{Guid.NewGuid():N}" })
        {
            var answer = await Click(StaffDiscord, id);
            Assert.That(answer.Text, Is.EqualTo("I have no form for that."), id);
            Assert.That(Labels(answer), Is.EqualTo(new[] { "Main menu" }), id);
        }

        Assert.That((await Choose(StaffDiscord, "nc:staff-pick", StaffChannel)).Text, Is.EqualTo("I have no form for that."));
        Assert.That((await Submit(StaffDiscord, "nc:staff-kick:Bob", StaffChannel, ("reason", "Because"))).Text, Is.EqualTo("I have no form for that."));
        foreach (var page in new[] { "-5", "9999999999999", "x" })
        {
            Assert.That((await Click(StaffDiscord, $"nc:staff-players:{page}")).Text, Does.Contain("Who is it about?"), page);
        }
    }

    #endregion

    #region Working with it

    [Test]
    [Description("Two staff members have their own menus, and an old menu still works after a new login of the bot and many hours.")]
    public async Task TwoAtOnceAndLate()
    {
        await Prepare();
        var second = await AddAccount("Second");
        Discord.Join(SecondStaffDiscord, "Discord name of the second");
        await GiveRights(second, AdminFlags.EditNotes);
        await Link(SecondStaffDiscord, second);

        var mine = await OpenCard("Bob");
        var theirs = await OpenCard("Boss", SecondStaffDiscord);
        Assert.That(theirs.Text, Does.Contain("Boss"));

        await ChangeState(ClerkState.Connecting);
        await ChangeState(ClerkState.Ready);
        Clock.Now += TimeSpan.FromHours(10);
        var again = await ClickIn(mine, "Refresh");
        Assert.That(again.Text, Does.Contain("Bob"));
        Assert.That(Labels(again), Does.Contain("Kick"));
        Assert.That(Labels(await ClickIn(theirs, "Refresh")), Does.Not.Contain("Kick"));
    }

    [Test]
    [Description("Quick clicking does not use up the clicks for actions, but it has a limit too.")]
    public async Task ManyClicks()
    {
        await Prepare();
        var start = await OpenMenu();
        var last = start;
        for (var i = 0; i < 100; i++)
        {
            last = await ClickIn(start, "Players");
        }

        Assert.That(last.Answers, Is.Not.Empty);
        last = await ClickIn(start, "Players");
        Assert.That(last.Answers, Is.Empty);
        Assert.That(last.FollowUps.Single().Post.Text, Does.StartWith("One thing at a time."));
        Assert.That((await OpenMenu()).Text, Does.StartWith("**Staff desk.**"), "Commands count by themselves.");

        // Discord does not send the same choice twice, and the list still shows it.
        var choice = await Choose(StaffDiscord, "nc:staff-pick", StaffChannel, Bob.ToString());
        Assert.That(choice.FollowUps.Single().Post.Text, Does.StartWith("One thing at a time.").And.Contain("Choose something else first"));
        Assert.That(last.FollowUps.Single().Post.Text, Does.Not.Contain("Choose something else first"));
    }

    [TestCase("Look up", "lookup")]
    [TestCase("Links", "links show")]
    [Description("A button that does what a command does counts like the command, so the menu is no way around its limit of 20 in 5 minutes.")]
    public async Task CountsLikeCommand(string label, string command)
    {
        await Prepare();
        var card = await OpenCard("Bob");
        Clock.Now += TimeSpan.FromMinutes(6);
        for (var i = 0; i < 20; i++)
        {
            Assert.That((await ClickIn(card, label)).Text, Does.Not.StartWith("One thing at a time."), $"{i}");
        }

        Assert.That((await ClickIn(card, label)).Text, Does.StartWith("One thing at a time."));
        Assert.That((await Command(StaffDiscord, command, ("player", "Bob"))).Text, Does.StartWith("One thing at a time."));
        var kick = await Submit(StaffDiscord, $"nc:staff-kick:{Bob.UserId:N}", StaffChannel, ("reason", "Too *loud*"));
        Assert.That(kick.Answers, Is.Empty);
        Assert.That(kick.FollowUps.Single().Post.Text, Does.StartWith("One thing at a time.").And.Contain(@"Too \*loud\*"));
        Assert.That((await ClickIn(card, "Refresh")).Text, Does.Contain("Bob"), "Looking around still works.");
        Assert.That(Log.Count(line => line.EndsWith($"used \"staff-{command.Split(' ')[0]}\".")), Is.EqualTo(20));
    }

    [Test]
    [Description("A kick from the card goes the way of the command: reason, card, second click, staff log. After each step there is a way back.")]
    public async Task Kick()
    {
        await Prepare();
        var player = await OpenCard(ServerSession!.Name);
        var empty = await Submit(await ClickIn(player, "Kick"), ("reason", "\u200B"));
        Assert.That(empty.Text, Does.StartWith("There is nothing in that text"));
        Assert.That(Labels(empty), Is.EqualTo(new[] { "Back to the player", "Main menu" }));

        var card = await Submit(await ClickIn(player, "Kick"), ("reason", "Too *loud*"));
        Assert.That(card.Acknowledged, Is.EqualTo(ClerkAck.Update));
        Assert.That(card.Text, Does.Contain(Player.ToString()).And.Contain(@"Too \*loud\*"));
        Assert.That(Labels(card), Is.EqualTo(CardButtons));
        var cancelled = await ClickIn(card, "Cancel");
        Assert.That(cancelled.Text, Does.StartWith("Nothing happened."));
        Assert.That((await ClickIn(cancelled, "Back to the player")).Text, Does.Contain(Player.ToString()));
        Assert.That(Log, Has.None.Contains("disconnects "));

        // Too late.
        card = await Submit(await ClickIn(player, "Kick"), ("reason", "Because"));
        Clock.Now += TimeSpan.FromMinutes(1);
        var late = await ClickIn(card, "Confirm");
        Assert.That(late.Text, Does.StartWith("That paper is too old"));
        Assert.That(Labels(late), Does.Contain("Back to the player"));

        var name = ServerSession.Name;
        card = await Submit(await ClickIn(player, "Kick"), ("reason", "Because"));
        var done = await ClickIn(card, "Confirm");
        Assert.That(done.Text, Does.EndWith("is disconnected."));
        Assert.That(Labels(done), Does.Contain("Back to the player"));
        await RunTicksSync(30);
        Assert.That(Server.PlayerMan.PlayerCount, Is.Zero);
        Assert.That(Log[^2], Does.Contain("disconnects ").And.Contain("Because"));
        Assert.That(Log[^1], Does.Contain("result: "));

        // The card is still open, but the player is gone.
        var gone = await Submit(await ClickIn(player, "Kick"), ("reason", "Because"));
        Assert.That(gone.Text, Does.StartWith("They are not in the game."));
        Assert.That((await ClickIn(player, "Another player")).Text, Does.Contain("Nobody is on the server."));

        // The pool needs the client back.
        var net = Client.ResolveDependency<IClientNetManager>();
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => net.ClientConnect(null!, 0, name));
        await RunTicksSync(30);
        Assert.That(Server.PlayerMan.PlayerCount, Is.EqualTo(1));
    }

    #endregion
}
