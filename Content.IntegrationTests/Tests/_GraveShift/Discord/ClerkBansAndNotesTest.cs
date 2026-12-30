// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using System.Net;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration.Managers;
using Content.Server.Administration.Notes;
using Content.Server.Database;
using Content.Shared.Administration;
using Content.Shared.Administration.Notes;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Shared.Roles;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// What the game offers to the staff commands of the Discord bot: bans that say what came of them, and notes by somebody who is not in the game.
/// </summary>
[TestOf(typeof(BanManager))]
public sealed class ClerkBansAndNotesTest : ClerkTest
{
    private static readonly ProtoId<JobPrototype> Job = "Captain";

    [SidedDependency(Side.Server)] private readonly IBanManager _bans = default!;
    [SidedDependency(Side.Server)] private readonly IAdminNotesManager _notes = default!;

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

    private Task<ChangeBanStatus> Pardon(int ban) => OnServer(() => _bans.PardonBan(ban, Player));

    private Task<ChangeBanStatus> Shorten(int ban, DateTimeOffset end) => OnServer(() => _bans.ShortenBan(ban, end, Player));

    [Test]
    [Description("A ban comes back with its number, can be shortened only to an earlier end in the future, and can be lifted once.")]
    public async Task ServerBan()
    {
        var bob = await AddAccount("Bob");
        var made = await OnServer(() =>
        {
            var info = new CreateServerBanInfo("Because.");
            info.AddUser(bob, "Bob").WithBanningAdmin(Player).WithMinutes(60).WithSeverity(NoteSeverity.Minor);
            return _bans.CreateServerBanAsync(info);
        });
        Assert.That(made.Id, Is.Not.Null);
        var id = made.Id!.Value;
        var stored = (await OnServer(() => Db.GetBansAsync(null, bob, null, null))).Single();
        Assert.That((stored.Id, stored.BanningAdmin, stored.Severity), Is.EqualTo((made.Id, (NetUserId?) Player, NoteSeverity.Minor)));

        var now = DateTimeOffset.UtcNow;
        Assert.That(await Shorten(id, now.AddMinutes(90)), Is.EqualTo(ChangeBanStatus.BadEnd));
        Assert.That(await Shorten(id, now.AddMinutes(-1)), Is.EqualTo(ChangeBanStatus.BadEnd));
        Assert.That(await Shorten(id, now.AddMinutes(30)), Is.EqualTo(ChangeBanStatus.Done));
        stored = (await OnServer(() => Db.GetBanAsync(id)))!;
        Assert.That(stored.ExpirationTime, Is.EqualTo(now.AddMinutes(30)).Within(TimeSpan.FromSeconds(1)));
        Assert.That((stored.Reason, stored.Severity), Is.EqualTo(("Because.", NoteSeverity.Minor)));

        Assert.That(await Pardon(id), Is.EqualTo(ChangeBanStatus.Done));
        Assert.That((await OnServer(() => Db.GetBanAsync(id)))!.Unban?.UnbanningAdmin, Is.EqualTo((NetUserId?) Player));
        Assert.That(await Pardon(id), Is.EqualTo(ChangeBanStatus.AlreadyLifted));
        Assert.That(await Shorten(id, now.AddMinutes(10)), Is.EqualTo(ChangeBanStatus.AlreadyLifted));
        Assert.That(await Pardon(id + 1000), Is.EqualTo(ChangeBanStatus.NotFound));

        await Ban(bob, now.AddMinutes(-1));
        var over = (await OnServer(() => Db.GetBansAsync(null, bob, null, null))).Single(b => b.Id != id);
        Assert.That(await Pardon(over.Id!.Value), Is.EqualTo(ChangeBanStatus.Over));
    }

    [Test]
    [Description("The old way without an answer still disconnects a banned player at once.")]
    public async Task ConnectedPlayerIsKicked()
    {
        var player = Player;
        var name = ServerSession!.Name;
        await Server.WaitPost(() =>
        {
            var info = new CreateServerBanInfo("Because.");
            info.AddUser(player, name);
            _bans.CreateServerBan(info);
        });
        await RunTicksSync(30);
        Assert.That(Server.PlayerMan.PlayerCount, Is.Zero);

        // The pool needs the client back.
        var ban = (await OnServer(() => Db.GetBansAsync(null, player, null, null))).Single();
        Assert.That(await OnServer(() => _bans.PardonBan(ban.Id!.Value, null)), Is.EqualTo(ChangeBanStatus.Done));
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => Client.ResolveDependency<IClientNetManager>().ClientConnect(null!, 0, name));
        await RunTicksSync(30);
        Assert.That(Server.PlayerMan.PlayerCount, Is.EqualTo(1));
    }

    [Test]
    [Description("Role bans of a connected player change in memory too.")]
    public async Task RoleBan()
    {
        var made = await OnServer(() =>
        {
            var info = new CreateRoleBanInfo("Because.");
            info.AddUser(Player, "Player");
            info.AddJob(Job);
            return _bans.CreateRoleBanAsync(info);
        });
        await Server.WaitAssertion(() => Assert.That(_bans.GetJobBans(Player), Does.Contain(Job)));

        var end = DateTimeOffset.UtcNow.AddDays(1);
        Assert.That(await Shorten(made.Id!.Value, end), Is.EqualTo(ChangeBanStatus.Done), "It had no end before.");
        await Server.WaitAssertion(() => Assert.That(_bans.GetJobBans(Player), Does.Contain(Job)));
        Assert.That(await Pardon(made.Id.Value), Is.EqualTo(ChangeBanStatus.Done));
        await Server.WaitAssertion(() => Assert.That(_bans.GetJobBans(Player) ?? [], Does.Not.Contain(Job)));
    }

    [Test]
    [Description("A note or warning by somebody without a session has their name and a number. It is refused for people who were never here.")]
    public async Task Notes()
    {
        var staff = await AddAccount("Staff");
        SharedAdminNote? told = null;
        void OnAdded(SharedAdminNote note) => told = note;
        await Server.WaitPost(() => _notes.NoteAdded += OnAdded);

        var note = await OnServer(() => _notes.AddAdminRemark(staff, "Staff", Player, NoteType.Note, "A note", NoteSeverity.Minor, true, null));
        Assert.That(note, Is.Not.Null);
        Assert.That((told?.Id, told?.CreatedByName), Is.EqualTo((note, "Staff")));
        var stored = await OnServer(() => Db.GetAdminNote(note!.Value));
        Assert.That((stored?.CreatedBy?.UserId, stored?.Message, stored?.Secret), Is.EqualTo(((NetUserId?) staff, "A note", (bool?) true)));

        var warning = await OnServer(() => _notes.AddAdminRemark(staff, "Staff", Player, NoteType.Message, "Read this", null, false, null));
        Assert.That(warning, Is.Not.Null);
        var waiting = (await OnServer(() => _notes.GetNewMessages(Player))).Single();
        Assert.That((waiting.Id, waiting.Message, waiting.Dismissed), Is.EqualTo((warning!.Value, "Read this", false)));

        var nobody = await OnServer(() => _notes.AddAdminRemark(staff, "Staff", Guid.NewGuid(), NoteType.Note, "A note", NoteSeverity.Minor, true, null));
        Assert.That(nobody, Is.Null);
        await Server.WaitPost(() => _notes.NoteAdded -= OnAdded);
    }
}
