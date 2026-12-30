// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Net;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// What a linked person may do, and where the bot reads it.
/// </summary>
[TestOf(typeof(ClerkRights))]
public sealed class ClerkRightsTest : ClerkTest
{
    private static AdminFlag Flag(AdminFlags flag, bool negative = false)
    {
        return new AdminFlag { Flag = AdminFlagsHelper.FlagsToNames(flag).Single(), Negative = negative };
    }

    [Test]
    [Description("The rights read from the database are the same as those that the game gives at a login.")]
    [TestOf(typeof(AdminManager))]
    public async Task OfflineEqualsOnline()
    {
        await Set(CCVars.AdminUseCustomNamesAdminRank, true);
        var rank = new AdminRank
        {
            Name = "Test rank",
            Flags = [new AdminRankFlag { Flag = "ADMIN" }, new AdminRankFlag { Flag = "BAN" }],
        };
        await OnServer(async () =>
        {
            await Db.AddAdminRankAsync(rank);
            return true;
        });

        try
        {
            const AdminFlags both = AdminFlags.Admin | AdminFlags.Ban;
            await Check("rank", new Admin { AdminRankId = rank.Id, Flags = [] }, both, both, "Test rank");
            await Check("no rank", new Admin { Flags = [Flag(AdminFlags.Fun)] }, AdminFlags.Fun, AdminFlags.Fun, null);
            await Check("more and less",
                new Admin { AdminRankId = rank.Id, Flags = [Flag(AdminFlags.Fun), Flag(AdminFlags.Ban, true)] },
                AdminFlags.Admin | AdminFlags.Fun,
                both | AdminFlags.Fun,
                "Test rank");
            await Check("title", new Admin { AdminRankId = rank.Id, Title = "Boss", Flags = [] }, both, both, "Boss");
            await Check("stepped down", new Admin { AdminRankId = rank.Id, Deadminned = true, Flags = [] }, both, both, "Test rank");
            await Check("suspended", new Admin { AdminRankId = rank.Id, Suspended = true, Flags = [] }, null, both, null);

            await Set(CCVars.AdminUseCustomNamesAdminRank, false);
            await Check("no titles", new Admin { AdminRankId = rank.Id, Title = "Boss", Flags = [] }, both, both, "Test rank");

            await SetEntry(null);
            Assert.That(await OnServer(() => Admins.GetAdminDataOffline(Player)), Is.Null);
        }
        finally
        {
            await SetEntry(null);
            await OnServer(async () =>
            {
                await Db.RemoveAdminRankAsync(rank.Id);
                return true;
            });
        }
    }

    private async Task Check(string name, Admin entry, AdminFlags? rights, AdminFlags entryFlags, string? title)
    {
        await SetEntry(entry);
        var offline = await OnServer(() => Admins.GetAdminDataOffline(Player));
        AdminData? online = null;
        await Server.WaitPost(() => online = Admins.GetAdminData(ServerSession!, includeDeAdmin: true));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(offline, Is.Not.Null, name);
            Assert.That(offline?.Data?.Flags, Is.EqualTo(rights), name);
            Assert.That(offline?.Data?.Title, Is.EqualTo(title), name);
            Assert.That(offline?.EntryFlags, Is.EqualTo(entryFlags), name);
            Assert.That(offline?.RankId, Is.EqualTo(entry.AdminRankId), name);
            Assert.That(offline?.Suspended, Is.EqualTo(entry.Suspended), name);
            Assert.That(online?.Flags, Is.EqualTo(offline?.Data?.Flags), name);
            Assert.That(online?.Title, Is.EqualTo(offline?.Data?.Title), name);
            Assert.That(online?.Active, Is.EqualTo(offline?.Data?.Active), name);
        }
    }

    private Task<ClerkActor?> Get(ulong user = PlayerDiscord) => OnServer(() => Clerk.Rights.Get(user));

    [Test]
    [Description("A link gives rights only after its owner has confirmed it, and also while they have stepped down.")]
    public async Task OnlyAfterConfirming()
    {
        await SetRights(AdminFlags.Ban);
        Assert.That(await Get(), Is.Null, "Nobody is linked.");

        await LinkPlayer(confirm: false);
        var actor = await Get();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(actor?.Account, Is.EqualTo(Player));
            Assert.That(actor?.Unconfirmed, Is.True);
            Assert.That(actor?.Has(AdminFlags.Ban), Is.False);
        }

        Assert.That(await OnServer(() => Db.ConfirmDiscordRightsAsync(Player, PlayerDiscord, Clock.Now)));
        actor = await Get();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(actor?.Unconfirmed, Is.False);
            Assert.That(actor?.Has(AdminFlags.Ban), Is.True);
            Assert.That(actor?.Has(AdminFlags.Ban | AdminFlags.Host), Is.False);
        }

        await Server.WaitPost(() => Admins.DeAdmin(ServerSession!));
        Assert.That((await Get())?.Has(AdminFlags.Ban), Is.True, "Staff who stepped down keep their rights on Discord.");

        await SetEntry(new Admin { Suspended = true, Flags = [Flag(AdminFlags.Ban)] });
        actor = await Get();
        Assert.That(actor?.Admin, Is.Null, "Suspended staff have no rights.");
        Assert.That(actor?.Unconfirmed, Is.False);

        await SetRights(AdminFlags.None);
        Assert.That((await Get())?.Has(AdminFlags.Ban), Is.False);
    }

    [Test]
    [Description("A server ban takes the rights away on Discord, also one on a former account. When it is over they are back.")]
    public async Task Banned()
    {
        await SetRights(AdminFlags.Ban);
        await LinkPlayer();
        var other = new NetUserId(Guid.NewGuid());
        MadeAccounts.Add(other);
        await OnServer(async () =>
        {
            await Db.UpdatePlayerRecordAsync(other, "Other", IPAddress.Loopback, null);
            await Db.AddDiscordLinkAsync(PlayerDiscord, other, Player, "test", Clock.Now);
            await Db.RemoveDiscordLinkAsync(other, Player, "test", Clock.Now);
            return true;
        });

        await Ban(other, DateTimeOffset.UtcNow - TimeSpan.FromDays(1));
        var actor = await Get();
        Assert.That((actor?.Banned, actor?.Has(AdminFlags.Ban)), Is.EqualTo(((bool?) false, (bool?) true)));

        await Ban(other);
        actor = await Get();
        Assert.That((actor?.Account, actor?.Banned, actor?.Admin), Is.EqualTo(((NetUserId?) Player, (bool?) true, (AdminData?) null)));

        await Set(ClerkCVars.OwnerIds, PlayerDiscord.ToString());
        actor = await Get();
        Assert.That((actor?.IsOwner, actor?.Banned, actor?.Has(AdminFlags.Ban)), Is.EqualTo(((bool?) true, (bool?) false, (bool?) true)), "An owner can lift it.");
    }

    [TestCase(HwidType.Modern, true, true)]
    [TestCase(HwidType.Modern, false, true)]
    [TestCase(HwidType.Legacy, true, true)]
    [TestCase(HwidType.Legacy, false, false)]
    [Description("A ban on the computer that the main account was used on last counts too, as at the door of the game.")]
    public async Task BannedComputer(HwidType type, bool setting, bool banned)
    {
        await SetRights(AdminFlags.Ban);
        await LinkPlayer();
        await Set(CCVars.BanHardwareIds, setting);
        var main = new NetUserId(Guid.NewGuid());
        MadeAccounts.Add(main);
        var computer = new ImmutableTypedHwid([1, 2, 3, 4], type);
        await OnServer(async () =>
        {
            // The rights of the player go over to an account that came in from this computer.
            await Db.RemoveDiscordLinkAsync(Player, Player, "test", Clock.Now);
            await Db.UpdatePlayerRecordAsync(main, "Main", IPAddress.Loopback, computer);
            await Db.AddDiscordLinkAsync(PlayerDiscord, main, Player, "test", Clock.Now);
            await Db.ConfirmDiscordRightsAsync(main, PlayerDiscord, Clock.Now);
            await Db.AddAdminAsync(new Admin { UserId = main.UserId, Flags = [Flag(AdminFlags.Ban)] });
            return true;
        });
        var actor = await Get();
        Assert.That((actor?.Account, actor?.Banned, actor?.Has(AdminFlags.Ban)), Is.EqualTo(((NetUserId?) main, (bool?) false, (bool?) true)));

        await OnServer(() => Db.AddBanAsync(new BanDef(null,
            BanType.Server,
            [new(Guid.NewGuid())],
            [],
            [computer],
            DateTimeOffset.UtcNow,
            null,
            [],
            TimeSpan.Zero,
            "test",
            NoteSeverity.High,
            null,
            null)));
        actor = await Get();
        Assert.That((actor?.Banned, actor?.Has(AdminFlags.Ban)), Is.EqualTo(((bool?) banned, (bool?) !banned)));
    }

    [Test]
    [Description("Somebody who is a host because they play on the computer of the server is still known as one after they have left.")]
    [TestOf(typeof(AdminManager))]
    public async Task HostWithoutEntry()
    {
        await Set(CCVars.ConsoleLoginLocal, true);
        await Server.WaitPost(() => Admins.ReloadAdmin(ServerSession!));
        await Settle();
        var player = Player;
        var name = ServerSession!.Name;
        Task<bool> IsHost() => OnServer(() => Admins.IsHostWithoutEntry(player));
        var staff = new ClerkActor(1, new(Guid.NewGuid()), "x", new AdminData { Flags = AdminFlags.Ban, Active = true }, false);
        Task<bool> MayPunish() => OnServer(() => Clerk.Rights.MayPunish(staff, player));

        var net = Client.ResolveDependency<IClientNetManager>();
        await Client.WaitPost(() => net.ClientDisconnect("For testing"));
        await RunTicksSync(10);
        Assert.That(Server.PlayerMan.PlayerCount, Is.Zero);
        Assert.That(await IsHost());
        Assert.That(await MayPunish(), Is.False);
        Assert.That(await OnServer(() => Clerk.Rights.IsStaff(player)));

        await Set(CCVars.ConsoleLoginLocal, false);
        Assert.That(await IsHost(), Is.False, "It is not in the settings any more.");
        Assert.That(await MayPunish());
        await Set(CCVars.ConsoleLoginLocal, true);

        // The pool needs the client back.
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => net.ClientConnect(null!, 0, name));
        await RunTicksSync(30);
        Assert.That(Server.PlayerMan.PlayerCount, Is.EqualTo(1));
    }

    [Test]
    [Description("Links of staff can only be changed by somebody with all their rights, also while they are suspended.")]
    public async Task TouchingStaff()
    {
        ClerkActor With(AdminFlags flags) => new(1, new(Guid.NewGuid()), "x", new AdminData { Flags = flags, Active = true }, false);
        Task<bool> May(AdminFlags flags) => OnServer(() => Clerk.Rights.MayTouch(With(flags), [new(Guid.NewGuid()), Player]));

        await SetEntry(new Admin
        {
            Suspended = true,
            Flags = [Flag(AdminFlags.Ban), Flag(AdminFlags.Fun), Flag(AdminFlags.Debug, true)],
        });
        Assert.That(await May(AdminFlags.Ban), Is.False);
        Assert.That(await May(AdminFlags.Ban | AdminFlags.Fun), Is.True);

        await SetRights(AdminFlags.None);
        Assert.That(await May(AdminFlags.None), Is.True);
    }

    [Test]
    [Description("Only one at a time counts and writes the actions of a staff account.")]
    public async Task Locks()
    {
        var order = new List<int>();
        var gate = new TaskCompletionSource();
        async Task Work(int number, Task wait)
        {
            using var _ = await Clerk.Rights.Lock(Player);
            order.Add(number);
            await wait;
            order.Add(number);
        }

        Task? both = null;
        await Server.WaitPost(() => both = Task.WhenAll(Work(1, gate.Task), Work(2, Task.CompletedTask)));
        await Server.WaitRunTicks(5);
        Assert.That(order, Is.EqualTo(new[] { 1 }));

        gate.SetResult();
        await OnServer(async () =>
        {
            await both!;
            return true;
        });
        Assert.That(order, Is.EqualTo(new[] { 1, 1, 2, 2 }));
    }
}
