// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Reflection;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Appeals;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Roles;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// What staff decide about an appeal, what happens to the ban, and how the posts are closed. The test player is the one who appeals, and the
/// staff member is somebody who is not in the game.
/// </summary>
[TestOf(typeof(ClerkAppealSystem))]
public sealed class ClerkAppealDecisionsTest : ClerkAppealTest
{
    private const string Accept = "appeal-do-accept";
    private const string Shorten = "appeal-do-shorten";
    private const string Deny = "appeal-do-deny";
    private const string Again = "appeal-do-again";

    private const ulong StaffDiscord = 1003;
    private const string StaffName = "Quillfeather";
    private const string Why = "You wrote honestly about it.";

    private static readonly ProtoId<JobPrototype> Job = "Captain";

    private NetUserId _staff;

    private List<string> StaffLog => Sent(StaffLogChannel).Select(m => m.Post.Text).ToList();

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

    private async Task<NetUserId> AddAccount(string name, ImmutableTypedHwid? computer = null)
    {
        var account = new NetUserId(Guid.NewGuid());
        MadeAccounts.Add(account);
        await OnServer(async () =>
        {
            await Db.UpdatePlayerRecordAsync(account, name, IPAddress.Loopback, computer);
            return true;
        });
        return account;
    }

    /// <summary>
    /// Makes the posts of an appeal by hand, so that these tests only look at what comes after them.
    /// </summary>
    private async Task<BanAppealInfo> PutPosts(BanAppealInfo appeal, bool forum = true)
    {
        await OnServer(async () =>
        {
            if (forum && !appeal.ByConnection)
            {
                await Discord.EnsureTags(AppealForum, ["Open", "Ban lifted", "Ban shortened", "Denied", "Ban over"]);
                var post = await Discord.OpenForumPost(AppealForum, "The appeal", new ClerkPost("The appeal."), "Open");
                await Db.SetBanAppealPlaceAsync(appeal.Id, BanAppealPlace.ForumThread, post);
            }

            var message = await Discord.Send(AppealStaffChannel, new ClerkPost("The card."));
            await Db.SetBanAppealPlaceAsync(appeal.Id, BanAppealPlace.StaffMessage, message);
            await Db.SetBanAppealPlaceAsync(appeal.Id,
                BanAppealPlace.StaffThread,
                await Discord.OpenThread(AppealStaffChannel, "The appeal", message));
            return true;
        });
        return await Read(appeal);
    }

    private async Task<BanAppealInfo> PutAll(BanDef ban) => await PutPosts(await PutAppeal(ban));

    /// <summary>
    /// Clicks a button and sends its form. The result is what the staff member is told.
    /// </summary>
    private async Task<string> Do(string route, BanAppealInfo appeal, string? end = null, ulong user = StaffDiscord, ulong channel = AppealStaffChannel)
    {
        Clock.Now += TimeSpan.FromSeconds(5);
        var opened = await Click(user, ClerkId.Make(route, appeal.Id.ToString()), channel);
        var answer = await Submit(opened, end == null ? [("reason", Why)] : [("reason", Why), ("end", end)]);
        return answer.Text!;
    }

    private FakeThread Thread(ulong? id) => Discord.Threads.Single(t => t.Id == id);

    private List<string> Public(BanAppealInfo appeal) => Sent(appeal.ForumThread!.Value).Skip(1).Select(m => m.Post.Text).ToList();

    private Task<int> CountUnbans()
    {
        return OnServer(async () =>
        {
            for (var i = 1; i < 10; i++)
            {
                if (await Db.GetNextDiscordActionAsync(_staff, [DiscordActionKind.Unban], i, ClerkActions.Window, Clock.Now) == null)
                    return i - 1;
            }

            return 10;
        });
    }

    [Test]
    [Description("Accepting lifts the ban, answers in the public post without a name of staff, closes it, and is logged and counted.")]
    public async Task Accepting()
    {
        var ban = await PutBan([Player], admin: _staff);
        var appeal = await PutAll(ban);
        Assert.That(await Do(Accept, appeal), Does.StartWith("The appeal is accepted."));

        Assert.That((await Read(ban)).Unban?.UnbanningAdmin, Is.EqualTo((NetUserId?) _staff), "Whoever gave a ban may lift it.");
        appeal = await Read(appeal);
        var post = Thread(appeal.ForumThread);
        var answer = Public(appeal).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(appeal.Status, Is.EqualTo(BanAppealStatus.Accepted));
            Assert.That(appeal.AppliedAt, Is.Not.Null);
            Assert.That(appeal.FinishedAt, Is.Not.Null);
            Assert.That(appeal.DecidedBy, Is.EqualTo((NetUserId?) _staff));
            Assert.That(answer, Does.Contain("accepted").And.Contain(Why));
            Assert.That(answer, Does.Not.Contain(StaffName).And.Not.Contain(StaffDiscord.ToString()));
            Assert.That((post.Locked, post.Archived, post.Tag), Is.EqualTo((true, true, "Ban lifted")));
            Assert.That(Sent(appeal.StaffThread!.Value).Select(m => m.Post.Text), Has.One.Contains($"Accepted by {StaffName}"));
            Assert.That(StaffLog, Has.Some.Contains($"accepts appeal {appeal.Id} and lifts ban {ban.Id}"));
            Assert.That(StaffLog, Has.Some.Contains("result").And.Contains("is lifted"));
        }

        Assert.That(await CountUnbans(), Is.EqualTo(1));
        Assert.That(await Do(Accept, appeal), Does.StartWith("This appeal has been decided already."));
        Assert.That(await CountUnbans(), Is.EqualTo(1), "Nothing happened, so it does not count.");
    }

    [Test]
    [Description("Shortening only takes an earlier end in the future. Reason and severity of the ban stay.")]
    public async Task Shortening()
    {
        var ban = await PutBan([Player], DateTimeOffset.UtcNow.AddDays(10));
        var appeal = await PutAll(ban);
        foreach (var unreadable in new[] { "soon", "0x3 days", "-3 days", "99999 weeks", "31.1.2030" })
        {
            Assert.That(await Do(Shorten, appeal, unreadable), Does.StartWith("That is no end that can be read."), unreadable);
        }

        foreach (var bad in new[] { "0 days", "2 weeks", "2020-01-31", "2190-01-31 18:00" })
        {
            Assert.That(await Do(Shorten, appeal, bad), Does.StartWith("The new end has to be"), bad);
        }

        Assert.That((await Read(appeal)).IsOpen);
        Assert.That(await CountUnbans(), Is.Zero);

        Assert.That(await Do(Shorten, appeal, "3 Days"), Does.Contain("is shortened"));
        var changed = await Read(ban);
        appeal = await Read(appeal);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(changed.ExpirationTime, Is.EqualTo(DateTimeOffset.UtcNow.AddDays(3)).Within(TimeSpan.FromMinutes(5)));
            Assert.That((changed.Reason, changed.Severity, changed.Unban), Is.EqualTo((ban.Reason, ban.Severity, (UnbanDef?) null)));
            Assert.That(appeal.Status, Is.EqualTo(BanAppealStatus.Shortened));
            Assert.That(appeal.OldExpiration, Is.EqualTo(ban.ExpirationTime).Within(TimeSpan.FromSeconds(1)));
            Assert.That(appeal.RetryAt, Is.EqualTo(Clock.Now.AddDays(30)).Within(TimeSpan.FromMinutes(1)));
            Assert.That(Public(appeal).Single(), Does.Contain(ClerkText.Time(appeal.NewExpiration!.Value)));
            Assert.That(Thread(appeal.ForumThread).Tag, Is.EqualTo("Ban shortened"));
        }

        Assert.That(await CountUnbans(), Is.EqualTo(1));
    }

    [Test]
    [Description("A ban without an end can be given one, also as a date.")]
    public async Task ShorteningWithDate()
    {
        var ban = await PutBan([Player]);
        var appeal = await PutAll(ban);
        var end = DateTimeOffset.UtcNow.AddDays(40).ToString("yyyy-MM-dd");
        Assert.That(await Do(Shorten, appeal, end + " 18:30"), Does.Contain("is shortened"));
        Assert.That((await Read(ban)).ExpirationTime, Is.EqualTo(DateTimeOffset.Parse(end + "T18:30:00Z")));
    }

    [Test]
    [Description("A denial is final only for server bans without an end. For the others there is another appeal after 30 days.")]
    public async Task Denying()
    {
        var never = await PutBan([Player]);
        var some = await PutBan([Player], DateTimeOffset.UtcNow.AddYears(1));
        var role = await PutBan([Player], roles: [Job]);
        foreach (var ban in new[] { never, some, role })
        {
            var appeal = await PutAll(ban);
            Assert.That(await Do(Deny, appeal), Does.Contain("is denied"));
            appeal = await Read(appeal);
            Assert.That((await Read(ban)).Unban, Is.Null);
            Assert.That(appeal.Status, Is.EqualTo(BanAppealStatus.Denied));
            Assert.That(appeal.FinishedAt, Is.Not.Null);
            Assert.That(appeal.NeverAgain, Is.EqualTo(ban == never));
            Assert.That(appeal.RetryAt, ban == never ? Is.Null : Is.EqualTo(Clock.Now.AddDays(30)).Within(TimeSpan.FromMinutes(1)));
            Assert.That(Public(appeal).Single(), Does.Contain(Why).And.Contain(ban == never ? "final" : "another appeal is possible"));
            Assert.That(Thread(appeal.ForumThread).Tag, Is.EqualTo("Denied"));
        }

        Assert.That(await CountUnbans(), Is.Zero);
    }

    [Test]
    [Description("Whoever gave the ban, also on another account that they had once, can't deny the appeal, but may accept it.")]
    public async Task OwnBanIsNotDenied()
    {
        var old = await AddAccount("Oldquill");
        await OnServer(async () =>
        {
            await Db.AddDiscordLinkAsync(StaffDiscord, old, Player, "test", Clock.Now);
            await Db.RemoveDiscordLinkAsync(old, Player, "test", Clock.Now);
            return true;
        });

        foreach (var admin in new[] { _staff, old })
        {
            var ban = await PutBan([Player], admin: admin);
            var appeal = await PutAll(ban);
            Assert.That(await Do(Deny, appeal), Does.StartWith("You gave this ban yourself."));
            Assert.That((await Read(appeal)).IsOpen);
            Assert.That(await Do(Accept, appeal), Does.StartWith("The appeal is accepted."));
            Assert.That((await Read(ban)).Unban, Is.Not.Null);
        }
    }

    [Test]
    [Description("An owner may deny the appeal against their own ban, and decide about one that hits their own account.")]
    public async Task OwnerDecidesEverything()
    {
        await Set(ClerkCVars.OwnerIds, StaffDiscord.ToString());
        await Set(ClerkCVars.StaffUnbansPerHour, 1);
        var appeal = await PutAll(await PutBan([Player], DateTimeOffset.UtcNow.AddDays(100), _staff));
        Assert.That(await Do(Deny, appeal), Does.Contain("is denied. The player can appeal again after the waiting time."));
        appeal = await Read(appeal);
        Assert.That(appeal.RetryAt, Is.EqualTo(Clock.Now.AddDays(30)).Within(TimeSpan.FromMinutes(1)));

        for (var i = 0; i < 2; i++)
        {
            var ban = await PutBan([Player, _staff], roles: [Job]);
            Assert.That(await Do(Accept, await PutAll(ban)), Does.StartWith("The appeal is accepted."));
            Assert.That((await Read(ban)).Unban, Is.Not.Null);
        }
    }

    [TestCase(false, "9999 months")]
    [TestCase(true, null)]
    [Description("Whoever gave the ban can't put the player off by making it hardly shorter: there is no waiting time, so somebody else can decide.")]
    public async Task OwnBanHardlyShortened(bool ends, string? end)
    {
        var ban = await PutBan([Player], ends ? DateTimeOffset.UtcNow.AddDays(10) : null, _staff);
        var appeal = await PutAll(ban);
        end ??= ban.ExpirationTime!.Value.AddMinutes(-1).UtcDateTime.ToString("yyyy-MM-dd HH:mm");
        Assert.That(await Do(Shorten, appeal, end), Does.Contain("is shortened").And.Contain("You gave this ban yourself"));
        appeal = await Read(appeal);
        using (Assert.EnterMultipleScope())
        {
            Assert.That((appeal.Status, appeal.RetryAt, appeal.NeverAgain), Is.EqualTo((BanAppealStatus.Shortened, (DateTimeOffset?) null, false)));
            Assert.That(appeal.FinishedAt, Is.Not.Null);
            Assert.That(Public(appeal).Single(), Does.Contain("possible at once").And.Not.Contain(StaffName));
        }

        // It throws if the appeal is not taken.
        var second = await PutAll(await Read(ban));
        Assert.That(await Do(Deny, second), Does.StartWith("You gave this ban yourself."));
    }

    [Test]
    [Description("Nobody decides about a ban that hits an account or computer of their own, or about an appeal of their own.")]
    public async Task NotAboutOneself()
    {
        var computer = new ImmutableTypedHwid([1, 2, 3, 4], HwidType.Modern);
        var second = await AddAccount("Second", computer);
        await OnServer(() => Db.AddDiscordLinkAsync(StaffDiscord, second, Player, "test", Clock.Now));

        // Role bans, since a server ban on any account of theirs takes all rights on Discord away.
        var both = await PutAppeal(await PutBan([Player, second], roles: [Job]));
        var machine = await PutAppeal(await PutBan([Player], roles: [Job], computers: [computer]));
        var matched = await PutAppeal(await PutBan([Player], roles: [Job]), second, StaffDiscord);
        Assert.That(matched.ByConnection);
        foreach (var appeal in new[] { both, machine, matched })
        {
            await PutPosts(appeal);
            foreach (var route in new[] { Accept, Shorten, Deny })
            {
                Assert.That(await Do(route, appeal, route == Shorten ? "1 day" : null), Does.Contain("Somebody else has to do it."), route);
            }

            Assert.That((await Read(appeal)).IsOpen);
        }

        await OnServer(() => Db.DecideBanAppealAsync(both.Id, new BanAppealDecision(BanAppealStatus.Denied, Player, "No.") { NeverAgain = true }, Clock.Now));
        Assert.That(await Do(Again, both), Does.Contain("Somebody else has to do it."));
        Assert.That((await Read(both)).AllowedAt, Is.Null);
    }

    [Test]
    [Description("Of two clicks at the same moment only one counts.")]
    public async Task TwoAtOnce()
    {
        var ban = await PutBan([Player]);
        var appeal = await PutAll(ban);
        FakeInteraction Form(string route) => new(Discord)
        {
            User = StaffDiscord,
            Channel = AppealStaffChannel,
            Kind = ClerkInteractionKind.Form,
            Route = ClerkId.Make(route, appeal.Id.ToString()),
            Values = new Dictionary<string, string> { ["reason"] = Why },
        };

        var forms = new[] { Form(Accept), Form(Accept), Form(Deny) };
        foreach (var form in forms)
        {
            Discord.Interact(form);
        }

        await Settle();
        Assert.That(forms.Count(f => f.Text!.StartsWith("This appeal has been decided already.")), Is.EqualTo(2));
        appeal = await Read(appeal);
        Assert.That((await Read(ban)).Unban != null, Is.EqualTo(appeal.Status == BanAppealStatus.Accepted));
        Assert.That(await CountUnbans(), Is.EqualTo(appeal.Status == BanAppealStatus.Accepted ? 1 : 0));
        Assert.That(Public(appeal), Has.Count.EqualTo(1));
    }

    [Test]
    [Description("Accepting and shortening share the limit of lifted bans. Denying is always possible.")]
    public async Task Limit()
    {
        await Set(ClerkCVars.StaffUnbansPerHour, 1);
        Assert.That(await Do(Shorten, await PutAll(await PutBan([Player])), "1 day"), Does.Contain("is shortened"));
        var ban = await PutBan([Player]);
        var appeal = await PutAll(ban);
        Assert.That(await Do(Accept, appeal), Does.StartWith("That was your last lifted ban"));
        Assert.That((await Read(ban)).Unban, Is.Null);
        Assert.That((await Read(appeal)).IsOpen);
        Assert.That(await Do(Deny, appeal), Does.Contain("is denied"));
    }

    [Test]
    [Description("Link, right, place, stop switch and reason are looked at when the form comes back.")]
    public async Task Refusals()
    {
        var ban = await PutBan([Player]);
        var appeal = await PutAll(ban);
        Assert.That(await Do(Accept, appeal, user: Stranger), Does.Not.Contain("accepted"));
        Assert.That(await Do(Accept, appeal, channel: OtherChannel), Does.StartWith("This button belongs to another place"));

        Clock.Now += TimeSpan.FromSeconds(5);
        var empty = await Submit(StaffDiscord, ClerkId.Make(Accept, appeal.Id.ToString()), AppealStaffChannel, ("reason", "\u200b "));
        Assert.That(empty.Text, Does.StartWith("Please write a reason."));

        await Server.WaitPost(() => Clerk.SetStaffActions(false, "test"));
        Assert.That(await Do(Accept, appeal), Does.StartWith("Staff actions from Discord are switched off."));
        await Server.WaitPost(() => Clerk.SetStaffActions(true, "test"));

        await OnServer(async () =>
        {
            await Db.RemoveAdminAsync(_staff);
            return true;
        });
        Assert.That(await Do(Accept, appeal), Does.Contain("Ban").And.Not.Contain("accepted"));

        // A right without the confirmation in the game.
        await SetRights(AdminFlags.Ban);
        await LinkPlayer(Stranger, false);
        Assert.That(await Do(Accept, appeal, user: Stranger), Does.Not.Contain("accepted"));

        Assert.That((await Read(ban)).Unban, Is.Null);
        Assert.That((await Read(appeal)).IsOpen);
    }

    [Test]
    [Description("If the server stopped between the decision and the ban, it is done at the next start, but not while the stop switch is on.")]
    public async Task CrashInBetween()
    {
        var lift = await PutBan([Player]);
        var shorten = await PutBan([Player]);
        var late = await PutBan([Player]);
        var end = DateTimeOffset.UtcNow.AddDays(5);
        var lifted = await PutAll(lift);
        var shortened = await PutAll(shorten);
        var tooLate = await PutAll(late);
        await OnServer(async () =>
        {
            await Db.DecideBanAppealAsync(lifted.Id, new BanAppealDecision(BanAppealStatus.Accepted, _staff, Why), Clock.Now);
            await Db.DecideBanAppealAsync(shortened.Id,
                new BanAppealDecision(BanAppealStatus.Shortened, _staff, Why) { NewExpiration = end },
                Clock.Now);
            await Db.DecideBanAppealAsync(tooLate.Id,
                new BanAppealDecision(BanAppealStatus.Shortened, _staff, Why) { NewExpiration = DateTimeOffset.UtcNow.AddMinutes(-1) },
                Clock.Now);
            return true;
        });

        await Server.WaitPost(() => Clerk.SetStaffActions(false, "test"));
        await Pass(TimeSpan.FromMinutes(1));
        Assert.That((await Read(lift)).Unban, Is.Null);
        Assert.That(Public(lifted), Is.Empty, "Nothing is promised that has not happened.");

        await Server.WaitPost(() => Clerk.SetStaffActions(true, "test"));
        await Pass(TimeSpan.FromMinutes(1));
        Assert.That((await Read(lift)).Unban?.UnbanningAdmin, Is.EqualTo((NetUserId?) _staff));
        Assert.That((await Read(shorten)).ExpirationTime, Is.EqualTo(end).Within(TimeSpan.FromSeconds(1)));
        Assert.That((await Read(late)).Unban, Is.Not.Null, "The new end was over before the server came back.");
        foreach (var appeal in new[] { lifted, shortened, tooLate })
        {
            Assert.That((await Read(appeal)).FinishedAt, Is.Not.Null);
            Assert.That(Public(appeal), Has.Count.EqualTo(1));
            Assert.That(StaffLog.Count(l => l.Contains($"Appeal {appeal.Id}\\: ban")), Is.EqualTo(1));
        }
    }

    [Test]
    [Description("A ban that is lifted in the game or ends by itself closes its appeal. One that still counts does not.")]
    public async Task BanEnds()
    {
        var ban = await PutBan([Player]);
        var lifted = await PutAll(ban);
        var other = await PutAll(await PutBan([Player]));
        await OnServer(() => Bans.PardonBan(ban.Id!.Value, null));
        await Pass(TimeSpan.FromMinutes(1));
        lifted = await Read(lifted);
        Assert.That((lifted.Status, lifted.DecidedBy, lifted.FinishedAt != null), Is.EqualTo((BanAppealStatus.Ended, (NetUserId?) null, true)));
        Assert.That(Public(lifted).Single(), Does.Contain("The ban is over"));
        Assert.That((Thread(lifted.ForumThread).Locked, Thread(lifted.ForumThread).Tag), Is.EqualTo((true, "Ban over")));
        Assert.That((await Read(other)).IsOpen);

        // The click comes before the bot has noticed it.
        var brief = await PutBan([Player]);
        var late = await PutAll(brief);
        await OnServer(() => Bans.PardonBan(brief.Id!.Value, null));
        Assert.That(await Do(Accept, late), Does.StartWith("This ban is over already."));
        Assert.That((await Read(late)).Status, Is.EqualTo(BanAppealStatus.Ended));
        Assert.That(await CountUnbans(), Is.Zero);
    }

    [Test]
    [Description("Role bans go out of the memory of the game at once, also for a player who is only matched.")]
    public async Task RoleBanInMemory()
    {
        var made = await OnServer(() =>
        {
            var info = new CreateRoleBanInfo("Because.");
            info.AddUser(Player, "Player");
            info.AddJob(Job);
            return Bans.CreateRoleBanAsync(info);
        });
        await Server.WaitAssertion(() => Assert.That(Bans.GetJobBans(Player), Does.Contain(Job)));

        Assert.That(await Do(Accept, await PutAll(made)), Does.StartWith("The appeal is accepted."));
        await Server.WaitAssertion(() => Assert.That(Bans.GetJobBans(Player) ?? [], Does.Not.Contain(Job)));

        // As if the player had come in from the computer of somebody else who is banned.
        var bob = await AddAccount("Bob");
        var other = await PutBan([bob], roles: [Job]);
        await Server.WaitPost(() =>
        {
            var field = typeof(BanManager).GetField("_cachedRoleBans", BindingFlags.Instance | BindingFlags.NonPublic);
            ((Dictionary<ICommonSession, List<BanDef>>) field!.GetValue(Bans)!)[ServerSession!].Add(other);
        });
        await Server.WaitAssertion(() => Assert.That(Bans.GetJobBans(Player), Does.Contain(Job)));
        Assert.That(await Do(Accept, await PutAll(other)), Does.StartWith("The appeal is accepted."));
        await Server.WaitAssertion(() => Assert.That(Bans.GetJobBans(Player) ?? [], Does.Not.Contain(Job)));
    }

    [Test]
    [Description("Staff can allow another appeal after a final answer, once and with a reason that stays with staff.")]
    public async Task AllowingAnother()
    {
        var ban = await PutBan([Player]);
        var appeal = await PutAll(ban);
        Assert.That(await Do(Again, appeal), Does.StartWith("Nothing stands in the way"));
        await Do(Deny, appeal);
        var answers = Public(appeal).Count;

        Assert.That(await Do(Again, appeal), Does.StartWith("Another appeal against ban"));
        appeal = await Read(appeal);
        Assert.That((appeal.AllowedBy, appeal.AllowedReason, appeal.FinishedAt != null), Is.EqualTo(((NetUserId?) _staff, Why, true)));
        Assert.That(StaffLog, Has.Some.Contains("allows another appeal"));
        Assert.That(Public(appeal), Has.Count.EqualTo(answers), "Nothing new in public.");
        Assert.That(Sent(appeal.StaffThread!.Value).Select(m => m.Post.Text), Has.One.Contains("allows another appeal"));
        Assert.That(await Do(Again, appeal), Does.StartWith("Nothing stands in the way"));

        // It throws if the appeal is not taken.
        await PutAppeal(ban);
    }

    [Test]
    [Description("Faults at Discord neither lose the answer nor bring it twice.")]
    public async Task FaultsAtDiscord()
    {
        await OverrideCVar(Side.Server, RTCVars.FailureLogLevel, LogLevel.Error); // The bot warns in the log.
        var ban = await PutBan([Player]);
        var appeal = await PutAll(ban);

        // The answers arrive, but the bot does not hear that for a while. Somebody has also deleted the tags of the forum.
        Discord.Tags.Clear();
        var broken = true;
        Discord.FailAfter = method => broken && method == nameof(IClerkDiscord.Send)
            ? new ClerkException(ClerkErrorKind.Unreachable, "The answer got lost.")
            : null;
        Assert.That(await Do(Accept, appeal), Does.StartWith("The appeal is accepted."));
        Assert.That((await Read(ban)).Unban, Is.Not.Null, "The ban does not wait for Discord.");
        for (var i = 0; i < 6; i++)
        {
            await Pass(TimeSpan.FromSeconds(30));
        }

        Assert.That((await Read(appeal)).FinishedAt, Is.Null);
        broken = false;
        for (var i = 0; i < 6; i++)
        {
            await Pass(TimeSpan.FromSeconds(30));
        }

        Assert.That((await Read(appeal)).FinishedAt, Is.Not.Null);
        Assert.That(Public(appeal), Has.Count.EqualTo(1));
        Assert.That(Sent(appeal.StaffThread!.Value).Count(m => m.Post.Text.Contains("Accepted by")), Is.EqualTo(1));
        Assert.That((Thread(appeal.ForumThread).Locked, Thread(appeal.ForumThread).Tag), Is.EqualTo((true, "Open")));
    }

    [Test]
    [Description("A public post that somebody has deleted does not keep the appeal unfinished.")]
    public async Task PostIsGone()
    {
        await OverrideCVar(Side.Server, RTCVars.FailureLogLevel, LogLevel.Error); // The bot warns in the log.
        var appeal = await PutAll(await PutBan([Player]));
        Thread(appeal.ForumThread).Deleted = true;
        Assert.That(await Do(Deny, appeal), Does.Contain("is denied"));
        Assert.That((await Read(appeal)).FinishedAt, Is.Not.Null);
    }

    [Test]
    [Description("An appeal can be decided during the round of its ban. The answer comes as soon as there is a public post.")]
    public async Task DecidedDuringTheRound()
    {
        var round = 0;
        await Server.WaitPost(() => round = SEntMan.System<ServerGameTicker>().RoundId);
        var ban = await PutBan([Player]);
        var appeal = await PutPosts(await PutAppeal(ban, waitForRound: round), false);
        Assert.That(await Do(Accept, appeal), Does.StartWith("The appeal is accepted."));
        Assert.That((await Read(ban)).Unban, Is.Not.Null);
        appeal = await Read(appeal);
        Assert.That((appeal.FinishedAt, appeal.ForumThread), Is.EqualTo(((DateTimeOffset?) null, (ulong?) null)));
        Assert.That(Discord.Threads.Where(t => t.Forum), Is.Empty);

        await OnServer(async () =>
        {
            var post = await Discord.OpenForumPost(AppealForum, "The appeal", new ClerkPost("The appeal."), null);
            return await Db.SetBanAppealPlaceAsync(appeal.Id, BanAppealPlace.ForumThread, post);
        });
        await Discord.EnsureTags(AppealForum, ["Ban lifted"]);
        await Pass(TimeSpan.FromMinutes(1));
        appeal = await Read(appeal);
        Assert.That(appeal.FinishedAt, Is.Not.Null);
        Assert.That(Public(appeal).Single(), Does.Contain("accepted"));
    }

    [Test]
    [Description("The appeal of somebody who is only matched is decided among staff, and nothing of it becomes public.")]
    public async Task OnlyMatched()
    {
        var bob = await AddAccount("Bob");
        var ban = await PutBan([bob]);
        var appeal = await PutPosts(await PutAppeal(ban));
        Assert.That(appeal.ByConnection);
        Assert.That(await Do(Deny, appeal), Does.Contain("is denied"));
        Assert.That((await Read(appeal)).FinishedAt, Is.Not.Null);
        Assert.That(Discord.Threads.Where(t => t.Forum), Is.Empty);

        // It throws if the denial stands in the way of the one whom the ban names.
        Assert.That((await PutAppeal(ban, bob, Stranger)).ByConnection, Is.False);
    }
}
