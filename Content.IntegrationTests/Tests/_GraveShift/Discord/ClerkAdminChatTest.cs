// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.AdminChat;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Server.Chat.Managers;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Robust.Client.UserInterface;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// Admin chat between the game and Discord, and who can't get into it.
/// </summary>
[TestOf(typeof(ClerkAdminChatSystem))]
public sealed class ClerkAdminChatTest : ClerkTest
{
    private const ulong Channel = 2020;
    private const string NeedLink = "I can't pass that on, because I don't know who you are";
    private const string NeedConfirm = "I can't pass that on, because your link is not confirmed yet.";
    private const string NoRight = "That needs the right \"Adminchat\"";

    [SidedDependency(Side.Server)] private readonly IChatManager _chat = default!;

    private string Name => ServerSession!.Name;

    /// <summary>
    /// What stands in the channel from the bot.
    /// </summary>
    private List<string> Lines => Sent(Channel).Select(m => m.Post.Text).ToList();

    public override async Task DoSetup()
    {
        await base.DoSetup();
        await Set(CCVars.AdminChatDiscordChannelId, Channel.ToString());
        await Settle();
        await Client.WaitPost(() => Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History.Clear());
    }

    private async Task BecomeStaff(AdminFlags flags = AdminFlags.Adminchat, bool confirm = true)
    {
        await SetRights(flags);
        await LinkPlayer(confirm: confirm);
    }

    private async Task WriteInGame(string text)
    {
        await Server.WaitPost(() => _chat.TrySendOOCMessage(ServerSession!, text, OOCChatType.Admin));
        await Settle();
    }

    /// <summary>
    /// The admin chat that the player has read in the game, as it is shown.
    /// </summary>
    private async Task<List<string>> Read()
    {
        await RunTicksSync(5);
        List<string> lines = [];
        await Client.WaitPost(() => lines = Client.ResolveDependency<IUserInterfaceManager>()
            .GetUIController<ChatUIController>().History
            .Where(h => h.Msg.Channel == ChatChannel.AdminChat)
            .Select(h => FormattedMessage.RemoveMarkupOrThrow(h.Msg.WrappedMessage))
            .ToList());
        return lines;
    }

    [Test]
    [Description("Both ways with the name in the game and a flag. Text stays text, nobody is pinged, and nothing comes back as an echo.")]
    public async Task BothWays()
    {
        await BecomeStaff();
        await WriteInGame("@everyone look at **this**\n**[Game] Boss:** hello");
        var line = $"**[Game] {ClerkText.ToDiscord(Name)}:** {ClerkText.ToDiscord("@everyone look at **this** **[Game] Boss:** hello")}";
        Assert.That(Lines, Is.EqualTo(new[] { line }));
        Assert.That(Sent(Channel).Single().Post.PingRole, Is.Null);

        await Say(PlayerDiscord, Channel, "[color=red]one\\\ntwo <@1001>");
        Assert.That((await Read()).Last(), Is.EqualTo($"ADMIN: [Discord] {Name}: [color=red]one\\ two @?"));
        Assert.That(Lines, Is.EqualTo(new[] { line }), "The line stands on Discord already.");
    }

    [Test]
    [Description("The second half of a very long line also says who wrote it.")]
    public async Task LongLines()
    {
        await BecomeStaff();
        await WriteInGame(new string('*', 1000));
        Assert.That(Lines, Has.Count.EqualTo(2));
        Assert.That(Lines, Has.All.StartsWith($"**[Game] {ClerkText.ToDiscord(Name)}:** ").And.All.Length.LessThanOrEqualTo(ClerkText.MaxLength));

        await Say(PlayerDiscord, Channel, new string('a', 1500));
        Assert.That((await Read()).Last(), Does.EndWith($": {new string('a', 1000)}"));
        Assert.That(Lines.Last(), Does.StartWith("<@1001> That is more than the game lets me carry."));
    }

    [Test]
    [Description("Neither people without a link nor those without the right get in. They hear it once in ten minutes.")]
    public async Task Refused()
    {
        // This is staff in the game too, so they would see it.
        await BecomeStaff(AdminFlags.Ban);
        await Say(Stranger, Channel, "one");
        await Say(Stranger, Channel, "two");
        Assert.That(Lines.Single(), Does.StartWith($"<@1002> {NeedLink}"));

        await Say(PlayerDiscord, Channel, "three");
        Assert.That(Lines.Last(), Does.StartWith($"<@1001> {NoRight}"));
        Assert.That(Lines, Has.Count.EqualTo(2));

        await Pass(TimeSpan.FromMinutes(11));
        await Say(Stranger, Channel, "four");
        Assert.That(Lines, Has.Count.EqualTo(3));
        Assert.That(await Read(), Is.Empty);
    }

    [Test]
    [Description("A stolen code is not enough: the owner of the account has to confirm in the game.")]
    public async Task Unconfirmed()
    {
        await BecomeStaff(confirm: false);
        await Say(PlayerDiscord, Channel, "one");
        Assert.That(Lines.Single(), Does.StartWith($"<@1001> {NeedConfirm}"));
        Assert.That(await Read(), Is.Empty);
    }

    [Test]
    [Description("A right that was taken away counts for the next line. Stepping down in the game and the stop switch change nothing.")]
    public async Task RightsOfNow()
    {
        await BecomeStaff();
        await Set(ClerkCVars.StaffActions, false);
        await Say(PlayerDiscord, Channel, "one");
        Assert.That(await Read(), Has.Count.EqualTo(1));

        await Server.WaitPost(() => Admins.DeAdmin(ServerSession!));
        await Say(PlayerDiscord, Channel, "two");
        Assert.That(Lines, Is.Empty, "Nothing was refused.");
        Assert.That(await Read(), Has.Count.EqualTo(1), "Only active staff read admin chat in the game.");

        await SetRights(AdminFlags.Ban);
        await Say(PlayerDiscord, Channel, "three");
        Assert.That(Lines.Single(), Does.Contain(NoRight));
        Assert.That(await Read(), Has.Count.EqualTo(1));
    }

    [Test]
    [Description("Staff who are banned from the game don't get in through Discord.")]
    public async Task Banned()
    {
        await BecomeStaff();
        await Say(PlayerDiscord, Channel, "one");
        await Ban(Player);
        await Say(PlayerDiscord, Channel, "two");
        Assert.That(Lines.Single(), Does.StartWith("<@1001> There is a server ban on an account of yours, or on your computer."));
        Assert.That(await Read(), Has.Count.EqualTo(1));
    }

    [Test]
    [Description("Other channels are not admin chat, the flood limit counts, and a picture stays on Discord.")]
    public async Task OnlyWhatBelongsThere()
    {
        await BecomeStaff();
        await Say(PlayerDiscord, OtherChannel, "one");
        Assert.That(await Read(), Is.Empty);

        await Say(PlayerDiscord, Channel, "with a picture", attachments: true);
        await Say(PlayerDiscord, Channel, "", attachments: true);
        Assert.That(Lines, Has.Count.EqualTo(2));
        Assert.That(Lines[0], Does.Contain("I passed on the words."));
        Assert.That(Lines[1], Does.Contain("I can only carry words"));
        Assert.That(await Read(), Has.Count.EqualTo(1));

        await Pass(TimeSpan.FromMinutes(1));
        var limit = Server.CfgMan.GetCVar(CCVars.ChatRateLimitCount);
        for (var i = 0; i < limit + 3; i++)
        {
            await Say(PlayerDiscord, Channel, $"line {i}");
        }

        Assert.That(await Read(), Has.Count.EqualTo(1 + limit));
        Assert.That(Lines.Skip(2).Single(), Does.Contain("You write faster than I can carry."));
    }

    [Test]
    [Description("What is said while the bot is away is not sent later.")]
    public async Task Away()
    {
        await BecomeStaff();
        await ChangeState(ClerkState.Connecting);
        await WriteInGame("one");
        await ChangeState(ClerkState.Ready);
        await WriteInGame("two");
        Assert.That(Lines.Single(), Does.EndWith("two"));
    }
}
