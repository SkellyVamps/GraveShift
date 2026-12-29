// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Net;
using System.Reflection;
using Content.Client.Administration.UI.AdminRemarks;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Commands;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.Administration.Notes;
using Content.Server.Database;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Shared.Roles;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// "/kick", "/ban", "/roleban", "/unban", "/note" and "/warn". The staff member is not in the game; the test player is an ordinary player.
/// </summary>
[TestOf(typeof(ClerkPlayerCommandSystem))]
public sealed class ClerkPlayerCommandsTest : ClerkTest
{
    private const ulong StaffDiscord = 1003;
    private const AdminFlags Rights = AdminFlags.Moderator | AdminFlags.Ban | AdminFlags.EditNotes;

    private static readonly ProtoId<DepartmentPrototype> Medical = "Medical";
    private static readonly ProtoId<JobPrototype> Doctor = "MedicalDoctor";
    private static readonly ProtoId<AntagPrototype> Traitor = "Traitor";

    [SidedDependency(Side.Server)] private readonly IAdminNotesManager _notes = default!;
    [SidedDependency(Side.Server)] private readonly IBanManager _bans = default!;
    [SidedDependency(Side.Server)] private readonly IPrototypeManager _prototypes = default!;

    private NetUserId _staff;
    private NetUserId _bob;

    #region Helpers

    private List<string> Log => Sent(StaffLogChannel).Select(m => m.Post.Text).ToList();

    private async Task Prepare(AdminFlags rights = Rights)
    {
        Discord.Join(StaffDiscord, "Discord name of staff");
        await SetRights(AdminFlags.None);
        _bob = await AddAccount("Bob");
        _staff = await AddAccount("Boss");
        await GiveRights(_staff, rights);
        await OnServer(async () =>
        {
            var code = Guid.NewGuid();
            await Db.SetLinkingCode(_staff, code);
            var result = await Db.RedeemLinkCodeAsync(StaffDiscord, code, TimeSpan.FromHours(1), DateTimeOffset.UtcNow);
            Assert.That(result.Status, Is.EqualTo(RedeemLinkCodeStatus.Linked));
            Assert.That(await Db.ConfirmDiscordRightsAsync(_staff, StaffDiscord, Clock.Now));
            return true;
        });
    }

    private async Task<NetUserId> AddAccount(string name, byte[]? hardware = null)
    {
        var account = new NetUserId(Guid.NewGuid());
        MadeAccounts.Add(account);
        var number = hardware == null ? null : new ImmutableTypedHwid(hardware.ToImmutableArray(), HwidType.Modern);
        await OnServer(async () =>
        {
            await Db.UpdatePlayerRecordAsync(account, name, IPAddress.Loopback, number);
            return true;
        });
        return account;
    }

    private Task GiveRights(NetUserId account, AdminFlags flags)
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

    private Task<FakeInteraction> Use(string command, params (string Name, string Value)[] options)
    {
        Clock.Now += TimeSpan.FromSeconds(30);
        return Command(StaffDiscord, command, options);
    }

    private async Task<string> Confirm(FakeInteraction card)
    {
        Assert.That(card.Answers.Last().Buttons, Is.Not.Empty, card.Text);
        return (await ClickIn(card, "Confirm")).Text!;
    }

    private Task<List<BanDef>> Bans(NetUserId account, BanType type = BanType.Server)
    {
        return OnServer(() => Db.GetBansAsync(null, account, null, null, true, type));
    }

    private Task<int> AddBan(string reason, DateTimeOffset? end, params NetUserId[] accounts)
    {
        return AddBan(BanType.Server, reason, end, accounts);
    }

    private async Task<int> AddBan(BanType type, string reason, DateTimeOffset? end, params NetUserId[] accounts)
    {
        var ban = await OnServer(() => Db.AddBanAsync(new BanDef(null,
            type,
            [.. accounts],
            [],
            [],
            DateTimeOffset.UtcNow - TimeSpan.FromDays(2),
            end,
            [],
            TimeSpan.Zero,
            reason,
            NoteSeverity.High,
            null,
            null,
            roles: type == BanType.Role ? ImmutableArray.Create(new BanRoleDef(BanManager.DbTypeJob, Doctor.Id)) : null)));
        return ban.Id!.Value;
    }

    private Task<IReadOnlyList<ClerkChoice>> Suggest(string command, string option, params (string Name, string Value)[] options)
    {
        return SuggestIn(StaffChannel, command, option, options);
    }

    private async Task<IReadOnlyList<ClerkChoice>> SuggestIn(
        ulong channel,
        string command,
        string option,
        params (string Name, string Value)[] options)
    {
        var typed = await Interact(new FakeInteraction(Discord)
        {
            User = StaffDiscord,
            Channel = channel,
            Kind = ClerkInteractionKind.Suggest,
            Route = command,
            Focused = option,
            Values = options.ToDictionary(o => o.Name, o => o.Value),
        });
        return typed.Suggestions!;
    }

    #endregion

    [TestCase("kick", "Moderator")]
    [TestCase("ban", "Ban")]
    [TestCase("roleban", "Ban")]
    [TestCase("unban", "Ban")]
    [TestCase("note", "EditNotes")]
    [TestCase("warn", "EditNotes")]
    [Description("Each command needs its right, and only works in the staff channel.")]
    public async Task RightAndChannel(string command, string right)
    {
        await Prepare(Rights & ~Enum.Parse<AdminFlags>(right));
        Assert.That((await Use(command, ("player", "Bob"))).Text, Does.StartWith($"That needs the right \"{right}\""));

        await GiveRights(_staff, Rights);
        var elsewhere = await CommandIn(StaffDiscord, OtherChannel, command, ("player", "Bob"));
        Assert.That(elsewhere.Text, Does.StartWith("Not in here."));
    }

    [Test]
    [Description("Only somebody who is in the game can be kicked. They read the reason.")]
    public async Task Kick()
    {
        await Prepare();
        Assert.That((await Use("kick", ("player", "Bob"), ("reason", "Because"))).Text, Does.StartWith("They are not in the game."));
        Assert.That((await Use("kick", ("player", "bob"), ("reason", "Because"))).Text, Does.StartWith("I know nobody called bob."),
            "Names are looked up exactly.");
        Assert.That((await Use("kick", ("player", "Bob"), ("reason", "\u200B"))).Text, Does.StartWith("There is nothing in that text"));

        var name = ServerSession!.Name;
        var account = Player;
        string? told = null;
        void OnDisconnect(object? sender, NetDisconnectedArgs args) => told = args.Reason;
        var net = Client.ResolveDependency<IClientNetManager>();
        await Client.WaitPost(() => net.Disconnect += OnDisconnect);

        var card = await Use("kick", ("player", name), ("reason", "Too *loud*"));
        Assert.That(card.Text, Does.Contain(account.ToString()).And.Contain(@"Too \*loud\*"));
        Assert.That(Server.PlayerMan.PlayerCount, Is.EqualTo(1));
        Assert.That(await Confirm(card), Does.EndWith("is disconnected."));
        await RunTicksSync(30);
        Assert.That(Server.PlayerMan.PlayerCount, Is.Zero);
        Assert.That(told, Is.EqualTo("You were disconnected by staff. Reason: Too *loud*"));
        Assert.That(Log[^2], Does.Contain("disconnects ").And.Contain(account.ToString()).And.Contain("loud"));
        Assert.That(Log[^1], Does.Contain("result: ").And.Contain("is disconnected."));

        // The pool needs the client back.
        await Client.WaitPost(() => net.Disconnect -= OnDisconnect);
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => net.ClientConnect(null!, 0, name));
        await RunTicksSync(30);
        Assert.That(Server.PlayerMan.PlayerCount, Is.EqualTo(1));
    }

    [Test]
    [Description("Without a length, or with one that makes no sense, there is no ban.")]
    public async Task LengthIsNeeded()
    {
        await Prepare();
        foreach (var command in new[] { "ban", "roleban" })
        {
            foreach (var length in new (string, string)[][]
                     {
                         [],
                         [("length", "3")],
                         [("unit", "days")],
                         [("length", "3"), ("unit", "permanent")],
                         [("length", "0"), ("unit", "days")],
                         [("length", "3"), ("unit", "years")],
                     })
            {
                var answer = await Use(command, [("player", "Bob"), ("reason", "Because"), ("role", "Captain"), .. length]);
                Assert.That(answer.Text, Does.StartWith("Say how long:"), string.Join(", ", length));
                Assert.That(answer.Answers.Last().Buttons, Is.Empty);
            }
        }

        Assert.That(await Bans(_bob), Is.Empty);
    }

    [Test]
    [Description("A ban for some days and one without an end, for somebody who is away. Nothing happens before the click.")]
    public async Task ServerBan()
    {
        await Prepare();
        var card = await Use("ban", ("player", "Bob"), ("reason", "Set the bar on fire"), ("length", "3"), ("unit", "days"));
        Assert.That(card.Text,
            Does.Contain("Ban from the server, for 3 days").And.Contain(_bob.ToString()).And.Contain("Severity: High").And.Contain("bar on fire"));
        Assert.That(await Bans(_bob), Is.Empty);

        var answer = await Confirm(card);
        var ban = (await Bans(_bob)).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer, Does.StartWith("Bob is banned from the server, until <t:").And.Contain($"This is ban {ban.Id}."));
            Assert.That(ban.ExpirationTime, Is.EqualTo(DateTimeOffset.UtcNow.AddDays(3)).Within(TimeSpan.FromMinutes(5)));
            Assert.That(ban.Reason, Is.EqualTo("Set the bar on fire"));
            Assert.That(ban.Severity, Is.EqualTo(NoteSeverity.High));
            Assert.That(ban.BanningAdmin, Is.EqualTo((NetUserId?) _staff));
            Assert.That(ban.Addresses, Is.Empty);
            Assert.That(Log[^2], Does.Contain("bans Bob").And.Contain("for 3 days").And.Contain("bar on fire"));
            Assert.That(Log[^1], Does.Contain($"This is ban {ban.Id}.").And.Contain(" UTC"), "Discord shows its own kind of dates only in answers.");
        }

        await Confirm(await Use("ban", ("player", _bob.ToString()), ("reason", "Again"), ("unit", "permanent"), ("severity", "minor")));
        var second = (await Bans(_bob)).Single(b => b.Id != ban.Id);
        Assert.That((second.ExpirationTime, second.Severity), Is.EqualTo(((DateTimeOffset?) null, NoteSeverity.Minor)));
    }

    [Test]
    [Description("From Discord nobody bans staff with the same rights, and also not by the computer that they share with a player.")]
    public async Task StaffAreSafe()
    {
        await Prepare();
        byte[] shared = [1, 2, 3, 4];
        var player = await AddAccount("Housemate", shared);
        (string, string)[] options = [("player", "Housemate"), ("reason", "Because"), ("unit", "permanent")];

        await Confirm(await Use("ban", options));
        var hardware = (await Bans(player)).Single().HWIds.Single();
        Assert.That(hardware.Hwid.ToArray(), Is.EqualTo(shared));

        var host = await AddAccount("Host", shared);
        await GiveRights(host, Rights | AdminFlags.Host);
        var refused = await Use("ban", ("player", "Host"), ("reason", "Because"), ("unit", "permanent"));
        Assert.That(refused.Text, Does.StartWith("This person has the same rights as you"));

        var card = await Use("ban", options);
        Assert.That(card.Text, Does.Contain("Only the account is banned, not the computer").And.Not.Contain("Host"));
        await Confirm(card);
        Assert.That((await Bans(player)).Count(b => b.HWIds.IsEmpty), Is.EqualTo(1));

        // It counts at the click who uses it then.
        await GiveRights(host, AdminFlags.Ban);
        card = await Use("ban", options);
        Assert.That(card.Text, Does.Contain("The computer they used last is banned too."));
        await GiveRights(host, Rights | AdminFlags.Host);
        Assert.That(await Confirm(card), Does.Contain("Only the account is banned, not the computer"));
        Assert.That((await Bans(player)).Count(b => b.HWIds.IsEmpty), Is.EqualTo(2));

        // Staff with fewer rights are no reason.
        await GiveRights(host, AdminFlags.Ban);
        Assert.That((await Use("ban", options)).Text, Does.Contain("The computer they used last is banned too."));
    }

    [Test]
    [Description("A whole department is one ban with all its jobs, which counts at once for somebody in the game.")]
    public async Task RoleBans()
    {
        await Prepare();
        var card = await Use("roleban",
            ("player", Player.ToString()),
            ("role", "department:Medical"),
            ("reason", "Because"),
            ("length", "1"),
            ("unit", "hours"));
        Assert.That(card.Text, Does.Contain(@"Ban from Medical \(whole department\), for 1 hour."));
        await Confirm(card);

        var ban = (await Bans(Player, BanType.Role)).Single();
        await Server.WaitAssertion(() =>
        {
            var jobs = _prototypes.Index(Medical).Roles;
            Assert.That(ban.Roles!.Value.Select(r => r.RoleId), Is.EquivalentTo(jobs.Select(j => j.Id)));
            Assert.That(_bans.GetJobBans(Player), Does.Contain(Doctor));
        });

        // Names work too, if there is only one role with it.
        await Confirm(await Use("roleban", ("player", "Bob"), ("role", "traitor"), ("reason", "Because"), ("unit", "permanent")));
        Assert.That((await Bans(_bob, BanType.Role)).Single().Roles!.Value.Single(),
            Is.EqualTo(new BanRoleDef(BanManager.DbTypeAntag, Traitor.Id)));
        foreach (var unclear in new[] { "Free Agent", "Nobody" })
        {
            var answer = await Use("roleban", ("player", "Bob"), ("role", unclear), ("reason", "Because"), ("unit", "permanent"));
            Assert.That(answer.Text, Does.StartWith("I know no role with that name"), unclear);
        }

        // Lifting it takes it out of the memory of the game as well.
        var unban = await Use("unban", ("player", Player.ToString()), ("ban", ban.Id.ToString()!), ("reason", "Enough"));
        Assert.That(await Confirm(unban), Is.EqualTo($"Ban {ban.Id} is lifted."));
        await Server.WaitAssertion(() => Assert.That(_bans.GetJobBans(Player) ?? [], Does.Not.Contain(Doctor)));
    }

    [Test]
    [Description("The suggestions for roles fit Discord, and each of them can be found again.")]
    public async Task RoleSuggestions()
    {
        await Prepare();
        await Use("roleban");
        var medical = await Suggest("roleban", "role", ("role", "medical"));
        Assert.That(medical[0], Is.EqualTo(new ClerkChoice("Medical (whole department)", "department:Medical")));
        Assert.That(medical.Select(c => c.Value), Does.Contain("job:MedicalDoctor"));

        var all = await Suggest("roleban", "role");
        Assert.That(all, Has.Count.EqualTo(25));
        var twins = await Suggest("roleban", "role", ("role", "free agent"));
        Assert.That(twins, Has.Count.GreaterThan(1));
        Assert.That(twins.Select(c => c.Name), Is.Unique);
        Assert.That(all.Concat(twins).Select(c => c.Name.Length), Is.All.LessThanOrEqualTo(100));
        foreach (var choice in twins)
        {
            var card = await Use("roleban", ("player", "Bob"), ("role", choice.Value), ("reason", "Because"), ("unit", "permanent"));
            Assert.That(card.Answers.Last().Buttons, Is.Not.Empty, choice.Value);
        }
    }

    [Test]
    [Description("Only an active ban of the named player can be lifted. The card says whom else it names, and nobody lifts their own.")]
    public async Task Unban()
    {
        await Prepare();
        var eve = await AddAccount("Eve");
        var both = await AddBan("Loud", null, _bob, eve);
        var over = await AddBan("Long ago", DateTimeOffset.UtcNow.AddDays(-1), _bob);
        var other = await AddBan("Other", null, eve);
        Task<FakeInteraction> Lift(object ban, string player = "Bob")
        {
            return Use("unban", ("player", player), ("ban", ban.ToString()!), ("reason", "A mistake"));
        }

        foreach (var wrong in new object[] { other, 99999, "all" })
        {
            Assert.That((await Lift(wrong)).Text, Does.StartWith("There is no ban with that number that names Bob."));
        }

        Assert.That((await Lift(over)).Text, Is.EqualTo($"Ban {over} is over already."));

        var card = await Lift(both);
        var late = await Lift(both);
        Assert.That(card.Text, Does.Contain($"server ban {both}").And.Contain("also names Eve").And.Contain("Loud").And.Contain("A mistake"));
        Assert.That(await Confirm(card), Is.EqualTo($"Ban {both} is lifted."));
        Assert.That((await OnServer(() => Db.GetBanAsync(both)))!.Unban?.UnbanningAdmin, Is.EqualTo((NetUserId?) _staff));
        Assert.That(Log[^2], Does.Contain($"lifts server ban {both} of Bob").And.Contain("A mistake"));
        Assert.That(await Confirm(late), Is.EqualTo($"Somebody has lifted ban {both} already."));

        // A ban that also names an account of their own is theirs, whichever name they type. A server ban would take their rights away.
        var alt = await AddAccount("Alt");
        await OnServer(() => Db.AddDiscordLinkAsync(StaffDiscord, alt, _staff, "test", Clock.Now));
        var own = await AddBan(BanType.Role, "Own", null, _bob, alt);
        Assert.That((await Lift(own)).Text, Does.StartWith("That is about an account of your own."));
        Assert.That((await Lift(own, "Alt")).Text, Does.StartWith("That is about an account of your own."));
        await AddBan("Theirs", null, alt);
        Assert.That((await Lift(own)).Text, Does.StartWith("There is a server ban on an account of yours, or on your computer."));
    }

    [Test]
    [Description("Staff who are shut out by a ban of their computer can't lift it from Discord, also if it names only another account.")]
    public async Task UnbanOwnComputer()
    {
        await Prepare();
        var computer = new ImmutableTypedHwid([5, 6, 7, 8], HwidType.Modern);
        var second = await AddAccount("Second", computer.Hwid.ToArray());
        var ban = await AddBan([computer], second);
        Task<FakeInteraction> Lift() => Use("unban", ("player", "Second"), ("ban", ban.ToString()), ("reason", "Because"));
        var card = await Lift();

        // An account that was linked once.
        await OnServer(async () =>
        {
            var old = await AddLinkedAccount(computer);
            await Db.RemoveDiscordLinkAsync(old, _staff, "test", Clock.Now);
            return true;
        });
        Assert.That(await Confirm(card), Does.StartWith("That ban also names a computer of your own."));
        Assert.That((await Lift()).Text, Does.StartWith("That ban also names a computer of your own."));

        // The main account.
        await OnServer(async () =>
        {
            await Db.UpdatePlayerRecordAsync(_staff, "Boss", IPAddress.Loopback, computer);
            return true;
        });
        Assert.That((await Lift()).Text, Does.StartWith("There is a server ban on an account of yours, or on your computer."));
        Assert.That((await Bans(second)).Single().Unban, Is.Null);
    }

    private async Task<NetUserId> AddLinkedAccount(ImmutableTypedHwid computer)
    {
        var account = new NetUserId(Guid.NewGuid());
        MadeAccounts.Add(account);
        await Db.UpdatePlayerRecordAsync(account, "Old", IPAddress.Loopback, computer);
        await Db.AddDiscordLinkAsync(StaffDiscord, account, _staff, "test", Clock.Now);
        return account;
    }

    private async Task<int> AddBan(ImmutableArray<ImmutableTypedHwid> computers, NetUserId account)
    {
        var ban = await OnServer(() => Db.AddBanAsync(new BanDef(null,
            BanType.Server,
            [account],
            [],
            computers,
            DateTimeOffset.UtcNow,
            null,
            [],
            TimeSpan.Zero,
            "test",
            NoteSeverity.High,
            null,
            null)));
        return ban.Id!.Value;
    }

    [Test]
    [Description("Somebody who is in the game is disconnected by a ban at once. The ban screen does not say who banned them.")]
    [TestOf(typeof(BanDef))]
    public async Task BanOfSomebodyHere()
    {
        await Prepare();
        var player = Player;
        var name = ServerSession!.Name;
        string? told = null;
        void OnDisconnect(object? sender, NetDisconnectedArgs args) => told = args.Reason;
        var net = Client.ResolveDependency<IClientNetManager>();
        await Client.WaitPost(() => net.Disconnect += OnDisconnect);

        var answer = await Confirm(await Use("ban", ("player", player.ToString()), ("reason", "Too loud"), ("length", "3"), ("unit", "days")));
        await RunTicksSync(30);
        var ban = (await Bans(player)).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer, Does.Contain("is banned from the server"));
            Assert.That(Server.PlayerMan.PlayerCount, Is.Zero);
            Assert.That(ban.BanningAdmin, Is.EqualTo((NetUserId?) _staff));
            Assert.That(told, Does.Contain("Too loud").And.Contain("will expire at").And.Not.Contain("Boss").And.Not.Contain("banned by"));
        }

        // The pool needs the client back.
        await Client.WaitPost(() => net.Disconnect -= OnDisconnect);
        await OnServer(() => _bans.PardonBan(ban.Id!.Value, null));
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => net.ClientConnect(null!, 0, name));
        await RunTicksSync(30);
        Assert.That(Server.PlayerMan.PlayerCount, Is.EqualTo(1));
    }

    [Test]
    [Description("Lifted bans have a limit of their own, and bans share theirs with kicks.")]
    public async Task Limits()
    {
        await Prepare();
        await Set(ClerkCVars.StaffActionsPerHour, 1);
        await Set(ClerkCVars.StaffUnbansPerHour, 1);
        (string, string)[] options = [("player", "Bob"), ("reason", "Because"), ("unit", "permanent")];
        await Confirm(await Use("ban", options));
        Assert.That((await Use("roleban", [.. options, ("role", "Captain")])).Text, Does.StartWith("That was your last ban, role ban or kick"));
        Assert.That((await Use("kick", ("player", Player.ToString()), ("reason", "Because"))).Text, Does.StartWith("That was your last ban"));

        var second = await AddBan("Second", null, _bob);
        var first = (await Bans(_bob)).Single(b => b.Id != second).Id;
        await Confirm(await Use("unban", ("player", "Bob"), ("ban", first.ToString()!), ("reason", "Because")));
        var refused = await Use("unban", ("player", "Bob"), ("ban", second.ToString()), ("reason", "Because"));
        Assert.That(refused.Text, Does.StartWith("That was your last lifted ban"));
    }

    [Test]
    [Description("For each command: a click that was waiting does nothing after the right is gone, after the stop switch, and without a staff log.")]
    public async Task WaitingClicks()
    {
        await Prepare();
        var ban = await AddBan("Loud", null, _bob);
        (string, string)[] forEver = [("reason", "Because"), ("unit", "permanent")];
        (string Command, AdminFlags Need, (string, string)[] Options)[] all =
        [
            ("kick", AdminFlags.Moderator, [("player", Player.ToString()), ("reason", "Because")]),
            ("ban", AdminFlags.Ban, [("player", "Bob"), .. forEver]),
            ("roleban", AdminFlags.Ban, [("player", "Bob"), ("role", "Captain"), .. forEver]),
            ("unban", AdminFlags.Ban, [("player", "Bob"), ("ban", ban.ToString()), ("reason", "Because")]),
            ("note", AdminFlags.EditNotes, [("player", "Bob"), ("text", "Test"), ("severity", "high"), ("secret", "True")]),
            ("warn", AdminFlags.EditNotes, [("player", "Bob"), ("text", "Test")]),
        ];

        foreach (var (command, need, options) in all)
        {
            var card = await Use(command, options);
            await GiveRights(_staff, Rights & ~need);
            Assert.That(await Confirm(card), Does.StartWith($"That needs the right \"{need}\""), command);
            await GiveRights(_staff, Rights);

            card = await Use(command, options);
            await OnServer(() =>
            {
                Clerk.SetStaffActions(false, "test");
                return Task.FromResult(true);
            });
            Assert.That(await Confirm(card), Does.StartWith("Staff actions from Discord are switched off."), command);
            await OnServer(() =>
            {
                Clerk.SetStaffActions(true, "test");
                return Task.FromResult(true);
            });

            card = await Use(command, options);
            await Set(ClerkCVars.StaffLogChannel, string.Empty);
            Assert.That(await Confirm(card), Does.StartWith("My staff log does not work"), command);
            await Set(ClerkCVars.StaffLogChannel, StaffLogChannel.ToString());
        }

        var only = (await Bans(_bob)).Single();
        Assert.That((only.Id, only.Unban), Is.EqualTo(((int?) ban, (UnbanDef?) null)));
        Assert.That(await Bans(_bob, BanType.Role), Is.Empty);
        Assert.That((await OnServer(() => Db.GetAllAdminRemarks(_bob))).Where(r => r is AdminNoteRecord or AdminMessageRecord), Is.Empty);
        Assert.That(Server.PlayerMan.PlayerCount, Is.EqualTo(1));
    }

    [Test]
    [Description("As it is shipped: five bans and role bans together in an hour, also if the last two are clicked at the same moment, and five lifted bans.")]
    public async Task ShippedLimits()
    {
        await Prepare();
        (string, string)[] options = [("player", "Bob"), ("reason", "Because"), ("unit", "permanent")];
        for (var i = 0; i < 2; i++)
        {
            await Confirm(await Use("ban", options));
            await Confirm(await Use("roleban", [.. options, ("role", "Captain")]));
        }

        var cards = new[] { await Use("ban", options), await Use("ban", options) };
        var clicks = cards.Select(card => new FakeInteraction(Discord)
            {
                User = StaffDiscord,
                Channel = StaffChannel,
                Kind = ClerkInteractionKind.Button,
                Route = card.Answers.Last().Buttons.Single(b => b.Label == "Confirm").Id,
            })
            .ToList();
        foreach (var click in clicks)
        {
            Discord.Interact(click);
        }

        await Settle();
        Assert.That(clicks.Count(c => c.Text!.StartsWith("Bob is banned")), Is.EqualTo(1));
        Assert.That(clicks.Count(c => c.Text!.StartsWith("That was your last ban, role ban or kick")), Is.EqualTo(1));
        var bans = await Bans(_bob);
        Assert.That((bans.Count, (await Bans(_bob, BanType.Role)).Count), Is.EqualTo((3, 2)));

        for (var i = 0; i < 3; i++)
        {
            await AddBan("More", null, _bob);
        }

        var numbers = (await Bans(_bob)).Select(b => b.Id!.Value.ToString()).ToList();
        foreach (var number in numbers.Take(5))
        {
            Assert.That(await Confirm(await Use("unban", ("player", "Bob"), ("ban", number), ("reason", "Because"))), Does.EndWith("is lifted."));
        }

        var refused = await Use("unban", ("player", "Bob"), ("ban", numbers[5]), ("reason", "Because"));
        Assert.That(refused.Text, Does.StartWith("That was your last lifted ban"));
    }

    [Test]
    [Description("The bans of the chosen player are suggested as soon as they have been read, and only active ones.")]
    public async Task BanSuggestions()
    {
        await Prepare();
        var ban = await AddBan($"Loud {new string('x', 200)}", null, _bob);
        await AddBan("Long ago", DateTimeOffset.UtcNow.AddDays(-1), _bob);
        await Use("unban");

        Assert.That(await Suggest("unban", "ban"), Is.Empty, "Nobody is chosen yet.");
        Assert.That(await Suggest("unban", "ban", ("player", "Bob")), Is.Empty, "They are read now.");
        var choice = (await Suggest("unban", "ban", ("player", "Bob"))).Single();
        Assert.That(choice.Value, Is.EqualTo(ban.ToString()));
        Assert.That(choice.Name, Does.StartWith($"{ban}: server ban, no end date: Loud").And.Length.LessThanOrEqualTo(100));
        Assert.That(await Suggest("unban", "ban", ("player", "Bob"), ("ban", "quiet")), Is.Empty);
        Assert.That(await SuggestIn(OtherChannel, "unban", "ban", ("player", "Bob")), Is.Empty, "The command does not work there either.");

        await Confirm(await Use("unban", ("player", "Bob"), ("ban", choice.Value), ("reason", "Enough")));
        await Suggest("unban", "ban", ("player", "Bob"));
        Assert.That(await Suggest("unban", "ban", ("player", "Bob")), Is.Empty);
    }

    [Test]
    [Description("The staff log gets the number of a note, but neither its text nor whether it is secret.")]
    public async Task Note()
    {
        const string text = "Watch this one";
        await Prepare();
        var card = await Use("note", ("player", "Bob"), ("text", text), ("severity", "medium"), ("secret", "True"));
        Assert.That(card.Text, Does.Contain(text).And.Contain("Severity: Medium").And.Contain("Only staff can read it."));
        Assert.That(await OnServer(() => Db.GetAllAdminRemarks(_bob)), Is.Empty);

        var answer = await Confirm(card);
        var note = (await OnServer(() => Db.GetAllAdminRemarks(_bob))).OfType<AdminNoteRecord>().Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer, Is.EqualTo($"Note {note.Id} about Bob is written."));
            Assert.That((note.Message, note.Severity, note.Secret), Is.EqualTo((text, NoteSeverity.Medium, true)));
            Assert.That(note.CreatedBy?.UserId, Is.EqualTo((NetUserId?) _staff));
            Assert.That(Log[^2], Does.Contain("writes a note about Bob"));
            Assert.That(Log[^1], Does.EndWith($"result: number {note.Id}"));
            Assert.That(Log, Has.None.Contains(text).And.None.Contains("secret").And.None.Contains("Only staff"));
        }
    }

    [Test]
    [Description("A warning waits as a message of the game until the player has confirmed it.")]
    public async Task Warn()
    {
        const string text = "Please read rule 4";
        await Prepare();
        Assert.That(await Confirm(await Use("warn", ("player", "Bob"), ("text", text))), Does.Contain("They will see it when they join."));
        var message = (await OnServer(() => Db.GetAllAdminRemarks(_bob))).OfType<AdminMessageRecord>().Single();
        Assert.That((message.Message, message.Dismissed), Is.EqualTo((text, false)));
        Assert.That(Log, Has.None.Contains(text));
        Assert.That(Log, Has.Some.EndsWith($"result: number {message.Id}"));
        Assert.That(await Windows(), Is.Empty);
    }

    [Test]
    [Description("Somebody in the game has a warning on the screen at once. Confirmed for good, it does not come again at the next join.")]
    public async Task WarnInTheGame()
    {
        await Set(CCVars.MessageWaitTime, 0f);
        await Prepare();
        var name = ServerSession!.Name;
        var player = Player;

        // One that staff in the game write still waits for the next join.
        await OnServer(() => _notes.AddAdminRemark(_staff, "Boss", player, NoteType.Message, "From the game", null, false, null));
        await RunTicksSync(5);
        Assert.That(await Windows(), Is.Empty);

        var done = await Confirm(await Use("warn", ("player", player.ToString()), ("text", "First warning")));
        Assert.That(done, Does.Contain("they have it on their screen now"));
        await RunTicksSync(5);
        Assert.That(await Windows(), Is.EqualTo(new[] { "You have received an administrative message.|First warning" }));
        await Dismiss(true);
        Assert.That(await Windows(), Is.Empty);
        Assert.That((await Messages(player)).Single(m => m.Message == "First warning").Dismissed);

        await Confirm(await Use("warn", ("player", player.ToString()), ("text", "Second warning")));
        await RunTicksSync(5);
        Assert.That(await Windows(), Has.Count.EqualTo(1));
        await Rejoin(name);
        Assert.That(await Windows(),
            Is.EqualTo(new[] { "You have received administrative messages since the last time you played on this server.|From the game|Second warning" }),
            "The first one was confirmed, the others were not.");

        await Dismiss(true);
        await Rejoin(name);
        Assert.That(await Windows(), Is.Empty);
    }

    [Test]
    [Description("A warning that is written while its player is joining shows once, whichever way finds it first.")]
    public async Task WarnWhileJoining()
    {
        await Prepare();
        var player = Player;
        var number = await OnServer(() => _notes.AddAdminRemark(_staff, "Boss", player, NoteType.Message, "Read this", null, false, null));
        await Rejoin(ServerSession!.Name);
        Assert.That(await Windows(), Has.Count.EqualTo(1));

        var system = Server.System<ServerAdminNotesSystem>();
        Assert.That(await OnServer(() => system.ShowMessage(player, number!.Value)), "They do have it on the screen.");
        await RunTicksSync(5);
        Assert.That(await Windows(), Has.Count.EqualTo(1));
        Assert.That(await OnServer(() => system.ShowMessage(_bob, number!.Value)), Is.False);
    }

    private async Task<List<AdminMessageRecord>> Messages(NetUserId account)
    {
        return (await OnServer(() => Db.GetAllAdminRemarks(account))).OfType<AdminMessageRecord>().ToList();
    }

    private IEnumerable<AdminMessagePopupWindow> OpenWindows()
    {
        return Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<AdminMessagePopupWindow>();
    }

    /// <summary>
    /// The windows with messages from staff on the screen of the test player: for each the heading and the messages.
    /// </summary>
    private async Task<List<string>> Windows()
    {
        var windows = new List<string>();
        await Client.WaitPost(() =>
        {
            foreach (var window in OpenWindows())
            {
                var heading = window.FindControl<RichTextLabel>("Description").GetMessage();
                var messages = window.FindControl<BoxContainer>("MessageContainer").Children
                    .Select(message => message.FindControl<RichTextLabel>("Message").GetMessage());
                windows.Add(string.Join('|', messages.Prepend(heading).Select(line => FormattedMessage.RemoveMarkupPermissive(line!).ReplaceLineEndings(" "))));
            }
        });
        return windows;
    }

    private async Task Dismiss(bool forGood)
    {
        await Client.WaitPost(() =>
        {
            var pressed = typeof(AdminMessagePopupWindow).GetField(forGood ? "OnAcceptPressed" : "OnDismissPressed", BindingFlags.Instance | BindingFlags.NonPublic);
            ((Action) pressed!.GetValue(OpenWindows().Single())!)();
        });

        // The database is asked for each message.
        for (var i = 0; i < 20; i++)
        {
            await RunTicksSync(1);
            await Task.Delay(5);
        }
    }

    private async Task Rejoin(string name)
    {
        await Client.WaitPost(() => Client.ResolveDependency<IClientNetManager>().ClientDisconnect("test"));
        await RunTicksSync(10);
        Assert.That(Server.PlayerMan.PlayerCount, Is.Zero);
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => Client.ResolveDependency<IClientNetManager>().ClientConnect(null!, 0, name));
        await RunTicksSync(40);
        Assert.That(Server.PlayerMan.PlayerCount, Is.EqualTo(1));
    }
}
