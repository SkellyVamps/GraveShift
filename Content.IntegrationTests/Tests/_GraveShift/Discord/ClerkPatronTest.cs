// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Net;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Patrons;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Server._RMC14.LinkAccount;
using Content.Server.Database;
using Content.Shared._RMC14.GhostColor;
using Content.Shared.Administration;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// Patron levels for roles on Discord, from the role to what the game knows about the player.
/// </summary>
[TestOf(typeof(ClerkPatronSystem))]
public sealed class ClerkPatronTest : ClerkTest
{
    // Numbers of the levels in the database.
    private const int Ember = 5;
    private const int Lantern = 4;
    private const int Lighthouse = 1;

    // Roles on Discord.
    private const ulong EmberRole = 505;
    private const ulong LanternRole = 504;
    private const ulong LighthouseRole = 501;
    private const ulong BoosterRole = 500;

    private static readonly TimeSpan Day = TimeSpan.FromDays(1);

    [SidedDependency(Side.Server)] private readonly ClerkPatronSystem _system = default!;
    [SidedDependency(Side.Server)] private readonly LinkAccountManager _patrons = default!;

    #region Helpers

    /// <summary>
    /// The bot looks at everybody after a login and every hour, and works on its own.
    /// </summary>
    private async Task Finish()
    {
        for (var i = 0; i < 1000; i++)
        {
            await Settle();
            if (!_system.IsChecking)
                return;
        }

        Assert.Fail("The check did not come to an end.");
    }

    private async Task Wait(TimeSpan time)
    {
        await Pass(time);
        await Finish();
    }

    private async Task SetRole(CVarDef<string> setting, ulong role)
    {
        await Set(setting, role.ToString());
        await Finish();
    }

    /// <summary>
    /// The owner fills in three of the five roles. There is a role for boosters too.
    /// </summary>
    private async Task SetRoles()
    {
        AddRoles();
        await SetRole(ClerkCVars.PatronRoleEmber, EmberRole);
        await SetRole(ClerkCVars.PatronRoleLantern, LanternRole);
        await SetRole(ClerkCVars.PatronRoleLighthouse, LighthouseRole);
    }

    private void AddRoles()
    {
        foreach (var (id, name) in new[] { (EmberRole, "Ember"), (LanternRole, "Lantern"), (LighthouseRole, "Lighthouse"), (BoosterRole, "Booster") })
        {
            Discord.Roles.Add(new FakeRole { Id = id, Name = name, Booster = id == BoosterRole });
        }
    }

    private async Task ChangeRoles(params ulong[] roles)
    {
        Discord.ChangeRoles(PlayerDiscord, roles);
        await Finish();
    }

    private Task<DiscordPatronRow?> Row(NetUserId? account = null) => OnServer(() => Db.GetDiscordPatronAsync(account ?? Player));

    /// <summary>
    /// The level of the test player as the game knows it, by the name of its prototype.
    /// </summary>
    private string? Level() => _patrons.GetPatron(Player)?.Tier?.Id;

    private async Task ExpectLevel(string? level, string because = "")
    {
        Assert.That(Level(), Is.EqualTo(level), because);
        var stored = await OnServer(() => Db.GetPatron(Player, default));
        Assert.That(stored == null, Is.EqualTo(level == null), "The game and the database say different things.");
    }

    private const string EmberLevel = "PatronTierAssistant";
    private const string LanternLevel = "PatronTierJanitor";
    private const string LighthouseLevel = "PatronTierCentralCommand";

    /// <summary>
    /// What "patron:set" does.
    /// </summary>
    private async Task SetByHand(string level)
    {
        await Server.WaitPost(() => Server.ConsoleHost.ExecuteCommand($"patron:set \"{ServerSession!.Name}\" {level}"));
        for (var i = 0; i < 300 && Level() != (level == "none" ? null : level); i++)
        {
            await Server.WaitRunTicks(1);
            await Task.Delay(1);
        }

        await Finish();
    }

    private async Task<NetUserId> AddSecondAccount()
    {
        var account = new NetUserId(Guid.NewGuid());
        MadeAccounts.Add(account);
        await OnServer(async () =>
        {
            await Db.UpdatePlayerRecordAsync(account, "Second", IPAddress.Loopback, null);
            await Db.AddDiscordLinkAsync(PlayerDiscord, account, Player, "test", Clock.Now);
            return true;
        });
        return account;
    }

    private async Task<string> Check()
    {
        var answer = await Interact(new FakeInteraction(Discord)
        {
            User = Stranger,
            Channel = StaffChannel,
            DiscordAdministrator = true,
            Kind = ClerkInteractionKind.Command,
            Route = "clerk check",
        });
        return string.Join('\n', answer.FollowUps.Select(f => f.Post.Text).Prepend(answer.Text));
    }

    #endregion

    [Test]
    [Description("Without a role in the settings nobody gets anything, boosters neither, and Discord is not asked.")]
    public async Task Silent()
    {
        AddRoles();
        await LinkPlayer();
        Discord.Calls.Clear();
        await ChangeRoles(BoosterRole, LighthouseRole);
        await ChangeState(ClerkState.Ready);
        await Wait(ClerkPatronSystem.EverybodyInterval);

        await ExpectLevel(null);
        Assert.That(await Row(), Is.Null);
        Assert.That(Discord.Calls, Has.None.EqualTo(nameof(IClerkDiscord.GetMembers)).And.None.EqualTo(nameof(IClerkDiscord.GetMember)));
        Assert.That(await Check(), Does.Contain("\u2713 patron perks: switched off for everybody, boosters too"));
    }

    [Test]
    [Description("The best role counts, at once and also for somebody who is in the game. A better one counts at once too.")]
    public async Task BestRole()
    {
        await LinkPlayer();
        await SetRoles();
        await ExpectLevel(null);

        await ChangeRoles(EmberRole);
        await ExpectLevel(EmberLevel);
        await ChangeRoles(EmberRole, LighthouseRole, LanternRole);
        await ExpectLevel(LighthouseLevel);
        Assert.That(await Row(), Is.EqualTo(new DiscordPatronRow(Player, true, new DiscordPatronState(Lighthouse))));
        Assert.That(Discord.Calls, Has.None.EqualTo(nameof(IClerkDiscord.GetMember)), "The roles come with the news.");
    }

    [Test]
    [Description("Whoever has the role already gets the level when the owner fills in its number, and after a restart.")]
    public async Task RoleWasThereBefore()
    {
        AddRoles();
        await LinkPlayer();
        await ChangeRoles(LanternRole);
        await SetRole(ClerkCVars.PatronRoleLantern, LanternRole);
        await ExpectLevel(LanternLevel);
    }

    [Test]
    [Description("Boosters get Ember once any role is set. A better role wins, and the setting can switch it off.")]
    public async Task Boosters()
    {
        await LinkPlayer();
        await SetRoles();
        await ChangeRoles(BoosterRole);
        await ExpectLevel(EmberLevel);
        await ChangeRoles(BoosterRole, LanternRole);
        await ExpectLevel(LanternLevel);

        await Set(ClerkCVars.PatronGraceDays, 0);
        await Set(ClerkCVars.BoosterPerks, false);
        await Finish();
        await ChangeRoles(BoosterRole);
        await ExpectLevel(null);
    }

    [Test]
    [Description("Discord makes the role for boosters with the first boost. Whoever that is gets the level at once, and other new roles cost only one question.")]
    public async Task FirstBooster()
    {
        await LinkPlayer();
        Discord.Roles.Add(new FakeRole { Id = LanternRole, Name = "Lantern" });
        await SetRole(ClerkCVars.PatronRoleLantern, LanternRole);
        Discord.Calls.Clear();
        Discord.Roles.Add(new FakeRole { Id = 600, Name = "Something else" });
        await ChangeRoles(600);
        await ChangeRoles(600, LanternRole);
        await ChangeRoles(600);
        await ExpectLevel(LanternLevel);
        Assert.That(Discord.Calls.Count(c => c == nameof(IClerkDiscord.GetRoles)), Is.EqualTo(1));

        await Set(ClerkCVars.PatronGraceDays, 0);
        await Finish();
        await ExpectLevel(null);
        Discord.Roles.Add(new FakeRole { Id = BoosterRole, Name = "Booster", Booster = true });
        await ChangeRoles(600, BoosterRole);
        await ExpectLevel(EmberLevel);
        Discord.Calls.Clear();
        Discord.Roles.Add(new FakeRole { Id = 601, Name = "One more" });
        await ChangeRoles(600, 601, BoosterRole);
        Assert.That(Discord.Calls, Has.None.EqualTo(nameof(IClerkDiscord.GetRoles)));
    }

    [Test]
    [Description("Removing somebody's data takes a level that the bot gave, at once and with all choices. One that was given by hand stays.")]
    public async Task ErasedData([Values] bool byHand, [Values] bool unlinkedBefore)
    {
        await Set(ClerkCVars.UnlinkDays, 0);
        await SetRights(AdminFlags.None); // Otherwise the test player counts as a host.
        await LinkPlayer();
        await SetRoles();
        await ChangeRoles(LighthouseRole);
        await Server.WaitPost(() => _patrons.SetGhostCosmetics(Player, null, "hat", null));
        if (byHand)
            await SetByHand(LanternLevel);
        if (unlinkedBefore)
            await ClickIn(await Command(PlayerDiscord, "unlink"), "Confirm");
        await Finish();
        await ExpectLevel(byHand ? LanternLevel : LighthouseLevel);

        // Staff do this, on another account.
        var staff = await AddStaff();
        var card = await Command(Stranger, "links erase", ("user", PlayerDiscord.ToString()));
        Assert.That(card.Text, Does.Contain("Patron perks that came from a role here end at once"));
        Assert.That((await ClickIn(card, "Confirm")).Text, Does.StartWith("I have removed"));
        await Finish();
        await ExpectLevel(byHand ? LanternLevel : null);
        Assert.That(await Row() == null, Is.EqualTo(!byHand));
        Assert.That(_patrons.GetPatron(Player)?.GhostCosmetics?.Hat, Is.EqualTo(byHand ? "hat" : null));

        // Nothing comes back by itself, although the role is still there.
        await Wait(ClerkPatronSystem.EverybodyInterval);
        await ExpectLevel(byHand ? LanternLevel : null);
        await OnServer(async () =>
        {
            await Db.RemoveAdminAsync(staff);
            return true;
        });
    }

    /// <summary>
    /// Makes the stranger on Discord a staff member who may remove data.
    /// </summary>
    private async Task<NetUserId> AddStaff()
    {
        var staff = new NetUserId(Guid.NewGuid());
        MadeAccounts.Add(staff);
        await OnServer(async () =>
        {
            await Db.UpdatePlayerRecordAsync(staff, "Staff", IPAddress.Loopback, null);
            await Db.AddDiscordLinkAsync(Stranger, staff, staff, "test", Clock.Now);
            await Db.ConfirmDiscordRightsAsync(staff, Stranger, Clock.Now);
            await Db.AddAdminAsync(new Admin
            {
                UserId = staff.UserId,
                Flags = AdminFlagsHelper.FlagsToNames(AdminFlags.Ban | AdminFlags.Host).Select(f => new AdminFlag { Flag = f }).ToList(),
            });
            return true;
        });
        return staff;
    }

    [Test]
    [Description("After the role is gone the perks last for 7 days. Back on day 6, nothing is lost. After the end, all choices come back with the role.")]
    public async Task Grace()
    {
        await LinkPlayer();
        await SetRoles();
        await ChangeRoles(LighthouseRole);
        await Server.WaitPost(() =>
        {
            _patrons.SetGhostCosmetics(Player, null, "hat", null);
            _patrons.SetOocIcon(Player, "OocIconCaptain");
        });

        await ChangeRoles();
        await ExpectLevel(LighthouseLevel);
        await Wait(6 * Day);
        await ExpectLevel(LighthouseLevel);
        await ChangeRoles(LighthouseRole);
        Assert.That((await Row())?.State, Is.EqualTo(new DiscordPatronState(Lighthouse)));
        await Wait(2 * Day);
        await ExpectLevel(LighthouseLevel, "The days begin anew.");

        await ChangeRoles();
        await Wait(7 * Day - TimeSpan.FromMinutes(1));
        await ExpectLevel(LighthouseLevel);
        await Wait(ClerkPatronSystem.EverybodyInterval);
        await ExpectLevel(null);
        Assert.That((await Row())?.State.EndedAt, Is.EqualTo(Clock.Now));

        await ChangeRoles(LighthouseRole);
        await ExpectLevel(LighthouseLevel);
        Assert.That(_patrons.GetPatron(Player)?.GhostCosmetics?.Hat, Is.EqualTo("hat"));
        Assert.That(_patrons.GetPatron(Player)?.OocIcon, Is.EqualTo("OocIconCaptain"));
    }

    [Test]
    [Description("From Lighthouse to Ember: the high level stays for 7 days, then it drops to the lower one. Losing that one too does not start anew.")]
    public async Task Lower()
    {
        await LinkPlayer();
        await SetRoles();
        await ChangeRoles(LighthouseRole, BoosterRole);
        await ChangeRoles(BoosterRole);
        await Wait(6 * Day);
        await ExpectLevel(LighthouseLevel);
        await Wait(2 * Day);
        await ExpectLevel(EmberLevel);
        Assert.That((await Row())?.State, Is.EqualTo(new DiscordPatronState(Ember)));

        await ChangeRoles(LighthouseRole, BoosterRole);
        await ChangeRoles(LanternRole);
        await Wait(4 * Day);
        await ChangeRoles();
        await Wait(3 * Day);
        await ExpectLevel(null);
    }

    [Test]
    [Description("A level that was given by hand stays, whatever roles there are. That also goes for one that the bot gave first.")]
    public async Task ByHand()
    {
        await LinkPlayer();
        await SetRoles();
        await SetByHand(LanternLevel);
        await ChangeRoles(LighthouseRole);
        await ExpectLevel(LanternLevel);
        await ChangeRoles();
        await Wait(8 * Day);
        await ExpectLevel(LanternLevel);

        await SetByHand("none");
        await ExpectLevel(null);
        await ChangeRoles(LighthouseRole);
        await ExpectLevel(LighthouseLevel);
        await SetByHand(EmberLevel);
        await ChangeRoles();
        await Wait(8 * Day);
        await ExpectLevel(EmberLevel);
        Assert.That((await Row())?.FromDiscord, Is.False);
    }

    [Test]
    [Description("If the level is taken by hand and the role is still there, it comes back within the hour, as the guide says.")]
    public async Task TakenByHand()
    {
        await LinkPlayer();
        await SetRoles();
        await ChangeRoles(LanternRole);
        await SetByHand("none");
        await ExpectLevel(null);
        await Wait(ClerkPatronSystem.EverybodyInterval);
        await ExpectLevel(LanternLevel);
    }

    [Test]
    [Description("Leaving Discord and ending the link count like losing the role. Coming back and linking anew bring it back.")]
    public async Task LeavingAndUnlinking()
    {
        await Set(ClerkCVars.UnlinkDays, 0);
        await LinkPlayer();
        await SetRoles();
        await ChangeRoles(LanternRole);
        Discord.Leave(PlayerDiscord);
        await Finish();
        var lost = Clock.Now;
        Assert.That((await Row())?.State, Is.EqualTo(new DiscordPatronState(Lantern, lost)));

        Discord.Join(PlayerDiscord, "Back again");
        await ChangeRoles(LanternRole);
        Assert.That((await Row())?.State.RoleLostAt, Is.Null);

        await ClickIn(await Command(PlayerDiscord, "unlink"), "Confirm");
        await Finish();
        Assert.That((await Row())?.State.RoleLostAt, Is.Not.Null);
        await ExpectLevel(LanternLevel);
        await Wait(3 * Day);

        var code = Guid.NewGuid();
        await OnServer(async () =>
        {
            await Db.SetLinkingCode(Player, code);
            return true;
        });
        await CommandIn(PlayerDiscord, LinkChannel, "link", ("code", code.ToString()));
        await Finish();
        Assert.That((await Row())?.State, Is.EqualTo(new DiscordPatronState(Lantern)));

        await ClickIn(await Command(PlayerDiscord, "unlink"), "Confirm");
        await Wait(8 * Day);
        await ExpectLevel(null);
    }

    [Test]
    [Description("A second account gets nothing.")]
    public async Task OnlyTheMainAccount()
    {
        await LinkPlayer();
        var second = await AddSecondAccount();
        await SetRoles();
        await ChangeRoles(LanternRole);
        await Wait(ClerkPatronSystem.EverybodyInterval);
        await ExpectLevel(LanternLevel);
        Assert.That(await Row(second), Is.Null);
    }

    [Test]
    [Description("With another main account, the level begins there at once and runs out on the old one.")]
    public async Task AnotherMainAccount()
    {
        await LinkPlayer();
        var second = await AddSecondAccount();
        await SetRoles();
        await ChangeRoles(LanternRole);
        await SetRights(AdminFlags.Ban | AdminFlags.Host);

        // Staff do this for the player. Here it is the same person.
        await ClickIn(await Command(PlayerDiscord, "links main", ("user", PlayerDiscord.ToString()), ("player", "Second")), "Confirm");
        await Finish();
        Assert.That((await Row(second))?.State, Is.EqualTo(new DiscordPatronState(Lantern)));
        Assert.That((await Row())?.State.RoleLostAt, Is.Not.Null);
        await Wait(7 * Day);
        await ExpectLevel(null);
        Assert.That((await Row(second))?.State, Is.EqualTo(new DiscordPatronState(Lantern)));
    }

    [Test]
    [Description("Somebody who is a ghost loses their colour when the level drops to one without that perk. It is kept for later.")]
    public async Task GhostColour()
    {
        await LinkPlayer();
        await SetRoles();
        await Set(ClerkCVars.PatronGraceDays, 0);
        await ChangeRoles(LighthouseRole);
        EntityUid ghost = default;
        await OnServer(async () =>
        {
            ghost = SEntMan.Spawn("MobObserver", MapCoordinates.Nullspace);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, ghost);
            await Db.SetGhostColor(Player, System.Drawing.Color.Red);
            await _patrons.ReloadPatron(ServerSession!);
            return true;
        });
        Assert.That(SEntMan.GetComponent<GhostColorComponent>(ghost).Color, Is.EqualTo(Color.Red));

        await ChangeRoles(EmberRole);
        await ExpectLevel(EmberLevel);
        Assert.That(SEntMan.GetComponent<GhostColorComponent>(ghost).Color, Is.Null);
        await ChangeRoles(LighthouseRole);
        Assert.That(SEntMan.GetComponent<GhostColorComponent>(ghost).Color, Is.EqualTo(Color.Red));
    }

    [Test]
    [Description("If the list of members can't be read, or the bot has no connection, nothing ends. /clerk check says so, and it goes on by itself.")]
    public async Task IncompleteList()
    {
        await LinkPlayer();
        await SetRoles();
        await ChangeRoles(LanternRole);
        await ChangeRoles();

        await ChangeState(ClerkState.Connecting);
        await Wait(8 * Day);
        await ExpectLevel(LanternLevel);

        Discord.Fail = method => method == nameof(IClerkDiscord.GetMembers) ? new ClerkException(ClerkErrorKind.Unreachable, "test") : null;
        await ChangeState(ClerkState.Ready);
        await Finish();
        await ExpectLevel(LanternLevel);
        Assert.That((await Row())?.State.EndedAt, Is.Null);
        Assert.That(await Check(), Does.Contain("\u2717 patron perks: my last look at the roles went wrong."));

        var calls = Discord.Calls.Count(c => c == nameof(IClerkDiscord.GetMembers));
        Discord.Join(700_000, "Somebody");
        await Wait(TimeSpan.FromSeconds(5));
        Assert.That(Discord.Calls.Count(c => c == nameof(IClerkDiscord.GetMembers)), Is.EqualTo(calls), "It waits before it tries again.");

        Discord.Fail = null;
        await Wait(TimeSpan.FromMinutes(1));
        await ExpectLevel(null);
        Assert.That(await Check(), Does.Not.Contain("went wrong"));
    }

    [Test]
    [Description("If all numbers are taken out of the settings again, levels from the bot run out like after a lost role.")]
    public async Task SwitchedOff()
    {
        await LinkPlayer();
        await SetRoles();
        await ChangeRoles(LanternRole);
        foreach (var setting in new[] { ClerkCVars.PatronRoleEmber, ClerkCVars.PatronRoleLantern, ClerkCVars.PatronRoleLighthouse })
        {
            await Set(setting, "");
        }

        await Finish();
        await ExpectLevel(LanternLevel);
        Assert.That(await Check(), Does.Contain("switched off for everybody").And.Contain("One role is gone or lower now. That level ends or drops 7 days after I saw it."));
        await Wait(7 * Day);
        await ExpectLevel(null);
    }

    [Test]
    [Description("The check shows the roles, those that do not exist, and how many levels there are.")]
    public async Task CheckLines()
    {
        await LinkPlayer();
        await SetRoles();
        await SetRole(ClerkCVars.PatronRoleBeacon, 12345);
        await ChangeRoles(LanternRole);
        var check = await Check();
        Assert.That(check, Does.Contain($"\u2713 patron level Lantern: <@&{LanternRole}>")
            .And.Contain($"\u2717 patron level Beacon: there is no role with the number in {ClerkCVars.PatronRoleBeacon.Name}.")
            .And.Contain($"\u2713 Boosters (<@&{BoosterRole}>) get the patron level Ember.")
            .And.Contain("\u2713 One account has its patron level through Discord."));
    }

    [Test]
    [Description("Each setting brings the level that it is named after, not one of Goob's others.")]
    public async Task FiveLevels()
    {
        await LinkPlayer();
        await Set(ClerkCVars.PatronGraceDays, 0);
        (CVarDef<string> Setting, string Name)[] levels =
        [
            (ClerkCVars.PatronRoleEmber, "Ember"),
            (ClerkCVars.PatronRoleLantern, "Lantern"),
            (ClerkCVars.PatronRoleFloodlight, "Floodlight"),
            (ClerkCVars.PatronRoleBeacon, "Beacon"),
            (ClerkCVars.PatronRoleLighthouse, "Lighthouse"),
        ];
        for (var i = 0; i < levels.Length; i++)
        {
            await SetRole(levels[i].Setting, 600 + (ulong) i);
        }

        for (var i = 0; i < levels.Length; i++)
        {
            await ChangeRoles(600 + (ulong) i);
            Assert.That(_patrons.GetPatron(Player)?.Tier?.Tier, Is.EqualTo(levels[i].Name));
        }
    }

    [Test]
    [Description("A crowd that joins costs no request to Discord.")]
    public async Task Crowd()
    {
        await LinkPlayer();
        await SetRoles();
        Discord.Calls.Clear();
        foreach (var i in Enumerable.Range(0, 50))
        {
            Discord.Join(500_000 + (ulong) i, "Stranger");
        }

        await Finish();
        Assert.That(Discord.Calls, Is.Empty);
    }
}
