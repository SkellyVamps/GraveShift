// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using System.Net;
using Content.Goobstation.Server._GraveShift.Discord.Notices;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Server.Database;
using Content.Server.GameTicking;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// Private messages of the bot: who is offered them, who gets them, and what they say.
/// </summary>
[TestOf(typeof(ClerkNoticesSystem))]
public sealed class ClerkNoticesTest : ClerkTest
{
    private const ulong Third = 1003;

    private const string Engineering = "Engineering";
    private const string Medical = "Medical";

    private const string On = "I write to you.";
    private const string Off = "I say nothing.";

    /// <summary>
    /// The outbox sends one private message in this time.
    /// </summary>
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    // A real round, since its end is what the messages are about.
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
        DummyTicker = false,
        InLobby = true,
    };

    [SidedDependency(Side.Server)] private readonly ServerGameTicker _ticker = default!;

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
    /// Makes an account and links it to somebody without the bot noticing, as if that had been long ago. The first one is the main account.
    /// </summary>
    private async Task<NetUserId> AddLinked(string name, ulong user = PlayerDiscord)
    {
        var account = await AddAccount(name);
        await OnServer(() => Db.AddDiscordLinkAsync(user, account, Player, "test", Clock.Now));
        return account;
    }

    private Task<DiscordNotices> Notices(ulong user = PlayerDiscord) => OnServer(() => Db.GetDiscordNoticesAsync(user));

    private Task Switch(ulong user, bool? standing, bool? bans)
    {
        return OnServer(() => Db.SetDiscordNoticesAsync(user, standing, bans, Clock.Now));
    }

    private async Task AddChange(NetUserId account, string department, int amount, int round)
    {
        var result = await OnServer(() => Db.ApplyStandingChangeAsync(new StandingChange
        {
            ReceiverUserId = account.UserId,
            Department = department,
            Amount = amount,
            Kind = (int) StandingMath.KindOf(amount),
            Status = (int) StandingChangeStatus.Applied,
            Reason = "test",
            RoundId = round,
            IssuedAt = DateTime.UtcNow,
        }, 1000));
        Assert.That(result?.Applied, Is.EqualTo(amount));
    }

    /// <summary>
    /// Plays a round in which these points move, up to its end.
    /// </summary>
    /// <returns>The number of the round.</returns>
    private async Task<int> PlayRound(params (NetUserId Account, string Department, int Amount)[] changes)
    {
        await Server.WaitPost(() => _ticker.StartRound());
        await Settle();
        var round = _ticker.RoundId;
        foreach (var (account, department, amount) in changes)
        {
            await AddChange(account, department, amount, round);
        }

        await Pass(TimeSpan.FromMinutes(1));
        Assert.That(Discord.Messages.Where(m => m.Private), Is.Empty, "Nothing is told during a round.");

        await Server.WaitPost(() => _ticker.EndRound());
        await Settle();
        return round;
    }

    #endregion

    #region The offer and the settings

    [Test]
    [Description("A new link brings the offer, once and only to that person. Each button does what it says.")]
    public async Task OfferAfterLinking()
    {
        var account = await AddAccount("Player");
        var code = Guid.NewGuid();
        await OnServer(async () =>
        {
            await Db.SetLinkingCode(account, code);
            return true;
        });

        var linked = await CommandIn(PlayerDiscord, LinkChannel, "link", ("code", code.ToString()));
        Assert.That(linked.Text, Does.StartWith("You are in the book"));
        var (offer, isPrivate) = linked.FollowUps.Single();
        Assert.That(isPrivate);
        Assert.That(offer.Buttons.Select(b => b.Label), Is.EqualTo(new[] { "Standing", "Ended bans", "No, thank you" }));
        Assert.That(await Notices(), Is.EqualTo(new DiscordNotices(false, false, Clock.Now)), "Nothing is on before they click.");

        var click = await Click(PlayerDiscord, offer.Buttons[0].Id);
        Assert.That(click.Acknowledged, Is.EqualTo(ClerkAck.Update), "The offer goes away.");
        Assert.That(click.Text, Does.Contain($"standing, {On}").And.Contain($"ended, {Off}"));
        Assert.That(await Notices(), Is.EqualTo(new DiscordNotices(true, false, Clock.Now)));

        click = await ClickIn(click, "Ended bans: switch on");
        Assert.That(await Notices(), Is.EqualTo(new DiscordNotices(true, true, Clock.Now)));
        click = await ClickIn(click, "Standing: switch off");
        Assert.That(click.Text, Does.Contain($"standing, {Off}").And.Contain($"ended, {On}"));
        Assert.That(await Notices(), Is.EqualTo(new DiscordNotices(false, true, Clock.Now)));
        Assert.That(click.FollowUps, Is.Empty);

        Assert.That((await Command(PlayerDiscord, "link", ("code", code.ToString()))).FollowUps, Is.Empty, "It comes once.");
    }

    [Test]
    [Description("Who linked before gets the offer with their next private answer. Strangers get none, and nobody does while they unlink.")]
    public async Task OfferForEarlierLinks()
    {
        await AddLinked("Player");

        Assert.That((await Command(Stranger, "link", ("code", "wrong"))).FollowUps, Is.Empty);
        var unlink = await Command(PlayerDiscord, "unlink");
        Assert.That(unlink.FollowUps, Is.Empty);
        Assert.That((await ClickIn(unlink, "Cancel")).FollowUps, Is.Empty);
        Assert.That((await Notices()).OfferedAt, Is.Null);

        var answer = await Command(PlayerDiscord, "link", ("code", "wrong"));
        var offer = answer.FollowUps.Single().Post;
        var declined = await Click(PlayerDiscord, offer.Buttons.Single(b => b.Label == "No, thank you").Id);
        Assert.That(declined.Text, Does.Contain("/messages"));
        Assert.That(declined.Answers.Last().Buttons, Is.Empty);
        Assert.That(await Notices(), Is.EqualTo(new DiscordNotices(false, false, Clock.Now)));
        Assert.That((await Command(PlayerDiscord, "link", ("code", "wrong"))).FollowUps, Is.Empty);
    }

    [Test]
    [Description("The offer that can't be shown does no harm to the answer.")]
    public async Task OfferFails()
    {
        await AddLinked("Player");
        await OverrideCVar(Side.Server, RTCVars.FailureLogLevel, LogLevel.Error); // The bot warns in the log.
        Discord.Fail = method => method == nameof(IClerkInteraction.FollowUp) ? new ClerkException(ClerkErrorKind.Gone, "test") : null;
        var answer = await Command(PlayerDiscord, "link", ("code", "wrong"));
        Assert.That(answer.Answers.Single().Text, Does.StartWith("That code is wrong"));
    }

    [Test]
    [Description("The command shows and changes one's own settings, needs a link, and makes the offer needless.")]
    public async Task TheCommand()
    {
        var refused = await Command(Stranger, "messages", ("standing", "true"));
        Assert.That(refused.Text, Does.StartWith("I don't know who you are"));
        Assert.That((await Click(Stranger, "nc:notices:standing-on")).FollowUps.Single().Private);
        Assert.That(await Notices(Stranger), Is.EqualTo(DiscordNotices.None));

        await AddLinked("Player");
        var shown = await Command(PlayerDiscord, "messages");
        Assert.That(shown.Acknowledged, Is.EqualTo(ClerkAck.Private));
        Assert.That(shown.Text, Does.Contain($"standing, {Off}").And.Contain($"ended, {Off}"));
        Assert.That(shown.FollowUps, Is.Empty);

        async Task Check(bool standing, bool bans)
        {
            var notices = await Notices();
            Assert.That((notices.Standing, notices.BanEnd), Is.EqualTo((standing, bans)));
        }

        await Command(PlayerDiscord, "messages", ("standing", "true"), ("bans", "true"));
        await Check(true, true);
        await Command(PlayerDiscord, "messages", ("standing", "false"));
        await Check(false, true);
        await Command(PlayerDiscord, "messages");
        await Check(false, true);

        // An id that the bot never made.
        var forged = await Click(PlayerDiscord, "nc:notices:everything");
        Assert.That(forged.Answers, Is.Empty);
        Assert.That(forged.FollowUps.Single().Post.Text, Is.EqualTo("I have no form for that."));
        await Check(false, true);
    }

    #endregion

    #region After a round

    [Test]
    [Description("After a round, only those who asked and whose points moved get one message, without buttons.")]
    public async Task AfterRound()
    {
        Discord.Join(Third, "Somebody else");
        var player = await AddLinked("Player");
        var silent = await AddLinked("Silent", Stranger);
        await AddLinked("Unmoved", Third);
        await Switch(PlayerDiscord, true, null);
        await Switch(Stranger, false, true);
        await Switch(Third, true, true);
        await AddChange(player, Medical, 10, 0);

        var round = await PlayRound(
            (player, Medical, -2),
            (player, Engineering, 2),
            (player, Engineering, 1),
            (silent, Engineering, 3));
        var post = SentPrivately(PlayerDiscord).Single().Post;
        Assert.That(post.Text, Is.EqualTo($"Round {round} is in the books. This is what it did to your standing.\nEngineering +3\nMedical -2"));
        Assert.That(post.Buttons, Is.Empty, "The bot does not hear clicks in private messages.");

        await Server.WaitPost(() => _ticker.RestartRound());
        await Settle();
        await Pass(Interval);
        await Pass(Interval);
        Assert.That(Discord.Messages.Count(m => m.Private), Is.EqualTo(1));
    }

    [Test]
    [Description("With several accounts, one message names those whose points have moved.")]
    public async Task SeveralAccounts()
    {
        await AddLinked("Main");
        var second = await AddLinked("Sec_ond");
        await Switch(PlayerDiscord, true, null);

        await PlayRound((second, Engineering, 4));
        Assert.That(SentPrivately(PlayerDiscord).Single().Post.Text, Does.EndWith("\nSec\\_ond:\nEngineering +4"));
    }

    [Test]
    [Description("Messages go out one after the other. Whoever switches them off before their turn gets none.")]
    public async Task SwitchedOffWhileWaiting()
    {
        ulong[] people = [PlayerDiscord, Stranger, Third];
        Discord.Join(Third, "Somebody else");
        var changes = new (NetUserId, string, int)[people.Length];
        for (var i = 0; i < people.Length; i++)
        {
            changes[i] = (await AddLinked($"Player{i}", people[i]), Engineering, 1);
            await Switch(people[i], true, null);
        }

        await PlayRound(changes);
        Assert.That(Discord.Messages.Count(m => m.Private), Is.EqualTo(1));

        // One of the two is next and may still get theirs, the other may not. The command would move the clock.
        foreach (var person in people.Where(p => SentPrivately(p).Count == 0))
        {
            await Switch(person, false, null);
        }

        await Pass(Interval);
        await Pass(Interval);
        Assert.That(Discord.Messages.Count(m => m.Private), Is.EqualTo(2));
    }

    [Test]
    [Description("What a round moved while the bot was away is told when it is back, if the person still wants it.")]
    public async Task RoundWhileAway()
    {
        var player = await AddLinked("Player");
        var other = await AddLinked("Other", Stranger);
        await Switch(PlayerDiscord, true, null);
        await Switch(Stranger, true, null);

        await ChangeState(ClerkState.Connecting);
        await PlayRound((player, Engineering, 1), (other, Engineering, 1));
        Assert.That(Discord.Messages.Where(m => m.Private), Is.Empty);
        await Switch(Stranger, false, null);

        await ChangeState(ClerkState.Ready);
        await Pass(Interval);
        await Pass(Interval);
        Assert.That(SentPrivately(PlayerDiscord), Has.Count.EqualTo(1));
        Assert.That(SentPrivately(Stranger), Is.Empty);
    }

    [Test]
    [Description("If Discord says that somebody accepts no messages, both kinds are switched off, and the next person still gets theirs.")]
    public async Task Blocked()
    {
        var blocked = await AddLinked("Player");
        var other = await AddLinked("Other", Stranger);
        await Switch(PlayerDiscord, true, true);
        await Switch(Stranger, true, true);
        Discord.NoPrivate.Add(PlayerDiscord);

        await PlayRound((blocked, Engineering, 1), (other, Engineering, 1));
        await Pass(Interval);
        await Pass(Interval);

        var notices = await Notices();
        using (Assert.EnterMultipleScope())
        {
            Assert.That((notices.Standing, notices.BanEnd), Is.EqualTo((false, false)));
            Assert.That(SentPrivately(PlayerDiscord), Is.Empty);
            Assert.That(SentPrivately(Stranger), Has.Count.EqualTo(1));
            Assert.That((await Notices(Stranger)).Standing);
        }
    }

    [Test]
    [Description("A fault at Discord says nothing about the person, so their settings stay.")]
    public async Task FaultAtDiscord()
    {
        var account = await AddLinked("Player");
        await Switch(PlayerDiscord, true, true);
        await OverrideCVar(Side.Server, RTCVars.FailureLogLevel, LogLevel.Error); // The bot warns in the log.
        Discord.Fail = method => method == nameof(IClerkDiscord.SendPrivate) ? new ClerkException(ClerkErrorKind.Rejected, "test") : null;

        await PlayRound((account, Engineering, 1));
        Assert.That(Discord.Calls.Count(c => c == nameof(IClerkDiscord.SendPrivate)), Is.EqualTo(1));
        var notices = await Notices();
        Assert.That((notices.Standing, notices.BanEnd), Is.EqualTo((true, true)));
    }

    #endregion

    #region Bans

    [Test]
    [Description("The end of a ban is told once, to those who asked before it ended.")]
    public async Task EndedBan()
    {
        var player = await AddLinked("Player");
        var silent = await AddLinked("Silent", Stranger);
        await Pass(TimeSpan.FromSeconds(5));

        // Old news: it ended before they asked.
        await Ban(player, Clock.Now.AddMinutes(1));
        Clock.Now += TimeSpan.FromMinutes(2);
        await Switch(PlayerDiscord, false, true);
        await Switch(Stranger, true, false);
        await Pass(ClerkNoticesSystem.BanInterval);
        Assert.That(Discord.Messages.Where(m => m.Private), Is.Empty);

        var end = Clock.Now.AddMinutes(3);
        await Ban(player, end);
        await Ban(silent, end);
        await Pass(TimeSpan.FromMinutes(4));
        Assert.That(Discord.Messages.Where(m => m.Private), Is.Empty, "It looks every 5 minutes.");
        await Pass(TimeSpan.FromMinutes(1));
        Assert.That(SentPrivately(PlayerDiscord).Single().Post.Text,
            Is.EqualTo($"The ban on Player ran out on <t:{end.ToUnixTimeSeconds()}:f>.\nThe door is open again. I left the light on."));

        await Pass(ClerkNoticesSystem.BanInterval);
        Assert.That(Discord.Messages.Count(m => m.Private), Is.EqualTo(1));
    }

    [Test]
    [Description("A ban that staff lift while the bot is away is told when it is back.")]
    public async Task LiftedWhileAway()
    {
        var player = await AddLinked("Player");
        await Switch(PlayerDiscord, null, true);
        await Ban(player);

        await ChangeState(ClerkState.Connecting);
        await Pass(TimeSpan.FromMinutes(1));
        await OnServer(async () =>
        {
            var ban = (await Db.GetBansAsync(null, player, null, null, includeUnbanned: false)).Single();
            await Db.AddUnbanAsync(new UnbanDef(ban.Id!.Value, null, Clock.Now));
            return true;
        });
        await Pass(ClerkNoticesSystem.BanInterval);
        Assert.That(SentPrivately(PlayerDiscord), Is.Empty);

        await ChangeState(ClerkState.Ready);
        await Pass(TimeSpan.FromSeconds(5));
        Assert.That(SentPrivately(PlayerDiscord).Single().Post.Text, Does.StartWith("Staff lifted the ban on Player on <t:"));
    }

    #endregion
}
