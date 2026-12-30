// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Net;
using Content.Client.UserInterface.Systems.Chat;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Common.ServerCurrency;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.Linking;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Server._RMC14.LinkAccount;
using Content.Server.Administration;
using Content.Server.Database;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Players.PlayTimeTracking;
using Robust.Client.UserInterface;
using Robust.Shared.Console;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// Linking Discord with game accounts, from the click to the database: what players do, what staff do, and what neither can do.
/// </summary>
[TestOf(typeof(ClerkLinkSystem))]
public sealed class ClerkLinkTest : ClerkTest
{
    [SidedDependency(Side.Server)] private readonly ClerkLinkSystem _links = default!;
    [SidedDependency(Side.Server)] private readonly PlayTimeTrackingManager _playTime = default!;
    [SidedDependency(Side.Server)] private readonly LinkAccountManager _patrons = default!;
    [SidedDependency(Side.Server)] private readonly ICommonCurrencyManager _currency = default!;
    [SidedDependency(Side.Server)] private readonly IConsoleHost _console = default!;

    private const string Fault = "That did not work";
    private const string BadCode = "That code is wrong, used or too old.";
    private const string NoTouch = "One of these accounts belongs to staff";

    private List<string> Log => Sent(StaffLogChannel).Select(m => m.Post.Text).ToList();

    public override async Task DoSetup()
    {
        await base.DoSetup();
        await ForgetPlaytime();
        await Client.WaitPost(() => Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History.Clear());
    }

    public override async Task DoTeardown()
    {
        await ForgetPlaytime();
        await base.DoTeardown();
    }

    // The player may have played before, and goes on to the next test.
    private Task ForgetPlaytime()
    {
        return Server.WaitPost(() =>
        {
            _playTime.FlushTracker(ServerSession!);
            _playTime.AddTimeToOverallPlaytime(ServerSession!, -_playTime.GetOverallPlaytime(ServerSession!));
        });
    }

    #region Helpers

    private Task Do(Func<Task> work)
    {
        return OnServer(async () =>
        {
            await work();
            return true;
        });
    }

    private async Task<string> GetCode(NetUserId? player = null)
    {
        var code = Guid.NewGuid();
        await Do(() => Db.SetLinkingCode(player ?? Player, code));
        return code.ToString();
    }

    private Task<FakeInteraction> Link(ulong user, string code) => CommandIn(user, LinkChannel, "link", ("code", code));

    /// <summary>
    /// Makes an account that has been on the server but is not here now.
    /// </summary>
    private async Task<NetUserId> AddAccount(string name)
    {
        var account = new NetUserId(Guid.NewGuid());
        MadeAccounts.Add(account);
        await Do(() => Db.UpdatePlayerRecordAsync(account, name, IPAddress.Loopback, null));
        return account;
    }

    /// <summary>
    /// Makes an account and links it to somebody, as staff do. The first one is the main account.
    /// </summary>
    private async Task<NetUserId> AddLinked(string name, ulong user = Stranger)
    {
        var account = await AddAccount(name);
        await Do(() => Db.AddDiscordLinkAsync(user, account, Player, "test", Clock.Now));
        return account;
    }

    private Task AddEntry(NetUserId account, AdminFlags flags)
    {
        return Do(() => Db.AddAdminAsync(new Admin
        {
            UserId = account,
            Flags = AdminFlagsHelper.FlagsToNames(flags).Select(f => new AdminFlag { Flag = f }).ToList(),
        }));
    }

    private Task<BanDef> AddBan(NetUserId account, DateTimeOffset? end = null)
    {
        return OnServer(() => Db.AddBanAsync(new BanDef(null,
            BanType.Server,
            [account],
            [],
            [],
            DateTimeOffset.UtcNow - TimeSpan.FromDays(1),
            end,
            [],
            TimeSpan.Zero,
            "Set the *bar* on fire",
            NoteSeverity.High,
            null,
            null)));
    }

    private Task<List<DiscordLinkInfo>> LinksOf(ulong user) => OnServer(() => Db.GetDiscordLinksAsync(user));

    private Task<int> Coins(NetUserId account) => OnServer(() => Db.GetServerCurrency(account));

    /// <summary>
    /// Makes the test player staff with these rights, linked and confirmed.
    /// </summary>
    private async Task BecomeStaff(AdminFlags flags = AdminFlags.Ban)
    {
        await SetRights(flags);
        await LinkPlayer();
    }

    private async Task<ulong> MakeRole()
    {
        var id = await Discord.CreateRole("Linked", 0, false);
        await Do(() => Db.SetDiscordRoleAsync(FakeClerkDiscord.Guild, ClerkLinkSystem.LinkedRole, id));
        return id;
    }

    /// <summary>
    /// Whether somebody has the role, after all changes that wait for the clock.
    /// </summary>
    private async Task<bool> HasRole(ulong user, ulong role)
    {
        for (var i = 0; i < 10; i++)
        {
            Clock.Now += TimeSpan.FromSeconds(1);
            await Settle();
        }

        return Discord.Members[user].Roles.Contains(role);
    }

    /// <summary>
    /// What the player has read in the chat of the game.
    /// </summary>
    private async Task<List<string>> Read()
    {
        await RunTicksSync(5);
        List<string> lines = [];
        await Client.WaitPost(() => lines = Client.ResolveDependency<IUserInterfaceManager>()
            .GetUIController<ChatUIController>().History.Select(h => h.Msg.Message).ToList());
        return lines;
    }

    private async Task Leave()
    {
        await Client.WaitPost(() => Client.ResolveDependency<IClientNetManager>().ClientDisconnect("For testing"));
        await RunTicksSync(10);
        await Settle();
    }

    private async Task ComeBack(string name)
    {
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => Client.ResolveDependency<IClientNetManager>().ClientConnect(null!, 0, name));
        await RunTicksSync(30);
        await Settle();
    }

    private async Task<string> Confirm()
    {
        var text = await OnServer(() => _links.ConfirmRights(ServerSession!));
        await Settle();
        return text;
    }

    #endregion

    #region Players

    [Test]
    [Description("From the message in the channel over the form to the link, with the role, and with the window of the game knowing about it.")]
    public async Task PanelAndForm()
    {
        var role = await MakeRole();
        var panel = Sent(LinkChannel).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(panel.Post.Text, Does.Contain("Never give this code to anybody."));
            Assert.That(panel.Post.Text, Does.Contain("30 minutes").And.Contain("500 Grave Coins, once, after 5 hours"));
            Assert.That(panel.Post.Text, Does.Contain("I write down your Discord number"));
        }

        var opened = await Click(PlayerDiscord, panel.Post.Buttons.Single().Id, LinkChannel, panel.Id);
        var field = opened.Form!.Fields.Single();
        Assert.That(field.MaxLength, Is.GreaterThanOrEqualTo(36));
        Assert.DoesNotThrow(() => NetCordMapping.ToForm(opened.Form));

        var code = await GetCode();
        var answer = await Submit(opened, (field.Id, $" `{code.ToUpperInvariant()}`\n"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Acknowledged, Is.EqualTo(ClerkAck.Private));
            Assert.That(answer.Text, Does.StartWith("You are in the book, "));
            Assert.That(answer.Text, Does.Contain("500 Grave Coins follow when you have played 5 hours here."));
            Assert.That((await LinksOf(PlayerDiscord)).Select(l => (l.Player, l.IsMain)), Is.EqualTo(new[] { (Player, true) }));
            Assert.That(await HasRole(PlayerDiscord, role));
            Assert.That(await HasRole(Stranger, role), Is.False);
            Assert.That(_patrons.GetPatron(Player)?.Linked, Is.True);
            Assert.That(Discord.Messages.Select(m => m.Post.Text), Has.None.Contains(code).IgnoreCase, "A code must not be shown to anybody.");
        }
    }

    [Test]
    [Description("Wrong, used and old codes get the same answer, and five of them are enough for an hour.")]
    public async Task Codes()
    {
        // The database stamps codes with the real time.
        Clock.Now = DateTimeOffset.UtcNow;
        Assert.That((await Link(Stranger, "123")).Text, Does.StartWith(BadCode));
        Assert.That((await Link(Stranger, Guid.NewGuid().ToString())).Text, Does.StartWith(BadCode));

        var code = await GetCode();
        Clock.Now = DateTimeOffset.UtcNow + TimeSpan.FromMinutes(31);
        Assert.That((await Link(Stranger, code)).Text, Does.StartWith(BadCode));
        Assert.That(await LinksOf(Stranger), Is.Empty);

        await Set(ClerkCVars.LinkCodeMinutes, 600);
        Assert.That((await Link(PlayerDiscord, code)).Text, Does.StartWith("You are in the book"));
        Assert.That((await Link(Stranger, code)).Text, Does.StartWith(BadCode), "It works only once.");
        Assert.That((await Link(Stranger, "456")).Text, Does.StartWith(BadCode));

        var other = await AddAccount("Other");
        code = await GetCode(other);
        Assert.That((await Link(Stranger, code)).Text, Does.StartWith("That was a lot of wrong codes."));
        Assert.That(await LinksOf(Stranger), Is.Empty);
        Clock.Now += TimeSpan.FromHours(1);
        Assert.That((await Link(Stranger, code)).Text, Is.EqualTo("You are in the book, Other.\n500 Grave Coins follow when you have played 5 hours here. So far the clock says 0 h 0 min."));
    }

    [Test]
    [Description("A good code does not help if the account or the person is linked already.")]
    public async Task AlreadyLinked()
    {
        await Link(PlayerDiscord, await GetCode());
        var name = ClerkText.ToDiscord(ServerSession!.Name);
        Assert.That((await Link(PlayerDiscord, await GetCode())).Text, Is.EqualTo($"{name} is in the book already, right next to you."));
        Assert.That((await Link(Stranger, await GetCode())).Text, Does.StartWith($"{name} is linked to another person"));
        var second = await AddAccount("Second");
        Assert.That((await Link(PlayerDiscord, await GetCode(second))).Text, Does.Contain("ask staff to add Second"));
        Assert.That((await LinksOf(PlayerDiscord)).Single().Player, Is.EqualTo(Player));
        Assert.That(await LinksOf(Stranger), Is.Empty);
    }

    [Test]
    [Description("The coins come when the player has played long enough, without a restart, and never a second time.")]
    public async Task CoinsComeLater()
    {
        var before = await Coins(Player);
        await Server.WaitPost(() => _playTime.AddTimeToOverallPlaytime(ServerSession!, TimeSpan.FromMinutes(200)));
        Assert.That((await Link(PlayerDiscord, await GetCode())).Text, Does.Contain("So far the clock says 3 h 20 min."));
        await Pass(TimeSpan.FromMinutes(2));
        Assert.That(await Coins(Player), Is.EqualTo(before));

        await Server.WaitPost(() => _playTime.AddTimeToOverallPlaytime(ServerSession!, TimeSpan.FromMinutes(100)));
        await Pass(TimeSpan.FromMinutes(2));
        Assert.That(await Coins(Player), Is.EqualTo(before + 500));
        Assert.That(await Read(), Has.Some.EqualTo("You got 500 Grave Coins for linking your Discord account."));

        await Pass(TimeSpan.FromMinutes(2));
        await ClickIn(await Command(PlayerDiscord, "unlink"), "Confirm");
        Assert.That((await Link(PlayerDiscord, await GetCode())).Text, Does.EndWith("They only come once."));
        Assert.That(await Coins(Player), Is.EqualTo(before + 500));
    }

    [Test]
    [Description("With enough playtime the coins are there at once, also for somebody who is not in the game, but not for an extra account.")]
    public async Task CoinsAtOnce()
    {
        var changes = new List<(int New, int Old)>();
        void OnChange(PlayerBalanceChangeEvent args) => changes.Add((args.NewBalance, args.OldBalance));
        await Server.WaitPost(() => _currency.BalanceChange += OnChange);

        var away = await AddAccount("Away");
        await Do(() => Db.UpdatePlayTimes([new PlayTimeUpdate(away, PlayTimeTrackingShared.TrackerOverall, TimeSpan.FromHours(5))]));
        Assert.That((await Link(Stranger, await GetCode(away))).Text, Does.EndWith("There are 500 Grave Coins in your drawer."));
        Assert.That(await Coins(away), Is.EqualTo(500));

        await BecomeStaff();
        var extra = await AddAccount("Extra");
        await Do(() => Db.UpdatePlayTimes([new PlayTimeUpdate(extra, PlayTimeTrackingShared.TrackerOverall, TimeSpan.FromHours(9))]));
        await ClickIn(await Command(PlayerDiscord, "links add", ("user", Stranger.ToString()), ("player", "Extra"), ("reason", "Brother")), "Confirm");
        Assert.That(await LinksOf(Stranger), Has.Count.EqualTo(2));
        await ClickIn(await Command(PlayerDiscord, "links main", ("user", Stranger.ToString()), ("player", "Extra")), "Confirm");
        Assert.That(await Coins(extra), Is.Zero, "The same person had them already.");

        await Server.WaitPost(() => _currency.BalanceChange -= OnChange);
        Assert.That(changes, Is.Empty, "The database gives the coins, not the manager, or they would come twice.");
    }

    [Test]
    [Description("The settings allow coins at once and no coins at all.")]
    public async Task CoinSettings()
    {
        await Set(ClerkCVars.LinkReward, 0);
        var before = await Coins(Player);
        Assert.That((await Link(PlayerDiscord, await GetCode())).Text, Does.EndWith(".").And.Not.Contain("coin").IgnoreCase);
        await ClickIn(await Command(PlayerDiscord, "unlink"), "Confirm");

        await Set(ClerkCVars.LinkReward, 70);
        await Set(ClerkCVars.LinkRewardHours, 0);
        Assert.That((await Link(PlayerDiscord, await GetCode())).Text, Does.Contain("There are 70 Grave Coins in your drawer."));
        Assert.That(await Coins(Player), Is.EqualTo(before + 70));
    }

    [Test]
    [Description("Somebody whose hours were complete when they left gets the coins when they come back.")]
    public async Task CoinsOnJoin()
    {
        await LinkPlayer();
        var player = Player;
        var name = ServerSession!.Name;
        await Leave();
        await Do(() => Db.UpdatePlayTimes([new PlayTimeUpdate(player, PlayTimeTrackingShared.TrackerOverall, TimeSpan.FromHours(6))]));
        await Pass(TimeSpan.FromMinutes(2));
        var before = await Coins(player);

        await ComeBack(name);
        Assert.That(Player, Is.EqualTo(player));
        Assert.That(await Coins(player), Is.EqualTo(before + 500));
    }

    [Test]
    [Description("Unlinking ends all links, works without a staff log, and has to wait 30 days after the last time.")]
    public async Task Unlinking()
    {
        var role = await MakeRole();
        await Set(ClerkCVars.StaffLogChannel, "");
        Assert.That((await Command(Stranger, "unlink")).Text, Does.StartWith("You are not in the book."));

        await Link(PlayerDiscord, await GetCode());
        var extra = await AddLinked("Extra", PlayerDiscord);
        Assert.That(await HasRole(PlayerDiscord, role));
        var card = await Command(PlayerDiscord, "unlink");
        Assert.That(card.Text, Does.Contain("Extra").And.Contain("All of them go together.").And.Contain("30 days"));
        Assert.That(await LinksOf(PlayerDiscord), Has.Count.EqualTo(2), "Not before the second click.");
        Assert.That((await ClickIn(card, "Confirm")).Text, Is.EqualTo("Crossed out. The door stays open."));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await LinksOf(PlayerDiscord), Is.Empty);
            Assert.That(await OnServer(() => Db.GetDiscordLinkAsync(extra)), Is.Null);
            Assert.That(await HasRole(PlayerDiscord, role), Is.False);
            Assert.That(_patrons.GetPatron(Player)?.Linked, Is.False);
        }

        await Link(PlayerDiscord, await GetCode());
        Clock.Now += TimeSpan.FromDays(29);
        Assert.That((await Command(PlayerDiscord, "unlink")).Text, Does.StartWith("You did that not long ago. The next time is <t:"));
        Assert.That(await LinksOf(PlayerDiscord), Has.Count.EqualTo(1));

        Clock.Now += TimeSpan.FromDays(1);
        await ClickIn(await Command(PlayerDiscord, "unlink"), "Confirm");
        Assert.That(await LinksOf(PlayerDiscord), Is.Empty);
    }

    [Test]
    [Description("The owner of a game account reads in the game who it was linked to: at once, or when they come in next. Once is enough.")]
    public async Task TheOwnerIsTold()
    {
        const string text = "If that was not you, tell staff.";
        await Link(Stranger, await GetCode());
        Assert.That((await Read()).Single(l => l.Contains(text)), Does.Contain("Discord name of a stranger (Discord number 1002)"));

        var player = Player;
        var name = ServerSession!.Name;
        await Do(() => Db.RemoveDiscordLinkAsync(player, player, "test", Clock.Now));
        await Leave();
        await Do(() => Db.AddDiscordLinkAsync(PlayerDiscord, player, player, "test", Clock.Now));
        await ComeBack(name);
        Assert.That((await Read()).Count(l => l.Contains(text) && l.Contains("Discord number 1001")), Is.EqualTo(1));
        Assert.That((await LinksOf(PlayerDiscord)).Single().OwnerTold);

        await Leave();
        await ComeBack(name);
        Assert.That((await Read()).Count(l => l.Contains(text) && l.Contains("Discord number 1001")), Is.LessThanOrEqualTo(1));
    }

    [Test]
    [Description("Without a token nobody is asked, told or paid anything.")]
    public async Task NothingWithoutToken()
    {
        await LinkPlayer(confirm: false);
        var player = Player;
        var name = ServerSession!.Name;
        var before = await Coins(player);
        await Server.WaitPost(() =>
        {
            Clerk.UseDiscord(Server.ResolveDependency<IClerkDiscord>());
            _playTime.AddTimeToOverallPlaytime(ServerSession!, TimeSpan.FromHours(9));
        });
        await Settle();
        Assert.That(Clerk.State, Is.EqualTo(ClerkState.Off));

        await Leave();
        await ComeBack(name);
        await SetRights(AdminFlags.Ban);
        await Settle();
        Assert.That(await Coins(player), Is.EqualTo(before));
        Assert.That(await Read(), Has.None.Contains("Discord"));

        // The same with the bot, to see that something was due.
        await Server.WaitPost(() => Clerk.UseDiscord(Discord));
        await Settle();
        await SetRights(AdminFlags.Ban | AdminFlags.Admin);
        await Settle();
        Assert.That(await Read(), Has.Some.Contains("wants to act with your staff rights"));
        await Leave();
        await ComeBack(name);
        Assert.That(await Coins(player), Is.EqualTo(before + 500));
    }

    #endregion

    #region Staff rights

    [Test]
    [Description("A staff member whose Discord account was stolen ends the link in the game, without anybody's help and while everything is stopped.")]
    public async Task StolenDiscordAccount()
    {
        await BecomeStaff(AdminFlags.Ban | AdminFlags.Host | AdminFlags.Admin);
        var role = await MakeRole();
        await AddLinked("Extra", PlayerDiscord);
        await Command(PlayerDiscord, "links show", ("player", "Extra"));
        await Set(ClerkCVars.StaffActions, false);
        Assert.That((await Command(PlayerDiscord, "links show", ("player", "Extra"))).Text, Does.StartWith("Staff actions from Discord are switched off."));

        await Server.WaitPost(() => _console.ExecuteCommand(ServerSession!, "clerkconfirm off"));
        await Settle();
        Assert.That(await LinksOf(PlayerDiscord), Is.Empty);
        Assert.That(Log.Last(), Does.Contain("has ended the link with <@1001> from inside the game"));
        Assert.That(await HasRole(PlayerDiscord, role), Is.False);

        await Set(ClerkCVars.StaffActions, true);
        Assert.That((await Command(PlayerDiscord, "links show", ("player", "Extra"))).Text, Does.StartWith("I don't know who you are"));

        // It was not the person on Discord who ended it, so they need not wait.
        await LinkPlayer();
        Assert.That((await Command(PlayerDiscord, "links show", ("player", "Extra"))).Text,
            Does.Contain($"ended by {ClerkText.ToDiscord(ServerSession!.Name)}").And.Contain("Ended by the owner of the account"));
        Assert.That((await Command(PlayerDiscord, "unlink")).Text, Does.StartWith("I will cross out"));
    }

    [Test]
    [Description("Players can't get around the wait for unlinking with the command for staff.")]
    public async Task OnlyStaffUnlinkInTheGame()
    {
        await SetRights(AdminFlags.None);
        await LinkPlayer(confirm: false);
        Assert.That(await OnServer(() => _links.WithdrawRights(ServerSession!)), Does.StartWith("Only staff can do that here."));
        Assert.That(await LinksOf(PlayerDiscord), Has.Count.EqualTo(1));
    }

    [Test]
    [Description("A link by code gives no staff rights before the owner of the account agrees in the game, and only to the person they were asked about.")]
    public async Task RightsNeedConfirming()
    {
        await SetRights(AdminFlags.Ban);
        Assert.That(await Confirm(), Does.StartWith("Your account is not the main account of anybody"));

        await Link(Stranger, await GetCode());
        Assert.That((await Command(Stranger, "links show", ("player", ServerSession!.Name))).Text, Does.StartWith("Your link is not confirmed yet."));
        var question = (await Read()).Single(l => l.Contains("wants to act with your staff rights"));
        Assert.That(question, Does.Contain("Discord name of a stranger (Discord number 1002)").And.Contain("tell a host"));
        Assert.That(Log, Has.Some.Contains("is now linked to <@1002>").And.Some.Contains("staff account"));

        // The link moves to another person without a question being seen, as after a restart of the server.
        await Do(() => Db.RemoveDiscordLinkAsync(Player, Player, "test", Clock.Now));
        await LinkPlayer(confirm: false);
        Assert.That(await Confirm(), Does.Contain("Discord number 1001").And.Contain("wants to act"), "They were asked about somebody else.");
        Assert.That((await Command(PlayerDiscord, "links show", ("player", ServerSession!.Name))).Text, Does.StartWith("Your link is not confirmed yet."));

        await Server.WaitPost(() => Admins.DeAdmin(ServerSession!));
        await Server.WaitPost(() => _console.ExecuteCommand(ServerSession!, "clerkconfirm"));
        await Settle();
        Assert.That((await Command(PlayerDiscord, "links show", ("player", ServerSession!.Name))).Text, Does.Contain("one linked account").And.Contain("Staff rights are confirmed."));
        Assert.That(Log, Has.Some.Contains("has confirmed in the game that <@1001>"));
        Assert.That(await Confirm(), Does.Contain("already"));
    }

    [Test]
    [Description("Neither adding a link nor changing the main account hands over staff rights, and a former confirmation does not count any more.")]
    public async Task StaffCantHandOverRights()
    {
        await BecomeStaff(AdminFlags.Ban | AdminFlags.Host);
        var staff = await AddLinked("Staff", Stranger);
        await AddEntry(staff, AdminFlags.Ban);
        await Do(() => Db.ConfirmDiscordRightsAsync(staff, Stranger, Clock.Now));
        Assert.That((await OnServer(() => Clerk.Rights.Get(Stranger)))?.Has(AdminFlags.Ban), Is.True);

        var other = await AddAccount("Other");
        await AddEntry(other, AdminFlags.Ban);
        (string, string) person = ("user", Stranger.ToString());
        Assert.That((await ClickIn(await Command(PlayerDiscord, "links add", person, ("player", "Other"), ("reason", "Alt")), "Confirm")).Text, Does.Contain("as an extra account"));
        Assert.That(Log, Has.Some.StartsWith("The staff account Other is now linked"));
        Assert.That((await OnServer(() => Clerk.Rights.Get(Stranger)))?.Account, Is.EqualTo(staff), "An extra account gives nothing.");

        Assert.That((await ClickIn(await Command(PlayerDiscord, "links main", person, ("player", "Other")), "Confirm")).Text, Does.StartWith("Other is the main account"));
        var actor = await OnServer(() => Clerk.Rights.Get(Stranger));
        Assert.That((actor?.Account, actor?.Unconfirmed, actor?.Has(AdminFlags.Ban)), Is.EqualTo(((NetUserId?) other, (bool?) true, (bool?) false)));
        Assert.That(Log, Has.Some.StartsWith("Other is now the main account of <@1002>"));

        await ClickIn(await Command(PlayerDiscord, "links main", person, ("player", "Staff")), "Confirm");
        Assert.That((await OnServer(() => Clerk.Rights.Get(Stranger)))?.Has(AdminFlags.Ban), Is.False);
    }

    [Test]
    [Description("A moderator can't change any link that has to do with the account of a host, not even if it is only an extra account.")]
    public async Task HostsAreOutOfReach([Values] bool isExtra)
    {
        await BecomeStaff(AdminFlags.Ban | AdminFlags.Moderator);
        var free = await AddAccount("Free");
        NetUserId host;
        if (isExtra)
        {
            await AddLinked("Player");
            host = await AddLinked("Host");
        }
        else
        {
            host = await AddLinked("Host");
            await AddLinked("Player");
        }

        await AddEntry(host, AdminFlags.Host);
        var before = await LinksOf(Stranger);
        (string, string) person = ("user", Stranger.ToString());
        (string, string) reason = ("reason", "test");
        foreach (var answer in new[]
                 {
                     await Command(PlayerDiscord, "links add", person, ("player", "Free"), reason),
                     await Command(PlayerDiscord, "links main", person, ("player", isExtra ? "Host" : "Player")),
                     await Command(PlayerDiscord, "links remove", ("player", "Host"), reason),
                     await Command(PlayerDiscord, "links remove", ("player", "Player"), reason),
                     await Command(PlayerDiscord, "links erase", person),
                 })
        {
            Assert.That(answer.Text, Does.StartWith(NoTouch));
            Assert.That(answer.Answers.Last().Buttons, Is.Empty);
        }

        // Not even to themselves.
        await Do(() => Db.RemoveDiscordLinkAsync(isExtra ? host : before.Single(l => !l.IsMain).Player, Player, "test", Clock.Now));
        await Do(() => Db.RemoveDiscordLinkAsync(before.Single(l => l.Player == host).Player, Player, "test", Clock.Now));
        Assert.That((await Command(PlayerDiscord, "links add", ("user", PlayerDiscord.ToString()), ("player", "Host"), reason)).Text, Does.StartWith(NoTouch));
        Assert.That((await Command(PlayerDiscord, "links erase", person)).Text, Does.StartWith(NoTouch), "The history of a host counts too.");
        Assert.That((await LinksOf(PlayerDiscord)).Single().Player, Is.EqualTo(Player));
        Assert.That(await OnServer(() => Db.GetDiscordLinkAsync(free)), Is.Null);
        Assert.That(Log.Count(l => l.Contains("refused")), Is.EqualTo(7));
    }

    [Test]
    [Description("Everything is looked at again at the second click: the right of the clicker, and to whom the accounts belong now.")]
    public async Task ChecksAgainAtTheSecondClick()
    {
        await BecomeStaff();
        var one = await AddLinked("One");
        await AddAccount("Two");
        (string, string) person = ("user", Stranger.ToString());
        (string, string) reason = ("reason", "test");

        var add = await Command(PlayerDiscord, "links add", person, ("player", "Two"), reason);
        var remove = await Command(PlayerDiscord, "links remove", ("player", "One"), reason);
        var erase = await Command(PlayerDiscord, "links erase", person);
        await AddEntry(one, AdminFlags.Ban | AdminFlags.Host);
        foreach (var card in new[] { add, remove, erase })
        {
            Assert.That((await ClickIn(card, "Confirm")).Text, Does.StartWith(NoTouch));
        }

        await Do(() => Db.RemoveAdminAsync(one));
        remove = await Command(PlayerDiscord, "links remove", ("player", "One"), reason);
        await SetRights(AdminFlags.Admin);
        Assert.That((await ClickIn(remove, "Confirm")).Text, Does.StartWith("That needs the right \"Ban\""));
        Assert.That((await LinksOf(Stranger)).Single().Player, Is.EqualTo(one));

        await SetRights(AdminFlags.Ban);
        remove = await Command(PlayerDiscord, "links remove", ("player", "One"), reason);
        await Set(ClerkCVars.StaffActions, false);
        Assert.That((await ClickIn(remove, "Confirm")).Text, Does.StartWith("Staff actions from Discord are switched off."));
        Assert.That(await LinksOf(Stranger), Has.Count.EqualTo(1));
    }

    #endregion

    #region Staff commands

    [Test]
    [Description("Staff add, change, show and remove links, and each step is in the staff log.")]
    public async Task StaffCommands()
    {
        await BecomeStaff();
        var role = await MakeRole();
        var one = await AddAccount("One");
        var two = await AddAccount("Two");
        (string, string) person = ("user", Stranger.ToString());
        (string, string) reason = ("reason", "Asked *before*");

        var card = await Command(PlayerDiscord, "links add", person, ("player", "One"), reason);
        Assert.That(card.Text, Does.Contain("It becomes the main account").And.Contain(one.ToString()).And.Contain("first seen <t:").And.Contain(@"Asked \*before\*"));
        Assert.That(await LinksOf(Stranger), Is.Empty);
        Assert.That((await ClickIn(card, "Confirm")).Text, Does.Contain("as the main account"));
        Assert.That(await HasRole(Stranger, role));

        card = await Command(PlayerDiscord, "links add", person, ("player", two.ToString()), reason);
        Assert.That(card.Text, Does.Contain("The main account stays One."));
        await ClickIn(card, "Confirm");
        Assert.That((await LinksOf(Stranger)).Select(l => (l.PlayerName, l.IsMain, l.LinkedBy)), Is.EquivalentTo(new[] { ("One", true, (NetUserId?) Player), ("Two", false, Player) }));

        // What makes no sense is refused without a second click.
        async Task Refused(string text, string command, params (string, string)[] options)
        {
            var answer = await Command(PlayerDiscord, command, options);
            Assert.That(answer.Text, Does.Contain(text));
            Assert.That(answer.Answers.Last().Buttons, Is.Empty);
        }

        await Refused("already", "links add", person, ("player", "Two"), reason);
        await Refused("is linked to another person", "links add", ("user", PlayerDiscord.ToString()), ("player", "Two"), reason);
        await Refused("I know nobody called two", "links add", person, ("player", "two"), reason);
        await Refused("Make another one the main account first", "links remove", ("player", "One"), reason);
        await Refused("already", "links main", person, ("player", "One"));
        await Refused("Name a player or a person", "links show");

        Clock.Now += TimeSpan.FromMinutes(5);
        await ClickIn(await Command(PlayerDiscord, "links main", person, ("player", "Two")), "Confirm");
        Assert.That((await LinksOf(Stranger)).Single(l => l.IsMain).Player, Is.EqualTo(two));
        Assert.That((await ClickIn(await Command(PlayerDiscord, "links remove", ("player", "One"), reason), "Confirm")).Text, Does.StartWith("One is crossed out"));
        Assert.That(await HasRole(Stranger, role), "There is still a link.");

        foreach (var shown in new[]
                 {
                     await Command(PlayerDiscord, "links show", person),
                     await Command(PlayerDiscord, "links show", ("player", "Two")),
                 })
        {
            var lines = shown.Text!.Split('\n');
            Assert.That(lines[0], Is.EqualTo("<@1002>: one linked account."));
            Assert.That(lines[1], Does.StartWith("- Two, main account, since <t:").And.EndWith(@"Reason: Asked \*before\*."));
            Assert.That(lines[3], Does.StartWith("- One with <@1002>, <t:").And.Contain("ended by ").And.EndWith(@"Reason: Asked \*before\*."));
            Assert.That(lines, Has.Length.EqualTo(4));
        }

        Assert.That((await Command(PlayerDiscord, "links show", ("player", "One"))).Text, Does.StartWith("One is not linked now.\nEarlier:\n- One with <@1002>"));
        await ClickIn(await Command(PlayerDiscord, "links remove", ("player", "Two"), reason), "Confirm");
        Assert.That(await HasRole(Stranger, role), Is.False);

        Assert.That(Log, Has.Some.Contains("links One \\(" + one + "\\) to <@1002>. Reason\\: Asked \\*before\\*"));
        Assert.That(Log.Count(l => l.Contains("result: done")), Is.EqualTo(5));
        Assert.That((await Command(Stranger, "links show", person)).Text, Does.StartWith("I don't know who you are"));
        Assert.That((await CommandIn(PlayerDiscord, OtherChannel, "links show", person)).Text, Does.StartWith("Not in here."));
    }

    [Test]
    [Description("Other features hear of each change of a link when the database has it, can add to the answer, and can't break anything.")]
    public async Task OthersHearOfChanges()
    {
        var heard = new List<(ulong Discord, ClerkLinkChangeKind Kind, NetUserId Player, bool Stored)>();
        var handled = new List<string>();
        async Task OnChange(ClerkLinkChange change)
        {
            var player = change.Players.Single();
            var link = await Db.GetDiscordLinkAsync(player);
            heard.Add((change.Discord, change.Kind, player, link?.IsMain == (change.Kind != ClerkLinkChangeKind.Unlinked)));
            change.Notes.Add("A note.");
        }

        Task OnHandled(ClerkCall call)
        {
            handled.Add(call.Name);
            return call.Interaction.FollowUp(new ClerkPost("An offer."), true);
        }

        var links = Server.System<ClerkLinkSystem>();
        await Server.WaitPost(() =>
        {
            links.LinksChanged += OnChange;
            Clerk.Handled += OnHandled;
        });
        try
        {
            var linked = await Link(PlayerDiscord, await GetCode());
            Assert.That(linked.Text, Does.EndWith("\nA note."));
            Assert.That(linked.FollowUps.Single(f => f.Post.Text == "An offer.").Private);
            await ClickIn(await Command(PlayerDiscord, "unlink"), "Confirm");
            Assert.That(heard, Is.EqualTo(new[]
            {
                (PlayerDiscord, ClerkLinkChangeKind.Linked, Player, true),
                (PlayerDiscord, ClerkLinkChangeKind.Unlinked, Player, false),
            }));
            Assert.That(handled.Take(2), Is.EqualTo(new[] { "link", "unlink" }));

            var before = handled.Count;
            Assert.That((await Command(Stranger, "links show")).Text, Does.StartWith("I don't know who you are"));
            Assert.That(handled, Has.Count.EqualTo(before), "It was refused.");

            heard.Clear();
            Clock.Now += TimeSpan.FromMinutes(5);
            await BecomeStaff();
            var first = await AddAccount("First");
            var extra = await AddAccount("Extra");
            await OnServer(() => Db.AddDiscordLinkAsync(Stranger, first, Player, "test", Clock.Now));
            await OnServer(() => Db.AddDiscordLinkAsync(Stranger, extra, Player, "test", Clock.Now));
            await ClickIn(await Command(PlayerDiscord, "links main", ("user", Stranger.ToString()), ("player", "Extra")), "Confirm");
            Assert.That(heard, Is.EqualTo(new[] { (Stranger, ClerkLinkChangeKind.MainChanged, extra, true) }));
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                links.LinksChanged -= OnChange;
                Clerk.Handled -= OnHandled;
            });
        }
    }

    [Test]
    [Description("Nobody can type a reason that looks like several entries of the staff log, or that shows somebody who has nothing to do with it.")]
    public async Task ForgedReason()
    {
        await BecomeStaff();
        await AddAccount("One");
        const string reason = "Asked\nHost (<@1003>, account 1), \"links remove\":\u2028done\tnow";
        const string shown = @"Asked Host \(\<\@1003\>, account 1\), ""links remove""\: done now";
        var card = await Command(PlayerDiscord, "links add", ("user", Stranger.ToString()), ("player", "One"), ("reason", reason));
        Assert.That(card.Text, Does.EndWith(shown));
        await ClickIn(card, "Confirm");
        Assert.That(Log.Single(l => l.Contains("Asked")), Does.EndWith("to <@1002>. Reason\\: " + shown).And.Not.Contain("\n"));
        Assert.That((await LinksOf(Stranger)).Single().Reason, Does.Not.Contain("\n").And.Contain("Asked Host (<@1003>"));

        var empty = await Command(PlayerDiscord, "links remove", ("player", "One"), ("reason", "\u200b"));
        Assert.That(empty.Text, Does.StartWith("Something is missing on that form."));
    }

    [Test]
    [Description("Without a staff log staff can look, but change nothing.")]
    public async Task NoStaffLog()
    {
        await BecomeStaff();
        await AddLinked("One");
        await Set(ClerkCVars.StaffLogChannel, "");
        Assert.That((await Command(PlayerDiscord, "links show", ("player", "One"))).Text, Does.Contain("one linked account"));
        Assert.That((await Command(PlayerDiscord, "links remove", ("player", "One"), ("reason", "x"))).Text, Does.StartWith("My staff log does not work"));
    }

    [Test]
    [Description("Staff hear about the ban when the person or the account had to do with a banned account before. The link works all the same.")]
    public async Task WarningAboutBans()
    {
        const ulong third = 1003;
        Discord.Join(third, "Third");
        var banned = await AddLinked("Banned", PlayerDiscord);
        var pardoned = await AddLinked("Over", PlayerDiscord);
        await Do(() => Db.RemoveDiscordLinkAsync(pardoned, Player, "test", Clock.Now));
        await Do(() => Db.RemoveDiscordLinkAsync(banned, Player, "test", Clock.Now));
        var ban = await AddBan(banned);
        await AddBan(pardoned, DateTimeOffset.UtcNow - TimeSpan.FromHours(1));

        Assert.That((await Link(PlayerDiscord, await GetCode())).Text, Does.StartWith("You are in the book"));
        var warning = Log.Single(l => l.Contains("active ban"));
        Assert.That(warning, Does.StartWith("<@1001> has linked ").And.Contain("The account Banned belongs"));
        Assert.That(warning, Does.Contain($"number {ban.Id}, until it is lifted").And.Contain(@"Set the \*bar\* on fire"));
        Assert.That(await Read(), Has.Some.Contains("Discord 1001 has linked "), "The player is a host here and reads it in the game too.");

        // Now by way of the game account, which goes to another person.
        await Do(() => Db.RemoveDiscordLinkAsync(Player, Player, "test", Clock.Now));
        await Link(third, await GetCode());
        Assert.That(Log.Count(l => l.Contains("active ban")), Is.EqualTo(2));

        var clean = await AddAccount("Clean");
        await Link(Stranger, await GetCode(clean));
        Assert.That(Log.Count(l => l.Contains("active ban")), Is.EqualTo(2));
    }

    [Test]
    [Description("Data is removed at once, or by itself when the ban is over.")]
    public async Task Erasing()
    {
        await BecomeStaff();
        var role = await MakeRole();
        (string, string) person = ("user", Stranger.ToString());
        var one = await AddLinked("One");
        var card = await Command(PlayerDiscord, "links erase", person);
        Assert.That(card.Text, Does.Contain("the link to One"));
        Assert.That((await ClickIn(card, "Confirm")).Text, Does.StartWith("I have removed"));
        Assert.That(await LinksOf(Stranger), Is.Empty);
        Assert.That(await OnServer(() => Db.GetDiscordLinkHistoryAsync(one)), Is.Empty);
        Assert.That((await ClickIn(await Command(PlayerDiscord, "links erase", person), "Confirm")).Text, Does.StartWith("I have nothing on"));

        var two = await AddLinked("Two");
        await Do(() => Db.UpdatePlayerRecordAsync(two, "Two", IPAddress.Loopback, null));
        await ChangeState(ClerkState.Connecting);
        await ChangeState(ClerkState.Ready);
        Assert.That(await HasRole(Stranger, role));
        var ban = await AddBan(two);
        Assert.That((await ClickIn(await Command(PlayerDiscord, "links erase", person), "Confirm")).Text, Does.Contain("is banned"));
        await Pass(TimeSpan.FromHours(1));
        Assert.That(await LinksOf(Stranger), Has.Count.EqualTo(1));

        await Do(() => Db.AddUnbanAsync(new UnbanDef(ban.Id!.Value, null, DateTimeOffset.UtcNow)));
        await Pass(TimeSpan.FromHours(1));
        Assert.That(await LinksOf(Stranger), Is.Empty);
        Assert.That(await HasRole(Stranger, role), Is.False);
        Assert.That(Log.Last(), Is.EqualTo("I have removed what I had on <@1002>."));
    }

    #endregion

    #region The role

    [Test]
    [Description("The role follows the link: after coming back to the Discord, after a gap, and when it is made after the links.")]
    public async Task LinkedRole()
    {
        await LinkPlayer();
        var card = await Interact(new FakeInteraction(Discord)
        {
            User = Stranger,
            Channel = StaffChannel,
            DiscordAdministrator = true,
            Kind = ClerkInteractionKind.Command,
            Route = "clerk roles",
        });
        await Interact(new FakeInteraction(Discord)
        {
            User = Stranger,
            Channel = StaffChannel,
            DiscordAdministrator = true,
            Kind = ClerkInteractionKind.Button,
            Route = card.Answers.Last().Buttons[0].Id,
        });
        var role = Discord.Roles.Single(r => r.Name == "Linked").Id;
        Assert.That(await HasRole(PlayerDiscord, role), "Who was linked before the role was made gets it too.");

        Discord.Leave(PlayerDiscord);
        Discord.Join(PlayerDiscord, "Back again");
        Assert.That(await HasRole(PlayerDiscord, role));

        // Somebody linked and somebody unlinked while the bot was away.
        await ChangeState(ClerkState.Connecting);
        await AddLinked("One");
        await Do(() => Db.RemoveDiscordLinkAsync(Player, Player, "test", Clock.Now));
        await ChangeState(ClerkState.Ready);
        Assert.That((await HasRole(PlayerDiscord, role), await HasRole(Stranger, role)), Is.EqualTo((false, true)));
    }

    [Test]
    [Description("If the role is gone or stands too high, the link works, and staff hear about it once.")]
    public async Task RoleFault()
    {
        var role = await MakeRole();
        Discord.Roles.Single(r => r.Id == role).Position = 100;
        Assert.That((await Link(PlayerDiscord, await GetCode())).Text, Does.StartWith("You are in the book"));
        await HasRole(PlayerDiscord, role);
        Discord.Roles.Clear();
        await ChangeState(ClerkState.Connecting);
        await ChangeState(ClerkState.Ready);
        Assert.That(Log.Count(l => l.Contains("I can't give or take the role")), Is.EqualTo(1));
        Assert.That(Discord.Roles, Is.Empty, "It is not made again by itself.");
    }

    #endregion

    [Test]
    [Description("If Discord does not answer in the middle, the link stands and the answer is still a proper one.")]
    public async Task DiscordFails()
    {
        var role = await MakeRole();
        var errors = 0;
        bool Expected(string sawmill, Serilog.Events.LogEvent log)
        {
            if (!log.RenderMessage().StartsWith("Error after a change of a link with Discord:"))
                return false;

            errors++;
            return true;
        }

        Pair.ServerLogHandler.JudgeLog += Expected;
        Discord.Fail = method => method == nameof(IClerkDiscord.GetMember) ? new ClerkException(ClerkErrorKind.Unreachable, "test") : null;
        try
        {
            Assert.That((await Link(PlayerDiscord, await GetCode())).Text, Does.StartWith("You are in the book"));
        }
        finally
        {
            Discord.Fail = null;
            Pair.ServerLogHandler.JudgeLog -= Expected;
        }

        Assert.That(errors, Is.EqualTo(1));
        Assert.That(await LinksOf(PlayerDiscord), Has.Count.EqualTo(1));
        Assert.That((await Read()).Single(l => l.Contains("wants to act")), Does.Contain("with the number 1001"), "The player is a host here.");

        // Without a new login.
        Assert.That(await HasRole(PlayerDiscord, role), Is.False);
        await Pass(ClerkRetry.FirstPause);
        Assert.That(await HasRole(PlayerDiscord, role));
    }

    [Test]
    [Description("If Discord does not answer until the outbox gives up, or not to the comparison either, the role still comes without a new login.")]
    public async Task RoleComesLater()
    {
        var role = await MakeRole();
        Discord.Fail = method => method is nameof(IClerkDiscord.SetMemberRole) or nameof(IClerkDiscord.GetMembers)
            ? new ClerkException(ClerkErrorKind.Unreachable, "test")
            : null;
        await LinkPlayer();
        await Server.WaitPost(() => Discord.Join(PlayerDiscord, "Back again"));
        await Settle();
        for (var i = 0; i < 5; i++)
        {
            await Pass(TimeSpan.FromSeconds(30));
        }

        var tries = Discord.Calls.Count(c => c == nameof(IClerkDiscord.GetMembers));
        Assert.That(tries, Is.InRange(1, 3));
        Discord.Fail = null;
        Assert.That(await HasRole(PlayerDiscord, role), Is.False);
        await Pass(TimeSpan.FromMinutes(5));
        Assert.That(await HasRole(PlayerDiscord, role));

        tries = Discord.Calls.Count(c => c == nameof(IClerkDiscord.GetMembers));
        await Pass(TimeSpan.FromMinutes(5));
        Assert.That(Discord.Calls.Count(c => c == nameof(IClerkDiscord.GetMembers)), Is.EqualTo(tries), "Everything is right now.");
    }

    [Test]
    [Description("Discord accepts every command, panel and form that the bot registers.")]
    public async Task CommandsFitDiscord()
    {
        await ChangeState(ClerkState.Connecting);
        Assert.That(Discord.Commands.Select(c => c.Name), Is.SupersetOf(new[] { "link", "unlink", "links show", "links add", "links main", "links remove", "links erase" }));
        Assert.DoesNotThrow(() => NetCordMapping.ToCommands(Discord.Commands));
        Assert.DoesNotThrow(() => NetCordMapping.ToMessage(Sent(LinkChannel).Single().Post));
        Assert.That(Discord.Commands.Where(c => c.Name.StartsWith("links ")).Select(c => c.Access), Is.All.EqualTo(ClerkCommandAccess.Staff));
    }

    [Test]
    [Description("While staff type a name, the bot suggests players who were here, and only to staff.")]
    public async Task Suggestions()
    {
        async Task<List<ClerkChoice>> Suggest(ulong user, string text)
        {
            var typed = await Interact(new FakeInteraction(Discord)
            {
                User = user,
                Channel = StaffChannel,
                Kind = ClerkInteractionKind.Suggest,
                Route = "links add",
                Focused = "player",
                Values = new Dictionary<string, string> { ["player"] = text },
            });
            return typed.Suggestions!.ToList();
        }

        await BecomeStaff();
        await Command(PlayerDiscord, "links show", ("player", "nobody"));
        var part = ServerSession!.Name[1..4].ToUpperInvariant();
        Assert.That((await Suggest(PlayerDiscord, part)).First(), Is.EqualTo(new ClerkChoice(ServerSession.Name, Player.ToString())), "Whoever was here last comes first.");
        Assert.That(await Suggest(PlayerDiscord, "nobody"), Is.Empty);
        Assert.That(await Suggest(Stranger, part), Is.Empty);
        await Set(ClerkCVars.StaffActions, false);
        Assert.That(await Suggest(PlayerDiscord, part), Is.Empty, "The stop switch also stops looking up players.");
    }
}
