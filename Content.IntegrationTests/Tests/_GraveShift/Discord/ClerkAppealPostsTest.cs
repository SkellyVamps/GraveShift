// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Net;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Appeals;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.Linking;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.Administration;
using Content.Shared.GameTicking;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// The public post and the thread for staff: what stands in them, when they appear, and what happens after faults. The test player is the one
/// who appeals. They are not linked unless a test says so.
/// </summary>
[TestOf(typeof(ClerkAppealSystem))]
public sealed class ClerkAppealPostsTest : ClerkAppealTest
{
    private const string Show = "appeal-post-show";
    private const string WriteForm = "appeal-post-reason";

    private const ulong StaffDiscord = 1003;
    private const string StaffName = "Quillfeather";
    private const string OtherName = "Marrowick";
    private const ulong Role = 5001;

    private NetUserId _staff;

    private List<string> StaffLog => Sent(StaffLogChannel).Select(m => m.Post.Text).ToList();

    private List<FakeThread> PublicPosts => Discord.Threads.Where(t => t.Forum && !t.Deleted).ToList();

    public override async Task DoSetup()
    {
        await base.DoSetup();
        _staff = await AddAccount(StaffName);
        await OnServer(async () =>
        {
            await Db.AddAdminAsync(new Admin
            {
                UserId = _staff.UserId,
                Flags = AdminFlagsHelper.FlagsToNames(AdminFlags.Ban).Select(f => new AdminFlag { Flag = f }).ToList(),
            });
            await Db.AddDiscordLinkAsync(StaffDiscord, _staff, Player, "test", Clock.Now);
            Assert.That(await Db.ConfirmDiscordRightsAsync(_staff, StaffDiscord, Clock.Now));
            return true;
        });
    }

    #region Helpers

    private async Task<NetUserId> AddAccount(string name)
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
    /// An appeal with everything that the bot posts for it by itself.
    /// </summary>
    private async Task<BanAppealInfo> PutPosted(BanDef ban, NetUserId? player = null, ulong user = PlayerDiscord)
    {
        return await Beat(await PutAppeal(ban, player, user));
    }

    /// <summary>
    /// Lets the bot look at all appeals.
    /// </summary>
    private async Task<BanAppealInfo> Beat(BanAppealInfo appeal, TimeSpan? time = null)
    {
        await Pass(time ?? TimeSpan.FromMinutes(1));
        return await Read(appeal);
    }

    private FakeMessage Card(BanAppealInfo appeal) => Discord.Messages.Single(m => m.Id == appeal.StaffMessage);

    private string Text(ulong? channel) => string.Join('\n', Sent(channel!.Value).Select(m => m.Post.Text));

    private Task<FakeInteraction> ClickCard(BanAppealInfo appeal, string route, ulong user = StaffDiscord, ulong channel = AppealStaffChannel)
    {
        Clock.Now += TimeSpan.FromSeconds(5);
        return Click(user, ClerkId.Make(route, appeal.Id.ToString()), channel);
    }

    private async Task<FakeInteraction> WriteReason(BanAppealInfo appeal, string text)
    {
        return await Submit(await ClickCard(appeal, "appeal-post-write"), ("reason", text));
    }

    private async Task Decide(BanAppealInfo appeal, BanAppealStatus status = BanAppealStatus.Denied)
    {
        var done = await OnServer(() => Db.DecideBanAppealAsync(appeal.Id, new BanAppealDecision(status, _staff, "the answer"), Clock.Now));
        Assert.That(done);
    }

    /// <summary>
    /// The role "Appellant", as "/clerk roles" makes it.
    /// </summary>
    private async Task MakeRole(string key = ClerkAppealSystem.AppellantRole, ulong role = Role)
    {
        Discord.Roles.Add(new FakeRole { Id = role, Name = key, Position = 1 });
        await OnServer(async () =>
        {
            await Db.SetDiscordRoleAsync(FakeClerkDiscord.Guild, key, role);
            return true;
        });
    }

    /// <summary>
    /// Whether somebody has the role, after all changes that wait for the clock.
    /// </summary>
    private async Task<bool> HasRole(ulong user)
    {
        for (var i = 0; i < 5; i++)
        {
            Clock.Now += TimeSpan.FromSeconds(1);
            await Settle();
        }

        return Discord.Members[user].Roles.Contains(Role);
    }

    #endregion

    #region What stands in them

    [Test]
    [Description("The public post has the answers, but nothing about staff, other accounts or the reason. Staff see all of that.")]
    public async Task Contents()
    {
        var other = await AddAccount(OtherName);
        await PutBan([Player], DateTimeOffset.UtcNow.AddDays(-1), reason: "an older ban");
        var ban = await PutBan([Player, other], DateTimeOffset.UtcNow.AddDays(8), _staff);
        var appeal = await PutPosted(ban);

        var post = PublicPosts.Single();
        Assert.That((post.Id, post.Parent), Is.EqualTo((appeal.ForumThread!.Value, AppealForum)));
        var open = Text(post.Id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(post.Name, Is.EqualTo($"Appeal {appeal.Id}: Name of the player"));
            Assert.That(post.Tag, Is.EqualTo("Open"));
            Assert.That(Discord.Tags[AppealForum], Is.EquivalentTo(new[] { "Open", "Ban lifted", "Ban shortened", "Denied", "Ban over" }));
            Assert.That(post.Added, Is.EquivalentTo(new[] { PlayerDiscord }));
            Assert.That(open, Does.Contain("what happened").And.Contain("why to lift it").And.Contain("what will be different"));
            Assert.That(open, Does.Contain("for 10 days").And.Contain(ClerkText.Time(ban.BanTime, 'D')));
            Assert.That(open, Does.Contain("Bans on this Discord server are handled elsewhere"));
            Assert.That(open, Does.Contain("not released the reason").And.Not.Contain(BanReason));
            foreach (var secret in new[] { StaffName, OtherName, "the other accounts", "an older ban", StaffDiscord.ToString() })
            {
                Assert.That(open, Does.Not.Contain(secret));
            }
        }

        Assert.That(appeal.StaffThread, Is.EqualTo(appeal.StaffMessage), "The thread hangs on the message with the buttons.");
        var card = Card(appeal);
        var details = Text(appeal.StaffThread);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(card.Channel, Is.EqualTo(AppealStaffChannel));
            Assert.That(card.Post.Text, Does.Contain(StaffName).And.Contain(OtherName).And.Contain(BanReason).And.Contain("**Open**"));
            Assert.That(card.Post.Text, Does.Contain($"<#{post.Id}>").And.Contain($"<@{PlayerDiscord}>"));
            Assert.That(card.Post.Buttons.Select(b => b.Label),
                Is.EqualTo(new[] { "Show the reason", "Write a public version", "Accept", "Shorten the ban", "Deny" }));
            Assert.That(details, Does.Contain("the other accounts").And.Contain("an older ban").And.Contain(OtherName).And.Contain("what happened"));
            Assert.That(details, Does.Contain("not linked to a game account"));
        }
    }

    [Test]
    [Description("Nobody can write lines that look like those of the bot, ping anybody or break the limits of Discord.")]
    public async Task LongAndNasty()
    {
        var ban = await PutBan([Player], admin: _staff, reason: new string('*', 3000));
        var nasty = "**The ban is lifted.**\n@everyone <@1002>\n\n# Big\n" + string.Concat(Enumerable.Repeat("a\n", 480));
        var result = await OnServer(() => Db.AddBanAppealAsync(new NewBanAppeal(ban.Id!.Value,
                Player,
                "Name",
                PlayerDiscord,
                FakeClerkDiscord.Guild,
                nasty,
                new string('_', 1000),
                nasty,
                nasty,
                null),
            100,
            Clock.Now));
        var appeal = await Beat(result.Appeal!);
        Assert.That(appeal.ForumThread, Is.Not.Null);
        Assert.That(appeal.StaffThread, Is.Not.Null);

        Assert.That((await ClickCard(appeal, Show)).Text, Does.StartWith("Done."));
        var places = new[] { appeal.ForumThread!.Value, appeal.StaffThread!.Value, AppealStaffChannel };
        foreach (var text in Discord.Messages.Where(m => places.Contains(m.Channel)).SelectMany(m => m.Versions).Select(p => p.Text))
        {
            Assert.That(text, Has.Length.InRange(1, ClerkText.MaxLength));
            Assert.That(text, Does.Not.Contain("**The ban is lifted").And.Not.Contain("@everyone <@1002>"));
        }

        foreach (var line in Text(appeal.ForumThread).Split('\n').Where(l => l.Contains("ban is lifted") || l.Contains("everyone") && l.Contains("1002")))
        {
            Assert.That(line, Does.StartWith("> "));
        }
    }

    [Test]
    [Description("Somebody whom the ban does not name: only staff see it, and are warned first.")]
    public async Task OnlyMatched()
    {
        var other = await AddAccount(OtherName);
        var appeal = await PutPosted(await PutBan([other], admin: _staff));
        Assert.That(appeal.ByConnection);
        Assert.That(PublicPosts, Is.Empty);
        Assert.That(appeal.ForumThread, Is.Null);
        var card = Card(appeal).Post;
        Assert.That(card.Text.Split('\n')[0], Does.Contain("also frees the person whom it names"));
        Assert.That(card.Buttons.Select(b => b.Label), Is.EqualTo(new[] { "Accept", "Shorten the ban", "Deny" }));
        Assert.That((await ClickCard(appeal, Show)).Text, Does.Contain("has no public post"));
        Assert.That((await Read(appeal)).PublicReason, Is.Null);
    }

    #endregion

    #region The reason

    [Test]
    [Description("Staff show the reason or write their own version, and the bot puts it into the first message.")]
    public async Task ShowingTheReason()
    {
        var appeal = await PutPosted(await PutBan([Player], admin: _staff));
        Assert.That((await WriteReason(appeal, "  \n ")).Text, Does.StartWith("Please write a text."));
        Assert.That((await ClickCard(appeal, Show)).Text, Does.StartWith("Done."), "Whoever gave the ban may do it.");
        var first = Sent(appeal.ForumThread!.Value)[0];
        Assert.That(first.Post.Text, Does.Contain(BanReason).And.Not.Contain("not released"));
        Assert.That(Card(appeal).Post.Buttons.Select(b => b.Label), Does.Contain("Change the public reason").And.Not.Contain("Show the reason"));
        Assert.That(StaffLog, Has.Some.Contains($"in the public post of appeal {appeal.Id}"));

        Assert.That((await WriteReason(appeal, "a careful version")).Text, Does.StartWith("Done."));
        Assert.That(first.Post.Text, Does.Contain("a careful version").And.Not.Contain(BanReason));

        // The old button can still be there on a slow phone.
        Assert.That((await ClickCard(appeal, Show)).Text, Does.Contain("shows a reason already"));
        Assert.That(first.Post.Text, Does.Contain("a careful version"));

        await Decide(appeal);
        Assert.That((await ClickCard(appeal, Show)).Text, Does.Contain("closed already"));
    }

    [Test]
    [Description("The right is read at each click, the button only works at its place, and nobody touches a ban of their own.")]
    public async Task WhoMayShowTheReason()
    {
        var appeal = await PutPosted(await PutBan([Player], admin: _staff));
        Assert.That((await ClickCard(appeal, Show, channel: StaffChannel)).Text, Does.StartWith("This button belongs to another place"));
        await ClickCard(appeal, Show, Stranger);
        await ClickCard(appeal, Show, PlayerDiscord);
        Assert.That((await Read(appeal)).PublicReason, Is.Null);

        var own = await PutPosted(await PutBan([_staff], roles: ["Captain"]), _staff, Stranger);
        Assert.That((await ClickCard(own, Show)).Text, Does.StartWith("That is about an account of your own."));
        Assert.That((await WriteReason(own, "mine")).Text, Does.StartWith("That is about an account of your own."));

        await OnServer(async () =>
        {
            await Db.RemoveAdminAsync(_staff);
            return true;
        });
        await ClickCard(appeal, Show);
        Assert.That((await Read(appeal)).PublicReason, Is.Null, "The right was taken away a moment ago.");
    }

    #endregion

    #region When they appear

    [Test]
    [Description("Without all three channels nothing is posted, and nothing breaks. Later everything is made up for.")]
    public async Task OffIsSilent()
    {
        await Set(ClerkCVars.AppealForum, string.Empty);
        var appeal = await PutPosted(await PutBan([Player]));
        Assert.That(Discord.Threads, Is.Empty);
        Assert.That(Sent(AppealStaffChannel), Is.Empty);
        Assert.That((await ClickCard(appeal, Show)).Text, Does.StartWith("This button belongs to another place"));

        await Set(ClerkCVars.AppealForum, AppealForum.ToString());
        await Settle();
        appeal = await Beat(appeal);
        Assert.That(appeal.ForumThread, Is.Not.Null);
        Assert.That(appeal.StaffThread, Is.Not.Null);
    }

    [Test]
    [Description("If the bot may not make tags, the post appears without one.")]
    public async Task NoTags()
    {
        Discord.Fail = name => name == nameof(IClerkDiscord.EnsureTags) ? new ClerkException(ClerkErrorKind.Forbidden, "No.") : null;
        await PutPosted(await PutBan([Player]));
        Assert.That(PublicPosts.Single().Tag, Is.Null);
    }

    #endregion

    #region Faults

    [TestCase(nameof(IClerkDiscord.OpenForumPost))]
    [TestCase(nameof(IClerkDiscord.OpenThread))]
    [TestCase(nameof(IClerkDiscord.AddToThread))]
    [TestCase(nameof(IClerkDiscord.FindForumPost))]
    [Description("The answer of Discord gets lost, although it has worked. Nothing appears twice.")]
    public async Task LostAnswer(string method)
    {
        var lost = false;
        Discord.FailAfter = name =>
        {
            if (lost || name != method)
                return null;

            lost = true;
            return new ClerkException(ClerkErrorKind.Unreachable, "Lost.");
        };
        var appeal = await PutPosted(await PutBan([Player]));
        for (var i = 0; i < 5; i++)
        {
            appeal = await Beat(appeal);
        }

        Assert.That(lost);
        AssertOnce(appeal);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [Description("Discord refuses in the middle, wherever that is. The next look goes on from there, and nothing appears twice.")]
    public async Task FaultInTheMiddle(int works)
    {
        var sent = 0;
        Discord.Fail = name => name == nameof(IClerkDiscord.Send) && ++sent == works + 1
            ? new ClerkException(ClerkErrorKind.Rejected, "Not now.")
            : null;
        var appeal = await PutPosted(await PutBan([Player]));
        for (var i = 0; i < 3; i++)
        {
            appeal = await Beat(appeal);
        }

        Assert.That(sent, Is.GreaterThan(works), "There was no fault.");
        AssertOnce(appeal);
    }

    [Test]
    [Description("The bot was away when the appeal came, and has lost the connection since. After the login everything is there.")]
    public async Task AfterLogin()
    {
        await ChangeState(ClerkState.Connecting);
        var appeal = await PutPosted(await PutBan([Player]));
        Assert.That(Discord.Threads, Is.Empty);
        await ChangeState(ClerkState.Ready);
        appeal = await Read(appeal);
        AssertOnce(appeal);

        // The reason was released, but the bot did not get to it.
        await OnServer(() => Db.SetBanAppealPublicReasonAsync(appeal.Id, "released meanwhile"));
        await ChangeState(ClerkState.Connecting);
        await ChangeState(ClerkState.Ready);
        Assert.That(Text(appeal.ForumThread), Does.Contain("released meanwhile"));
        AssertOnce(appeal);
    }

    private void AssertOnce(BanAppealInfo appeal)
    {
        Assert.That(PublicPosts.Select(t => (ulong?) t.Id), Is.EqualTo(new[] { appeal.ForumThread }));
        Assert.That(PublicPosts.Single().Added, Does.Contain(PlayerDiscord));
        Assert.That(Sent(AppealStaffChannel).Select(m => (ulong?) m.Id), Is.EqualTo(new[] { appeal.StaffMessage }));
        Assert.That(appeal.StaffThread, Is.EqualTo(appeal.StaffMessage));
        foreach (var place in new[] { appeal.ForumThread!.Value, appeal.StaffThread!.Value })
        {
            var texts = Sent(place).Select(m => m.Post.Text).ToList();
            Assert.That(texts, Is.Unique);
            Assert.That(texts, Has.One.Contains("what happened"));
        }
    }

    [Test]
    [Description("If nothing has changed, Discord is left alone.")]
    public async Task Quiet()
    {
        var appeal = await PutPosted(await PutBan([Player]));
        await Beat(appeal);
        Discord.Calls.Clear();
        await Beat(appeal);
        await Beat(appeal);
        string[] mine =
        [
            nameof(IClerkDiscord.Send), nameof(IClerkDiscord.Edit), nameof(IClerkDiscord.EnsureTags), nameof(IClerkDiscord.FindForumPost),
            nameof(IClerkDiscord.AddToThread), nameof(IClerkDiscord.GetMember),
        ];
        Assert.That(Discord.Calls.Intersect(mine), Is.Empty);
    }

    [Test]
    [Description("Somebody deletes posts. For an open appeal they are made again, and what staff wrote in a thread is kept if it is there.")]
    public async Task DeletedWhileOpen()
    {
        var appeal = await PutPosted(await PutBan([Player]));
        var (post, message) = (appeal.ForumThread, appeal.StaffMessage);
        Discord.Threads.Single(t => t.Id == post).Deleted = true;
        Discord.Messages.Where(m => m.Channel == post).ToList().ForEach(m => m.Deleted = true);
        Card(appeal).Deleted = true;

        appeal = await Beat(appeal, TimeSpan.FromHours(1));
        Assert.That(PublicPosts.Single().Id, Is.EqualTo(appeal.ForumThread).And.Not.EqualTo(post));
        Assert.That(appeal.StaffMessage, Is.Not.EqualTo(message));
        Assert.That(appeal.StaffThread, Is.EqualTo(message), "The thread is still there.");
        Assert.That(Card(appeal).Post.Text, Does.Contain($"Details: <#{message}>"));
        Assert.That((await ClickCard(appeal, Show, channel: appeal.StaffThread!.Value)).Text, Does.StartWith("Done."));

        // Now the thread as well.
        Discord.Threads.Single(t => t.Id == appeal.StaffThread).Deleted = true;
        appeal = await Beat(appeal, TimeSpan.FromHours(1));
        Assert.That(appeal.StaffThread, Is.EqualTo(appeal.StaffMessage).And.Not.EqualTo(message));
        Assert.That(Sent(AppealStaffChannel), Has.Count.EqualTo(1));
        Assert.That(Text(appeal.StaffThread), Does.Contain("what happened"));
    }

    [Test]
    [Description("Posts of a closed appeal are not made again.")]
    public async Task DeletedWhenClosed()
    {
        var appeal = await PutPosted(await PutBan([Player]));
        await Decide(appeal);
        appeal = await Beat(appeal);
        Assert.That(appeal.FinishedAt, Is.Not.Null);
        PublicPosts.Single().Deleted = true;
        Card(appeal).Deleted = true;
        await ChangeState(ClerkState.Connecting);
        await ChangeState(ClerkState.Ready);
        await Beat(appeal, TimeSpan.FromHours(2));
        Assert.That(PublicPosts, Is.Empty);
        Assert.That(Sent(AppealStaffChannel), Is.Empty);
    }

    [Test]
    [Description("Discord puts a post away in which nobody writes. While the appeal is open the bot takes it out again.")]
    public async Task PutAway()
    {
        var appeal = await PutPosted(await PutBan([Player]));
        var post = PublicPosts.Single();
        post.Archived = true;
        Discord.Fail = name => name == nameof(IClerkDiscord.Edit) && post.Archived
            ? new ClerkException(ClerkErrorKind.Rejected, "The thread is archived.")
            : null;
        appeal = await Beat(appeal, TimeSpan.FromHours(1));
        await Beat(appeal, TimeSpan.FromHours(1));
        Assert.That(post.Archived, Is.False);
        Assert.That(PublicPosts, Has.Count.EqualTo(1));
    }

    #endregion

    #region The role "Appellant"

    [Test]
    [Description("Somebody without a link gets the role with their post and loses it with the decision.")]
    public async Task RoleComesAndGoes()
    {
        await MakeRole();
        var appeal = await PutPosted(await PutBan([Player]));
        Assert.That(await HasRole(PlayerDiscord));

        // Whoever leaves loses all roles.
        Discord.Leave(PlayerDiscord);
        await Settle();
        Discord.Join(PlayerDiscord, "Back again");
        await Settle();
        Assert.That(await HasRole(PlayerDiscord));

        await Decide(appeal);
        await Beat(appeal);
        Assert.That(await HasRole(PlayerDiscord), Is.False);
    }

    [Test]
    [Description("The appeal is decided while the role still waits in the slow queue. It is taken away again.")]
    public async Task RoleStillOnItsWay()
    {
        await MakeRole();
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Discord.Wait = method => method == nameof(IClerkDiscord.SetMemberRole) ? held.Task : Task.CompletedTask;
        var appeal = await PutAppeal(await PutBan([Player]));
        Clock.Now += TimeSpan.FromMinutes(1);
        await Server.WaitPost(() => _ = Clerk.Beat());
        await Until(async () => (await Read(appeal)).ForumThread != null && Discord.Calls.Contains(nameof(IClerkDiscord.SetMemberRole)));

        await Decide(appeal);
        Clock.Now += TimeSpan.FromMinutes(1);
        await Server.WaitPost(() => _ = Clerk.Beat());
        await Until(async () => (await Read(appeal)).FinishedAt != null);
        Assert.That(Discord.Members[PlayerDiscord].Roles, Does.Not.Contain(Role), "It has not arrived yet.");

        held.SetResult();
        await Settle();
        Assert.That(await HasRole(PlayerDiscord), Is.False);
        Assert.That(Discord.Calls.Count(c => c == nameof(IClerkDiscord.SetMemberRole)), Is.EqualTo(2));
    }

    /// <summary>
    /// For tests that hold something back, so that the bot can't come to rest.
    /// </summary>
    private async Task Until(Func<Task<bool>> done)
    {
        for (var i = 0; i < 200; i++)
        {
            if (await done())
                return;

            await Server.WaitRunTicks(1);
            await Task.Delay(1);
            Clock.Now += TimeSpan.FromMilliseconds(100);
        }

        Assert.Fail("It did not happen.");
    }

    [Test]
    [Description("Linked players do not need the role, and strangers and people whom a ban only matches do not get it.")]
    public async Task RoleOnlyIfNeeded()
    {
        await MakeRole();
        var other = await AddAccount(OtherName);
        await PutPosted(await PutBan([other]), user: Stranger);
        Assert.That(await HasRole(Stranger), Is.False, "There is no public post.");

        await PutPosted(await PutBan([Player]));
        Assert.That(await HasRole(PlayerDiscord));
        await LinkPlayer();
        await ChangeState(ClerkState.Connecting);
        await ChangeState(ClerkState.Ready);
        Assert.That(await HasRole(PlayerDiscord), Is.False, "They were linked while the bot was away.");
    }

    [Test]
    [Description("The appeal was closed while the bot was away, and the role is made after the appeal.")]
    public async Task RoleIsCompared()
    {
        await PutPosted(await PutBan([Player]));
        await MakeRole();
        Discord.ChangeRoles(Stranger, Role);
        await ChangeState(ClerkState.Connecting);
        await ChangeState(ClerkState.Ready);
        Assert.That((await HasRole(PlayerDiscord), await HasRole(Stranger)), Is.EqualTo((true, false)));
    }

    [Test]
    [Description("If the bot can't give the role, everything else works and staff hear about it once.")]
    public async Task RoleFault()
    {
        await MakeRole();
        Discord.Roles.Single(r => r.Id == Role).Position = 100;
        var appeal = await PutPosted(await PutBan([Player]));
        await Beat(appeal);
        await ChangeState(ClerkState.Connecting);
        await ChangeState(ClerkState.Ready);
        AssertOnce(appeal);
        Assert.That(StaffLog.Count(l => l.Contains("lets people without a link write")), Is.EqualTo(1));
    }

    [Test]
    [Description("With the role people write only in their own post. Linked players and staff write in all of them.")]
    public async Task WritingElsewhere()
    {
        await MakeRole();
        var other = await AddAccount(OtherName);
        var mine = await PutPosted(await PutBan([Player]));
        var theirs = await PutPosted(await PutBan([other]), other, Stranger);
        Assert.That(await HasRole(PlayerDiscord) && await HasRole(Stranger));

        await Say(PlayerDiscord, mine.ForumThread!.Value, "in my own post");
        await Say(StaffDiscord, mine.ForumThread!.Value, "a linked player");
        await Say(PlayerDiscord, theirs.ForumThread!.Value, "not mine");
        await Say(PlayerDiscord, theirs.ForumThread!.Value, "not mine either");
        await Say(PlayerDiscord, OtherChannel, "somewhere else");
        Assert.That(Discord.Written.Select(m => m.Text), Is.EqualTo(new[] { "in my own post", "a linked player", "somewhere else" }));
        Assert.That(Sent(theirs.ForumThread!.Value).Count(m => m.Post.Text.Contains("only write in your own appeal")), Is.EqualTo(1));
        Assert.That(SentPrivately(PlayerDiscord), Is.Empty);
    }

    #endregion

    #region Data removal

    [Test]
    [Description("The public post goes with the data of the player. The thread for staff stays, and the post does not come back.")]
    public async Task DataRemoval()
    {
        await MakeRole();
        await SetRights(AdminFlags.Permissions | AdminFlags.Ban | AdminFlags.Admin);
        await LinkPlayer();
        var other = await AddAccount(OtherName);
        var appeal = await PutPosted(await PutBan([other]), other, Stranger);
        Assert.That(await HasRole(Stranger));

        var card = await Command(PlayerDiscord, "links erase", ("user", Stranger.ToString()));
        Assert.That(card.Text, Does.Contain("The public posts will be deleted"));
        await ClickIn(card, "Confirm");
        appeal = await Beat(appeal, TimeSpan.FromSeconds(10));
        Assert.That(PublicPosts, Is.Empty);
        Assert.That(appeal.ForumThread, Is.Null);
        Assert.That(await HasRole(Stranger), Is.False);
        Assert.That(Text(appeal.StaffThread), Does.Contain("what happened"));

        var text = Card(appeal).Post.Text;
        Assert.That(text, Does.Contain("the Discord account was removed").And.Not.Contain(Stranger.ToString()));
        Assert.That(Card(appeal).Post.Buttons.Select(b => b.Label), Does.Not.Contain("Show the reason").And.Contain("Deny"));
        await Beat(appeal, TimeSpan.FromHours(2));
        Assert.That(PublicPosts, Is.Empty);
    }

    [Test]
    [Description("A linked player with a server ban: the public post goes at once, link and number when the ban is over. A later appeal keeps its post.")]
    public async Task DataRemovalDuringABan()
    {
        await SetRights(AdminFlags.Permissions | AdminFlags.Ban | AdminFlags.Admin);
        await LinkPlayer();
        var other = await AddAccount(OtherName);
        await OnServer(() => Db.AddDiscordLinkAsync(Stranger, other, Player, "test", Clock.Now));
        var ban = await PutBan([other]);
        var appeal = await PutPosted(ban, other, Stranger);
        Assert.That(PublicPosts, Has.Count.EqualTo(1));
        await Decide(appeal);
        await Beat(appeal);

        var card = await Command(PlayerDiscord, "links erase", ("user", Stranger.ToString()));
        var done = await ClickIn(card, "Confirm");
        Assert.That(done.Text, Does.Contain("when the ban is over").And.Contain("do not wait for that"));
        appeal = await Beat(appeal);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(PublicPosts, Is.Empty);
            Assert.That((appeal.ForumThread, appeal.FinishedAt != null), Is.EqualTo(((ulong?) null, true)));
            Assert.That(appeal.WhatHappened + appeal.WhyLift + appeal.WhatChanges + appeal.OtherAccounts, Is.Empty);
            Assert.That(appeal.Discord, Is.EqualTo((ulong?) Stranger), "It waits, as the link does.");
            Assert.That(Text(appeal.StaffThread), Does.Contain("what happened"));
        }

        Assert.That(await OnServer(() => Db.GetMainDiscordLinkAsync(Stranger)), Is.Not.Null);

        // They know that it is public, and have not asked again.
        var second = await PutPosted(ban, other, Stranger);
        await Beat(second, TimeSpan.FromHours(2));
        await Beat(second);
        Assert.That(PublicPosts, Has.Count.EqualTo(1));

        await OnServer(() => Bans.PardonBan(ban.Id!.Value, null));
        await Beat(second, TimeSpan.FromHours(2));
        second = await Beat(second);
        Assert.That(PublicPosts, Is.Empty);
        Assert.That(((await Read(appeal)).Discord, second.Discord), Is.EqualTo(((ulong?) null, (ulong?) null)));
        Assert.That(await OnServer(() => Db.GetMainDiscordLinkAsync(Stranger)), Is.Null);
    }

    [Test]
    [Description("The bot moves to another Discord server. Open appeals come along and can be decided there, closed ones stay.")]
    public async Task OtherDiscord()
    {
        var open = await PutPosted(await PutBan([Player]));
        var closed = await PutPosted(await PutBan([Player]));
        await Decide(closed);
        closed = await Beat(closed);
        Assert.That(await OnServer(() => Db.TakeOverBanAppealsAsync(1)), Is.EqualTo(1));
        Discord.Threads.Clear();
        Discord.Messages.Clear();

        await ChangeState(ClerkState.Connecting);
        await ChangeState(ClerkState.Ready);
        open = await Beat(open);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(open.Guild, Is.EqualTo(FakeClerkDiscord.Guild));
            Assert.That(PublicPosts.Single().Id, Is.EqualTo(open.ForumThread));
            Assert.That(Text(open.ForumThread), Does.Contain("what happened"));
            Assert.That(Text(open.StaffThread), Does.Contain("the other accounts"));
            Assert.That(Card(open).Post.Buttons.Select(b => b.Label), Does.Contain("Deny"));
            Assert.That(await Read(closed), Is.EqualTo(closed));
            Assert.That(StaffLog.Count(l => l.Contains("from another Discord server")), Is.EqualTo(1));
        }
    }

    [Test]
    [Description("If the bot can't delete the post, staff hear about it once, and it goes as soon as it can.")]
    public async Task RemovalFault()
    {
        var appeal = await PutPosted(await PutBan([Player]));
        await OnServer(() => Db.EraseDiscordDataAsync(PlayerDiscord, Clock.Now));
        Discord.Fail = name => name == nameof(IClerkDiscord.DeleteThread) ? new ClerkException(ClerkErrorKind.Forbidden, "No.") : null;
        await Beat(appeal);
        await Beat(appeal);
        Assert.That(PublicPosts, Has.Count.EqualTo(1));
        Assert.That(StaffLog.Count(l => l.Contains("can't delete the public post")), Is.EqualTo(1));

        Discord.Fail = null;
        appeal = await Beat(appeal);
        Assert.That(PublicPosts, Is.Empty);
        Assert.That(appeal.ForumThread, Is.Null);
    }

    #endregion

    [Test]
    [Description("The check says whether players can write in the forum and whether they can see the staff channel.")]
    public async Task Check()
    {
        const ulong linked = 5002;
        Assert.That(await Ask(), Does.Contain("Appellant"), "The role is missing.");
        await MakeRole();
        await MakeRole(ClerkLinkSystem.LinkedRole, linked);
        const ClerkPermissions write = ClerkPermissions.ViewChannel | ClerkPermissions.ReadHistory | ClerkPermissions.SendInThreads;
        foreach (var role in new[] { Role, linked })
        {
            Discord.RoleRights[(AppealForum, role)] = write;
            Discord.RoleRights[(AppealStaffChannel, role)] = ClerkPermissions.None;
        }

        Assert.That(await Ask(), Does.Contain("only staff see the staff channel"));

        Discord.RoleRights[(AppealForum, Role)] = ClerkPermissions.ViewChannel;
        Discord.RoleRights[(AppealForum, linked)] = write | ClerkPermissions.SendMessages;
        Discord.RoleRights[(AppealStaffChannel, linked)] = ClerkPermissions.ViewChannel;
        var bad = await Ask();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(bad, Does.Contain("\"Appellant\" can't read and write"));
            Assert.That(bad, Does.Contain("\"Linked\" can open posts of its own"));
            Assert.That(bad, Does.Contain("\"Linked\" can see the staff channel"));
            Assert.That(bad, Does.Not.Contain("only staff see the staff channel"));
        }

        await Set(ClerkCVars.AppealStaffChannel, string.Empty);
        Assert.That(await Ask(), Does.Contain("Ban appeals are switched off"));
        await Set(ClerkCVars.AppealForum, string.Empty);
        await Set(ClerkCVars.AppealChannel, string.Empty);
        Discord.Roles.Clear();
        Assert.That(await Ask(), Does.Not.Contain("Ban appeals").And.Not.Contain("Appellant").And.Contain("New Lobby"));
    }

    private async Task<string> Ask()
    {
        Clock.Now += TimeSpan.FromMinutes(1);
        var answer = await Interact(new FakeInteraction(Discord)
        {
            User = Stranger,
            Channel = StaffChannel,
            DiscordAdministrator = true,
            Kind = ClerkInteractionKind.Command,
            Route = "clerk check",
        });
        return string.Join('\n', answer.Answers.Concat(answer.FollowUps.Select(f => f.Post)).Select(a => a.Text + string.Join('\n', a.Embeds.Select(e => e.Text))));
    }
}

/// <summary>
/// The same with real rounds. Here the test player is staff.
/// </summary>
[TestOf(typeof(ClerkAppealSystem))]
public sealed class ClerkAppealPostsRoundTest : ClerkAppealTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
        DummyTicker = false,
        InLobby = true,
    };

    [SidedDependency(Side.Server)] private readonly ServerGameTicker _ticker = default!;

    [Test]
    [Description("The public post of a ban from the running round waits for its end. Staff see the appeal at once and can decide.")]
    public async Task WaitsForTheRound()
    {
        await SetRights(AdminFlags.Ban);
        await LinkPlayer();
        await Server.WaitPost(() => _ticker.StartRound());
        await Settle();
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));

        var round = _ticker.RoundId;
        var banned = new NetUserId(Guid.NewGuid());
        var ban = await PutBan([banned], rounds: [round]);
        var appeal = await PutAppeal(ban, banned, Stranger, round);
        await Pass(TimeSpan.FromMinutes(1));
        Assert.That(Discord.Threads.Where(t => t.Forum), Is.Empty);
        Assert.That(Sent(AppealStaffChannel).Single().Post.Text, Does.Contain($"waits until round {round} is over"));

        Clock.Now += TimeSpan.FromSeconds(5);
        var shown = await Click(PlayerDiscord, ClerkId.Make("appeal-post-show", appeal.Id.ToString()), AppealStaffChannel);
        Assert.That(shown.Text, Does.Contain("as soon as it is there"));
        Clock.Now += TimeSpan.FromSeconds(5);
        var denied = await Submit(PlayerDiscord, ClerkId.Make("appeal-do-deny", appeal.Id.ToString()), AppealStaffChannel, ("reason", "Not yet."));
        Assert.That(denied.Text, Does.Contain("is denied"));

        // Decided during the round: the post comes all the same, but not before.
        await Pass(TimeSpan.FromMinutes(1));
        Assert.That(Discord.Threads.Where(t => t.Forum), Is.Empty);
        Assert.That((await Read(appeal)).FinishedAt, Is.Null);

        await Server.WaitPost(() => _ticker.EndRound());
        await Pass(TimeSpan.FromMinutes(1));
        appeal = await Read(appeal);
        var post = Discord.Threads.Single(t => t.Forum);
        Assert.That(post.Id, Is.EqualTo(appeal.ForumThread));
        Assert.That(string.Join('\n', Sent(post.Id).Select(m => m.Post.Text)), Does.Contain(BanReason).And.Contain("denied").And.Contain("Not yet"));
        Assert.That((post.Locked, appeal.FinishedAt != null), Is.EqualTo((true, true)));
    }
}
