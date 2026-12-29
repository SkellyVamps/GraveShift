// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Appeals;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Server.Database;
using Content.Server.GameTicking;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// The way of a player to an appeal: the button, the code from the ban screen, the choice of a ban, the form and the last answer.
/// </summary>
[TestOf(typeof(ClerkAppealSystem))]
public sealed class ClerkAppealFormsTest : ClerkAppealTest
{
    private const string Write = "Write the appeal";
    private const string HaveCode = "I have a code";
    private const string Main = "nc:appeal";

    private static readonly (string, string)[] Answers =
    [
        ("happened", "I pushed\nthe wrong button.\0"),
        ("why", "It was a mistake"),
        ("changes", "I will read first"),
        ("others", "SecondAccount"),
    ];

    private readonly NetUserId _newcomer = new(Guid.NewGuid());

    private Task<FakeInteraction> Open(ulong user = PlayerDiscord) => Click(user, Main, AppealChannel);

    private static ClerkPost Shown(FakeInteraction answer)
    {
        var post = answer.Answers.Last();
        Assert.DoesNotThrow(() => NetCordMapping.ToMessage(post));
        return post;
    }

    private static List<string> Buttons(FakeInteraction answer) => Shown(answer).Buttons.Select(b => b.Label).ToList();

    /// <summary>
    /// A code as the ban screen makes it.
    /// </summary>
    private async Task<string> GetCode(NetUserId account, params BanDef[] bans)
    {
        var code = string.Empty;
        await Server.WaitPost(() =>
        {
            var text = Codes.AddTo("BANNED", account, "Newcomer", LoginType.LoggedIn, bans);
            code = CodeIn(text) ?? string.Empty;
        });
        Assert.That(code, Is.Not.Empty);
        return code;
    }

    private async Task<FakeInteraction> EnterCode(ulong user, string code)
    {
        var form = await ClickIn(await Open(user), HaveCode);
        Assert.DoesNotThrow(() => NetCordMapping.ToForm(form.Form!));
        return await Submit(form, ("code", code));
    }

    private async Task<FakeInteraction> Send(FakeInteraction shown)
    {
        var form = await ClickIn(shown, Write);
        Assert.DoesNotThrow(() => NetCordMapping.ToForm(form.Form!));
        return await Submit(form, Answers);
    }

    private Task<List<BanAppealInfo>> AppealsOf(ulong user = PlayerDiscord) => OnServer(() => Db.GetBanAppealsOfAsync(user));

    private async Task Decide(BanAppealInfo appeal, BanAppealDecision decision)
    {
        Assert.That(await OnServer(() => Db.DecideBanAppealAsync(appeal.Id, decision, Clock.Now)));
    }

    [Test]
    [Description("Somebody who is linked sees their ban, writes an appeal once, and hears that it is open.")]
    public async Task Linked()
    {
        var panel = Sent(AppealChannel).Single(m => m.Post.Buttons.Any(b => b.Id == Main)).Post;
        Assert.That(panel.Text, Does.StartWith("**Ban appeals**\n"));
        Assert.DoesNotThrow(() => NetCordMapping.ToMessage(panel));
        await LinkPlayer();
        var ban = await PutBan([Player], reason: "@everyone griefing");
        var shown = await Open();
        Assert.That(shown.Text, Does.Contain($"Server ban {ban.Id}**"));
        Assert.That(shown.Text, Does.Contain("\\@everyone griefing"));
        Assert.That(shown.Text, Does.Contain("only one appeal"));
        Assert.That(shown.Text, Does.Contain("Everybody will be able to read"));
        Assert.That(Buttons(shown), Is.EqualTo(new[] { Write, HaveCode }));

        var form = await ClickIn(shown, Write);
        var sent = await Submit(form, Answers);
        Assert.That(sent.Text, Does.StartWith("Your appeal was sent").And.Contain($"<#{AppealForum}>"));

        var appeal = (await AppealsOf()).Single();
        Assert.Multiple(() =>
        {
            Assert.That(appeal.Ban, Is.EqualTo(ban.Id));
            Assert.That(appeal.Player, Is.EqualTo(Player));
            Assert.That(appeal.ByConnection, Is.False);
            Assert.That(appeal.WhatHappened, Is.EqualTo("I pushed\nthe wrong button."));
            Assert.That(appeal.WhyLift, Is.EqualTo("It was a mistake"));
            Assert.That(appeal.WhatChanges, Is.EqualTo("I will read first"));
            Assert.That(appeal.OtherAccounts, Is.EqualTo("SecondAccount"));
            Assert.That(appeal.WaitForRound, Is.Null);
        });

        Assert.That((await Submit(form, Answers)).Text, Does.Contain("no longer valid"));
        var again = await Open();
        Assert.That(again.Text, Does.Contain("There is an open appeal"));
        Assert.That(Buttons(again), Is.EqualTo(new[] { HaveCode }));
        Assert.That(await AppealsOf(), Has.Count.EqualTo(1));
    }

    [Test]
    [Description("The code is enough for somebody whom neither the game nor the bot has ever seen. It works once and makes no link.")]
    public async Task WithCode()
    {
        var nothing = await Open(Stranger);
        Assert.That(nothing.Text, Does.StartWith("I don't know yet which game account is yours"));
        Assert.That(Buttons(nothing), Is.EqualTo(new[] { HaveCode }));

        var ban = await PutBan([_newcomer], DateTimeOffset.UtcNow.AddDays(5));
        var code = await GetCode(_newcomer, ban);
        var shown = await EnterCode(Stranger, code.ToLowerInvariant());
        Assert.That(shown.Text, Does.Contain("of Newcomer").And.Contain(BanReason).And.Contain("after 30 days"));
        Assert.That((await Open(Stranger)).Text, Is.EqualTo(shown.Text), "The bot remembers the code.");

        Assert.That((await Send(shown)).Text, Does.StartWith("Your appeal was sent"));
        var appeal = (await AppealsOf(Stranger)).Single();
        Assert.That((appeal.Player, appeal.PlayerName, appeal.ByConnection), Is.EqualTo((_newcomer, "Newcomer", false)));
        Assert.That((await EnterCode(PlayerDiscord, code)).Text, Does.StartWith("This code is wrong"));
        Assert.That(await OnServer(() => Db.GetDiscordLinksAsync(Stranger)), Is.Empty);
    }

    [Test]
    [Description("Five wrong codes in an hour are enough. Then even a right one does not help.")]
    public async Task WrongCodes()
    {
        var code = await GetCode(_newcomer, await PutBan([_newcomer]));
        for (var i = 0; i < 5; i++)
        {
            Clock.Now += TimeSpan.FromMinutes(1);
            Assert.That((await EnterCode(Stranger, "ABCDE-FGHJK")).Text, Does.StartWith("This code is wrong"));
        }

        Clock.Now += TimeSpan.FromMinutes(5);
        Assert.That((await EnterCode(Stranger, code)).Text, Does.StartWith("There were too many"));
        Assert.That((await EnterCode(PlayerDiscord, code)).Text, Does.Contain("Server ban"), "Others are not concerned.");
        Clock.Now += TimeSpan.FromHours(1);
        Assert.That((await EnterCode(Stranger, code)).Text, Does.Contain("Server ban"));
    }

    [Test]
    [Description("Whoever only shares a computer with somebody banned learns nothing about that ban, and does not stand in their way.")]
    public async Task OnlyMatched()
    {
        var end = DateTimeOffset.UtcNow.AddDays(5);
        var ban = await PutBan([Player], end, reason: "a secret of the other one");
        var shown = await EnterCode(Stranger, await GetCode(_newcomer, ban));
        Assert.Multiple(() =>
        {
            Assert.That(shown.Text, Does.Contain("Newcomer is not banned").And.Contain("Only staff will read this appeal"));
            Assert.That(shown.Text, Does.Not.Contain("secret"));
            Assert.That(shown.Text, Does.Not.Contain("<t:"), "No date.");
            Assert.That(shown.Text, Does.Not.Contain("no end date"));
            Assert.That(shown.Text, Does.Not.Contain($"ban {ban.Id}"));
        });

        var sent = await Send(shown);
        Assert.That(sent.Text, Does.Contain("Only staff can read it").And.Not.Contain("<#"));
        var appeal = (await AppealsOf(Stranger)).Single();
        Assert.That(appeal.ByConnection);
        await Decide(appeal, new BanAppealDecision(BanAppealStatus.Denied, null, "We do not believe that.") { NeverAgain = true });
        var answer = Shown(await Open(Stranger)).Embeds.Single().Text;
        Assert.That(answer, Does.Contain("was denied").And.Contain("We do not believe that").And.Not.Contain($"ban {ban.Id}"));

        await LinkPlayer();
        Assert.That(Buttons(await Open()), Has.Member(Write), "The person whom the ban names.");
    }

    [Test]
    [Description("A final answer can't be avoided with a new account on the same computer.")]
    public async Task NewAccountDoesNotHelp()
    {
        await LinkPlayer();
        var ban = await PutBan([Player]);
        await Decide(await PutAppeal(ban), new BanAppealDecision(BanAppealStatus.Denied, null, "No") { NeverAgain = true });

        // The link would show the ban itself.
        await OnServer(async () =>
        {
            await Db.UnlinkDiscordAsync(PlayerDiscord, TimeSpan.Zero, Clock.Now);
            return true;
        });
        var shown = await EnterCode(PlayerDiscord, await GetCode(_newcomer, ban));
        Assert.That(shown.Text, Does.Contain("Newcomer is not banned").And.Contain("The last appeal was final"));
        Assert.That(Buttons(shown), Is.EqualTo(new[] { HaveCode }));
    }

    [Test]
    [Description("After a denial there is a waiting time. The button shows the answer, but not who gave it.")]
    public async Task WaitingTime()
    {
        await LinkPlayer();
        var ban = await PutBan([Player], roles: ["Captain"]);
        var retry = Clock.Now.AddDays(30);
        await Decide(await PutAppeal(ban),
            new BanAppealDecision(BanAppealStatus.Denied, Player, "Not *yet*") { RetryAt = retry });

        var shown = await Open();
        Assert.That(shown.Text, Does.Contain("Role ban").And.Contain("Captain").And.Contain($"<t:{retry.ToUnixTimeSeconds()}:f>"));
        Assert.That(Buttons(shown), Is.EqualTo(new[] { HaveCode }));
        var answer = Shown(shown).Embeds.Single();
        Assert.That(answer.Text, Does.Contain("was denied").And.Contain("Not \\*yet\\*").And.Not.Contain(Player.ToString()));

        Clock.Now = retry;
        shown = await Open();
        Assert.That(Buttons(shown), Has.Member(Write));
        Assert.That((await Send(shown)).Text, Does.StartWith("Your appeal was sent"));
    }

    [Test]
    [Description("The answer can still be read when the ban is gone.")]
    public async Task AnswerAfterTheBan()
    {
        await LinkPlayer();
        var ban = await PutBan([Player]);
        var appeal = await PutAppeal(ban);
        await Decide(appeal, new BanAppealDecision(BanAppealStatus.Accepted, null, "Welcome back"));
        await OnServer(async () =>
        {
            await Db.AddUnbanAsync(new UnbanDef(ban.Id!.Value, null, DateTimeOffset.UtcNow));
            await Db.SetBanAppealAppliedAsync(appeal.Id, Clock.Now);
            return true;
        });

        var shown = await Open();
        Assert.That(shown.Text, Does.StartWith("There is no active ban on"));
        Assert.That(Shown(shown).Embeds.Single().Text, Does.Contain($"against ban {ban.Id} was accepted").And.Contain("Welcome back"));
    }

    [Test]
    [Description("Three appeals within a day, whatever they are about.")]
    public async Task ThreeInADay()
    {
        await LinkPlayer();
        for (var i = 0; i < 3; i++)
        {
            var old = await PutBan([new NetUserId(Guid.NewGuid())]);
            await PutAppeal(old, old.UserIds[0]);
        }

        await PutBan([Player]);
        var shown = await Open();
        Assert.That(shown.Text, Does.Contain("too many appeals within a day"));
        Assert.That(Buttons(shown), Is.EqualTo(new[] { HaveCode }));
        Clock.Now += TimeSpan.FromDays(1);
        Assert.That(Buttons(await Open()), Has.Member(Write));
    }

    [Test]
    [Description("With several bans there is a menu. Only one's own bans can be chosen, whatever comes back from Discord.")]
    public async Task SeveralBans()
    {
        await LinkPlayer();
        var server = await PutBan([Player], DateTimeOffset.UtcNow.AddDays(5));
        var role = await PutBan([Player], roles: ["Captain"]);
        var other = await PutBan([_newcomer]);
        await PutAppeal(server);

        Task<FakeInteraction> Choose(BanDef ban) => Interact(new FakeInteraction(Discord)
        {
            User = PlayerDiscord,
            Channel = AppealChannel,
            Kind = ClerkInteractionKind.Menu,
            Route = "nc:appeal-my-ban",
            Selected = [ban.Id!.Value.ToString()],
        });

        var menu = Shown(await Open()).Menu;
        Assert.That(menu, Is.Not.Null);
        Assert.That(menu!.Options.Select(o => o.Value), Is.EquivalentTo(new[] { server.Id.ToString(), role.Id.ToString() }));
        Assert.That(menu.Options.Single(o => o.Value == server.Id.ToString()).Description, Is.EqualTo("There is an open appeal"));
        Assert.That(menu.Options.Single(o => o.Value == role.Id.ToString()).Label, Is.EqualTo($"Role ban {role.Id}: Captain"));

        Assert.That((await Choose(server)).Text, Does.Contain("There is an open appeal"));
        Assert.That((await Choose(other)).Text, Does.StartWith("This ban is over"));
        Assert.That((await Send(await Choose(role))).Text, Does.StartWith("Your appeal was sent"));
        Assert.That((await AppealsOf()).Select(a => a.Ban), Is.EquivalentTo(new int?[] { server.Id, role.Id }));
    }

    [Test]
    [Description("Staff can hide a role ban. The player can still appeal, but does not read the reason.")]
    public async Task HiddenReason()
    {
        await LinkPlayer();
        var ban = await PutBan([Player], roles: ["Captain"]);
        Assert.That((await Open()).Text, Does.Contain(BanReason));
        await OnServer(async () =>
        {
            await Db.HideBanFromNotes(ban.Id!.Value, Player, DateTimeOffset.UtcNow);
            return true;
        });
        var shown = await Open();
        Assert.That(shown.Text, Does.Not.Contain(BanReason));
        Assert.That(Buttons(shown), Has.Member(Write));
    }

    [Test]
    [Description("A form counts for one person and 30 minutes, needs the first three answers, and looks at the ban once more.")]
    public async Task FormIsChecked()
    {
        await LinkPlayer();
        var ban = await PutBan([Player]);
        var form = await ClickIn(await Open(), Write);
        Assert.That((await Submit(Stranger, form.Form!.Id, AppealChannel, Answers)).Text, Does.Contain("no longer valid"));
        Assert.That((await Submit(form, ("happened", "Something"), ("why", " "), ("changes", "Much"))).Text, Does.StartWith("Please answer"));
        Clock.Now += TimeSpan.FromMinutes(30);
        Assert.That((await Submit(form, Answers)).Text, Does.Contain("no longer valid"));

        form = await ClickIn(await Open(), Write);
        await OnServer(async () =>
        {
            await Db.AddUnbanAsync(new UnbanDef(ban.Id!.Value, null, DateTimeOffset.UtcNow));
            return true;
        });
        Assert.That((await Submit(form, Answers)).Text, Does.StartWith("This ban is over"));
        Assert.That(await AppealsOf(), Is.Empty);

        await PutBan([Player]);
        form = await ClickIn(await Open(), Write);
        Assert.That((await Submit(form, Answers[..3])).Text, Does.StartWith("Your appeal was sent"));
        Assert.That((await AppealsOf()).Single().OtherAccounts, Is.Empty);
    }

    [Test]
    [Description("Two people have the same code and send at the same moment, about two bans. Only one of them counts.")]
    public async Task CodeCountsOnce()
    {
        var first = await PutBan([_newcomer]);
        var second = await PutBan([_newcomer]);
        var code = await GetCode(_newcomer, first, second);
        var forms = new List<FakeInteraction>();
        foreach (var (user, ban) in new[] { (PlayerDiscord, first), (Stranger, second) })
        {
            await EnterCode(user, code);
            var shown = await Interact(new FakeInteraction(Discord)
            {
                User = user,
                Channel = AppealChannel,
                Kind = ClerkInteractionKind.Menu,
                Route = "nc:appeal-my-ban",
                Selected = [ban.Id!.Value.ToString()],
            });
            forms.Add(await ClickIn(shown, Write));
        }

        var sent = forms.Select(form => new FakeInteraction(Discord)
        {
            User = form.User,
            Channel = form.Channel,
            Kind = ClerkInteractionKind.Form,
            Route = form.Form!.Id,
            Values = Answers.ToDictionary(a => a.Item1, a => a.Item2),
        }).ToList();
        foreach (var form in sent)
        {
            Discord.Interact(form);
        }

        await Settle();
        Assert.That(sent.Count(s => s.Text!.StartsWith("Your appeal was sent")), Is.EqualTo(1));
        Assert.That((await AppealsOf()).Count + (await AppealsOf(Stranger)).Count, Is.EqualTo(1));
    }

    [Test]
    [Description("While a channel is missing, every way in answers politely and does nothing.")]
    public async Task Closed()
    {
        await LinkPlayer();
        await PutBan([Player]);
        var form = await ClickIn(await Open(), Write);
        await Set(ClerkCVars.AppealStaffChannel, string.Empty);

        const string closed = "Appeals are not open here at the moment. Please ask staff.";
        Assert.That((await Open()).Text, Is.EqualTo(closed));
        Assert.That((await Command(PlayerDiscord, "appeal")).Text, Is.EqualTo(closed));
        Assert.That((await Submit(form, Answers)).Text, Is.EqualTo(closed));
        Assert.That(await AppealsOf(), Is.Empty);
    }
}

/// <summary>
/// The same with real rounds.
/// </summary>
[TestOf(typeof(ClerkAppealSystem))]
public sealed class ClerkAppealFormsRoundTest : ClerkAppealTest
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
    [Description("The appeal against a ban from the running round waits with its public post, and the player hears that.")]
    public async Task RunningRound()
    {
        await LinkPlayer();
        await Settle();
        await Server.WaitPost(() => _ticker.StartRound());
        await Settle();

        await PutBan([Player], rounds: [_ticker.RoundId]);
        var form = await ClickIn(await Click(PlayerDiscord, ClerkId.Make("appeal"), AppealChannel), "Write the appeal");
        var sent = await Submit(form, ("happened", "a"), ("why", "b"), ("changes", "c"));
        Assert.That(sent.Text, Does.Contain("when the round in which you were banned is over"));
        var appeal = (await OnServer(() => Db.GetBanAppealsOfAsync(PlayerDiscord))).Single();
        Assert.That(appeal.WaitForRound, Is.EqualTo(_ticker.RoundId));
    }
}
