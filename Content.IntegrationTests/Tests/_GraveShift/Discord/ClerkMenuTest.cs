// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Net;
using Content.Server._GraveShift.Discord;
using Content.Server.Database;
using Content.Shared.Administration;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// The start for tests of the staff menu: a staff member who is not in the game, and what they do with the menu. The test player is an
/// ordinary player who is in the game, and Bob one who is not.
/// </summary>
public abstract class ClerkMenuTest : ClerkTest
{
    protected const ulong StaffDiscord = 1003;

    protected const AdminFlags AllRights =
        AdminFlags.Admin | AdminFlags.Moderator | AdminFlags.Ban | AdminFlags.EditNotes | AdminFlags.ViewNotes | AdminFlags.Round | AdminFlags.Server;

    protected NetUserId Staff;
    protected NetUserId Bob;

    protected List<string> Log => Sent(StaffLogChannel).Select(m => m.Post.Text).ToList();

    protected async Task Prepare(AdminFlags rights = AllRights)
    {
        Discord.Join(StaffDiscord, "Discord name of staff");
        await SetRights(AdminFlags.None);
        Bob = await AddAccount("Bob");
        Staff = await AddAccount("Boss");
        await GiveRights(Staff, rights);
        await Link(StaffDiscord, Staff);
    }

    protected Task Link(ulong user, NetUserId account)
    {
        return OnServer(async () =>
        {
            var code = Guid.NewGuid();
            await Db.SetLinkingCode(account, code);
            var result = await Db.RedeemLinkCodeAsync(user, code, TimeSpan.FromHours(1), DateTimeOffset.UtcNow);
            Assert.That(result.Status, Is.EqualTo(RedeemLinkCodeStatus.Linked));
            Assert.That(await Db.ConfirmDiscordRightsAsync(account, user, Clock.Now));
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

    protected Task GiveRights(NetUserId account, AdminFlags flags)
    {
        return OnServer(async () =>
        {
            if (await Db.GetAdminDataForAsync(account) != null)
                await Db.RemoveAdminAsync(account);
            await Db.AddAdminAsync(new Admin
            {
                UserId = account.UserId,
                Flags = AdminFlagsHelper.FlagsToNames(flags).Select(f => new AdminFlag { Flag = f }).ToList(),
            });
            return true;
        });
    }

    /// <summary>
    /// The first page, opened with "/staff".
    /// </summary>
    protected Task<FakeInteraction> OpenMenu(ulong user = StaffDiscord) => Command(user, "staff");

    /// <summary>
    /// The card of a player, found by typing the name.
    /// </summary>
    protected async Task<FakeInteraction> OpenCard(string name, ulong user = StaffDiscord)
    {
        var players = await ClickIn(await OpenMenu(user), "Players");
        var card = await Submit(await ClickIn(players, "Type a name"), ("player", name));
        CheckLimits(card);
        return card;
    }

    /// <summary>
    /// The buttons below a card that waits for the second click, if it is about a player.
    /// </summary>
    protected static readonly string[] CardButtons = ["Confirm", "Cancel", "Back to the player", "Main menu"];

    /// <summary>
    /// What the buttons of the last answer say.
    /// </summary>
    protected static List<string> Labels(FakeInteraction answer) => answer.Answers.Last().Buttons.Select(b => b.Label).ToList();

    /// <summary>
    /// Asserts that Discord would take everything that the bot has answered. The false Discord does not look at that.
    /// </summary>
    protected static void CheckLimits(FakeInteraction answer)
    {
        Assert.That(answer.Answers.Concat(answer.FollowUps.Select(f => f.Post)), Is.Not.Empty);
        foreach (var post in answer.Answers.Concat(answer.FollowUps.Select(f => f.Post)))
        {
            Assert.DoesNotThrow(() => NetCordMapping.ToEdit(post));
        }
    }
}
