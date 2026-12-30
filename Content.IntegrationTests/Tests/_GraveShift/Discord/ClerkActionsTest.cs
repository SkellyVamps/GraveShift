// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Net;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration;
using Content.Server.Database;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// The one way of every staff action: who may be touched, what is checked again at the click, the limits and the staff log.
/// </summary>
[TestOf(typeof(ClerkActions))]
public sealed class ClerkActionsTest : ClerkTest
{
    // The command added here can't be taken away again, so the server is thrown away.
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Fresh = true,
        Destructive = true,
    };

    private const AdminFlags Rights = AdminFlags.Admin | AdminFlags.Ban;

    private readonly NetUserId _bob = new(Guid.NewGuid());
    private ClerkAction _action = default!;
    private int _done;

    private List<string> Log => Sent(StaffLogChannel).Select(m => m.Post.Text).ToList();

    private async Task Prepare()
    {
        _action = new ClerkAction("Kick Bob?", "kicks Bob", _ =>
        {
            _done++;
            return Task.FromResult(new ClerkOutcome("Bob is gone."));
        });

        await SetRights(Rights);
        await LinkPlayer();
        await AddAccount(_bob, "Bob");
        await Server.WaitPost(() => Clerk.AddCommand(new ClerkCommand("test", "Test."),
            call => Clerk.Actions.Ask(call, _action),
            new ClerkRoute { Need = AdminFlags.Ban, StaffAction = true, StaffChannelOnly = true }));
    }

    private Task AddAccount(NetUserId account, string name)
    {
        MadeAccounts.Add(account);
        return OnServer(async () =>
        {
            await Db.UpdatePlayerRecordAsync(account, name, IPAddress.Loopback, null);
            return true;
        });
    }

    private Task GiveRights(NetUserId account, AdminFlags flags, bool suspended = false)
    {
        return OnServer(async () =>
        {
            if (await Db.GetAdminDataForAsync(account) != null)
                await Db.RemoveAdminAsync(account);
            await Db.AddAdminAsync(new Admin
            {
                UserId = account.UserId,
                Suspended = suspended,
                Flags = AdminFlagsHelper.FlagsToNames(flags).Select(f => new AdminFlag { Flag = f }).ToList(),
            });
            return true;
        });
    }

    private Task<FakeInteraction> Ask()
    {
        Clock.Now += TimeSpan.FromSeconds(30);
        return Command(PlayerDiscord, "test");
    }

    private async Task<string> AskAndConfirm()
    {
        var card = await Ask();
        Assert.That(card.Text, Is.EqualTo("Kick Bob?"));
        return (await ClickIn(card, "Confirm")).Text!;
    }

    private Task<DateTimeOffset?> Next()
    {
        return OnServer(() => Db.GetNextDiscordActionAsync(Player, [DiscordActionKind.Kick], 1, ClerkActions.Window, Clock.Now));
    }

    [Test]
    [Description("Card, click, action and two entries in the staff log. Nothing happens before the click.")]
    public async Task Way()
    {
        await Prepare();
        var card = await Ask();
        Assert.That(_done, Is.Zero);
        Assert.That(Log, Has.Count.EqualTo(1), "Only that the command was used.");

        Assert.That((await ClickIn(card, "Confirm")).Text, Is.EqualTo("Bob is gone."));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_done, Is.EqualTo(1));
            Assert.That(Log[1], Does.EndWith("\"test\": kicks Bob"));
            Assert.That(Log[2], Does.EndWith("\"test\", result: Bob is gone."));
        }
    }

    [Test]
    [Description("From Discord nobody touches staff with equal or higher rights, whichever of their accounts is named, nor themselves.")]
    public async Task StaffAgainstStaff()
    {
        const string refusal = "This person has the same rights as you";
        await Prepare();
        _action = _action with { Target = _bob, Rule = ClerkTargetRule.LowerRights };
        Assert.That((await Ask()).Text, Is.EqualTo("Kick Bob?"), "A player.");

        await GiveRights(_bob, Rights);
        Assert.That((await Ask()).Text, Does.StartWith(refusal), "Equal.");
        Assert.That(Log.Last(), Does.Contain("\"test\": kicks Bob, refused: " + refusal), "The log says whom they went for.");
        await GiveRights(_bob, Rights, true);
        Assert.That((await Ask()).Text, Does.StartWith(refusal), "Equal, but suspended.");
        await GiveRights(_bob, AdminFlags.Fun);
        Assert.That((await Ask()).Text, Does.StartWith(refusal), "A right that the clicker lacks.");
        await GiveRights(_bob, Rights | AdminFlags.Host);
        Assert.That((await Ask()).Text, Does.StartWith(refusal), "Higher.");
        await GiveRights(_bob, AdminFlags.Ban);
        var card = await Ask();
        Assert.That(card.Text, Is.EqualTo("Kick Bob?"), "Lower.");

        // It is looked at again at the click.
        await GiveRights(_bob, Rights);
        Assert.That((await ClickIn(card, "Confirm")).Text, Does.StartWith(refusal));

        // The second account of somebody with these rights, also after its link has ended.
        var second = new NetUserId(Guid.NewGuid());
        await AddAccount(second, "Second");
        await OnServer(async () =>
        {
            await Db.AddDiscordLinkAsync(Stranger, _bob, Player, "test", Clock.Now);
            await Db.AddDiscordLinkAsync(Stranger, second, Player, "test", Clock.Now);
            return true;
        });
        _action = _action with { Target = second };
        Assert.That((await Ask()).Text, Does.StartWith(refusal));
        await OnServer(() => Db.RemoveDiscordLinkAsync(second, Player, "test", Clock.Now));
        Assert.That((await Ask()).Text, Does.StartWith(refusal));

        // A host without an entry who is away, by the name in the settings.
        var host = new NetUserId(Guid.NewGuid());
        await AddAccount(host, "Landlord");
        _action = _action with { Target = host };
        Assert.That((await Ask()).Text, Is.EqualTo("Kick Bob?"));
        await Set(CCVars.ConsoleLoginHostUser, "Landlord");
        Assert.That((await Ask()).Text, Does.StartWith(refusal));
        await Set(CCVars.ConsoleLoginHostUser, string.Empty);

        _action = _action with { Target = Player };
        Assert.That((await Ask()).Text, Does.StartWith(refusal));
        _action = _action with { Rule = ClerkTargetRule.NotOneself };
        Assert.That((await Ask()).Text, Does.StartWith("That is about an account of your own."));
        _action = _action with { Target = _bob };
        Assert.That((await Ask()).Text, Is.EqualTo("Kick Bob?"), "Lifting a ban of other staff is fine.");
        Assert.That(_done, Is.Zero);
    }

    [Test]
    [Description("The limit holds for all kinds together, also for cards that were asked for before it was reached, and ends after an hour.")]
    public async Task Limit()
    {
        await Prepare();
        await Set(ClerkCVars.StaffActionsPerHour, 2);
        _action = _action with { Counts = DiscordActionKind.Kick, Target = _bob };

        var early = await Ask();
        Assert.That(await AskAndConfirm(), Is.EqualTo("Bob is gone."));
        _action = _action with { Counts = DiscordActionKind.Ban };
        Assert.That(await AskAndConfirm(), Is.EqualTo("Bob is gone."));

        const string refusal = "That was your last ban, role ban or kick from Discord for this hour.";
        Clock.Now -= TimeSpan.FromSeconds(30);
        Assert.That((await ClickIn(early, "Confirm")).Text, Does.StartWith(refusal));
        var refused = await Ask();
        Assert.That(refused.Text, Does.StartWith(refusal).And.Contain("60 minutes"));
        Assert.That(refused.Answers.Last().Buttons, Is.Empty);
        Assert.That(Log.Last(), Does.Contain("refused: " + refusal));

        _action = _action with { Counts = DiscordActionKind.Unban };
        Assert.That(await AskAndConfirm(), Is.EqualTo("Bob is gone."), "It has a limit of its own.");
        _action = _action with { Counts = DiscordActionKind.Restart };
        Assert.That(await AskAndConfirm(), Is.EqualTo("Bob is gone."), "It has a limit of its own.");

        _action = _action with { Counts = DiscordActionKind.RoleBan };
        await Set(ClerkCVars.StaffActionsPerHour, 0);
        Assert.That(await AskAndConfirm(), Is.EqualTo("Bob is gone."), "0 is no limit.");
        await Set(ClerkCVars.StaffActionsPerHour, 2);
        Clock.Now += TimeSpan.FromHours(1);
        Assert.That(await AskAndConfirm(), Is.EqualTo("Bob is gone."));
    }

    [Test]
    [Description("The limits and the rules about rank and own bans don't hold for owners, but they need their rights and can't punish themselves.")]
    public async Task Owner()
    {
        await Prepare();
        await Set(ClerkCVars.OwnerIds, $"{Stranger}, {PlayerDiscord}");
        await Set(ClerkCVars.StaffActionsPerHour, 1);
        await GiveRights(_bob, Rights | AdminFlags.Host);
        _action = _action with { Counts = DiscordActionKind.Kick, Target = _bob, Rule = ClerkTargetRule.LowerRights };
        for (var i = 0; i < 3; i++)
        {
            Assert.That(await AskAndConfirm(), Is.EqualTo("Bob is gone."));
        }

        Assert.That(await Next(), Is.Not.Null, "It is written down all the same.");

        _action = _action with { Target = Player };
        Assert.That((await Ask()).Text, Does.StartWith("This person has the same rights as you"));
        _action = _action with { Counts = null, Rule = ClerkTargetRule.NotOneself };
        Assert.That((await Ask()).Text, Is.EqualTo("Kick Bob?"));

        // Somebody else is the owner now, and what was done before counts.
        await Set(ClerkCVars.OwnerIds, Stranger.ToString());
        Assert.That((await Ask()).Text, Does.StartWith("That is about an account of your own."));
        _action = _action with { Counts = DiscordActionKind.Kick, Target = _bob, Rule = ClerkTargetRule.Anybody };
        Assert.That((await Ask()).Text, Does.StartWith("That was your last ban, role ban or kick"));

        await Set(ClerkCVars.OwnerIds, PlayerDiscord.ToString());
        await SetRights(AdminFlags.Admin);
        Assert.That((await Ask()).Text, Is.Not.EqualTo("Kick Bob?"), "Being the owner gives no rights.");
        Assert.That(_done, Is.EqualTo(3));
    }

    [Test]
    [Description("What did not happen does not count. After an error nobody knows, so it does.")]
    public async Task Counting()
    {
        await Prepare();
        _action = new ClerkAction("Kick Bob?", "kicks Bob", _ => Task.FromResult(new ClerkOutcome("He was gone already.", false)))
        {
            Counts = DiscordActionKind.Kick,
        };
        Assert.That(await AskAndConfirm(), Is.EqualTo("He was gone already."));
        Assert.That(await Next(), Is.Null);

        // At the last moment something is in the way.
        var asked = 0;
        _action = _action with { Ready = () => ++asked > 1 ? "Too late." : null };
        Assert.That(await AskAndConfirm(), Is.EqualTo("Too late."));
        Assert.That(await Next(), Is.Null);
        Assert.That(Log.Last(), Does.EndWith("\"test\": kicks Bob, refused: Too late."));

        _action = _action with { Ready = null, Do = _ => throw new InvalidOperationException("test") };
        await OverrideCVar(Side.Server, RTCVars.FailureLogLevel, LogLevel.Fatal);
        var card = await Ask();
        Assert.That((await ClickIn(card, "Confirm")).FollowUps.Single().Post.Text,
            Does.StartWith("That did not work, number ").And.Contain("Some of it may have happened"));
        Assert.That(await Next(), Is.Not.Null);
        Assert.That(Log.Last(), Does.Contain("nobody knows whether it was done"));
    }

    [Test]
    [Description("What the action asks for is asked before the card and again at the click, and the round and the stop switch count at the last moment.")]
    public async Task ChecksAgain()
    {
        await Prepare();
        string? problem = "Not now.";
        _action = _action with { Check = _ => Task.FromResult<string?>(problem), Counts = DiscordActionKind.Kick };
        Assert.That((await Ask()).Text, Is.EqualTo("Not now."));

        problem = null;
        var card = await Ask();
        problem = "Not any more.";
        Assert.That((await ClickIn(card, "Confirm")).Text, Is.EqualTo("Not any more."));

        // Somebody uses the stop switch while the database is still working.
        var stop = false;
        _action = _action with
        {
            Check = _ =>
            {
                if (stop)
                    Clerk.SetStaffActions(false, "test");
                return Task.FromResult<string?>(null);
            },
        };
        card = await Ask();
        stop = true;
        Assert.That((await ClickIn(card, "Confirm")).Text, Does.StartWith("Staff actions from Discord are switched off."));
        Assert.That(_done, Is.Zero);
        Assert.That(await Next(), Is.Null);
    }

    [Test]
    [Description("Old actions are deleted when the bot connects.")]
    public async Task OldOnesGo()
    {
        await Prepare();
        await OnServer(() => Db.TakeDiscordActionAsync(Player,
            DiscordActionKind.Kick,
            null,
            [DiscordActionKind.Kick],
            0,
            ClerkActions.Window,
            Clock.Now.AddDays(-31)));

        await ChangeState(ClerkState.Connecting);
        await ChangeState(ClerkState.Ready);
        Assert.That(await OnServer(() => Db.RemoveOldDiscordActionsAsync(Clock.Now)), Is.Zero);
    }
}
