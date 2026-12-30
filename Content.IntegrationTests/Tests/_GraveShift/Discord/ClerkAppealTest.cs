// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Appeals;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Connection;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared.Database;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// Shared set-up of the tests of ban appeals: the three channels, bans and appeals that are already in the database.
/// </summary>
public abstract class ClerkAppealTest : ClerkTest
{
    protected const ulong AppealChannel = 2011;
    protected const ulong AppealForum = 2012;
    protected const ulong AppealStaffChannel = 2013;

    /// <summary>
    /// The reason of all bans that do not say another one.
    /// </summary>
    protected const string BanReason = "Broke into the armory";

    /// <summary>
    /// The work on an appeal waits for the outbox, but nobody waits for the work.
    /// </summary>
    protected override bool ClockGoesOn => true;

    private static readonly Regex CodePattern = new("[A-HJKMNP-Z2-9]{5}-[A-HJKMNP-Z2-9]{5}", RegexOptions.CultureInvariant);

    [SidedDependency(Side.Server)] protected readonly ClerkAppealSystem Appeals = default!;
    [SidedDependency(Side.Server)] protected readonly AppealCodeManager Codes = default!;
    [SidedDependency(Side.Server)] protected readonly IBanManager Bans = default!;

    /// <summary>
    /// The code in what a banned person reads, or null if there is none.
    /// </summary>
    protected static string? CodeIn(string text) => CodePattern.Match(text) is { Success: true } code ? code.Value : null;

    /// <summary>
    /// Whether the channels are set from the start.
    /// </summary>
    protected virtual bool AppealsOn => true;

    public override async Task DoSetup()
    {
        await base.DoSetup();
        await Server.WaitPost(ForgetCodes);

        Discord.Channels[AppealForum] = new ClerkChannelCheck(true, ClerkChannelKind.Forum, "appeals", (ClerkPermissions) ~0);
        if (!AppealsOn)
            return;

        await Set(ClerkCVars.AppealChannel, AppealChannel.ToString());
        await Set(ClerkCVars.AppealForum, AppealForum.ToString());
        await Set(ClerkCVars.AppealStaffChannel, AppealStaffChannel.ToString());
        await Settle();
    }

    /// <summary>
    /// Codes are only in the memory of the server, which goes on to the next test.
    /// </summary>
    private void ForgetCodes()
    {
        foreach (var (owner, name) in new (object, string)[] { (Codes, "_codes"), (Appeals, "_myCodes"), (Appeals, "_myDrafts") })
        {
            var field = owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, name);
            ((IDictionary) field!.GetValue(owner)!).Clear();
        }
    }

    /// <summary>
    /// Puts a ban into the database, without the game doing anything about it. Bans go by the real time, not by <see cref="ClerkTest.Clock"/>.
    /// </summary>
    /// <param name="end">Null for a ban without an end.</param>
    /// <param name="admin">Who gave it. That account must have been on the server.</param>
    /// <param name="roles">For a role ban, the jobs.</param>
    protected Task<BanDef> PutBan(
        NetUserId[] accounts,
        DateTimeOffset? end = null,
        NetUserId? admin = null,
        string reason = BanReason,
        int[]? rounds = null,
        string[]? roles = null,
        ImmutableTypedHwid[]? computers = null)
    {
        return OnServer(() => Db.AddBanAsync(new BanDef(null,
            roles == null ? BanType.Server : BanType.Role,
            [..accounts],
            [],
            [..computers ?? []],
            DateTimeOffset.UtcNow - TimeSpan.FromDays(2),
            end,
            [..rounds ?? []],
            TimeSpan.Zero,
            reason,
            NoteSeverity.High,
            admin,
            null,
            roles: roles?.Select(role => new BanRoleDef("Job", role)).ToImmutableArray())));
    }

    /// <summary>
    /// Puts an appeal into the database as the form does. The bot finds it at the next <see cref="ClerkTest.Pass"/> of a minute.
    /// </summary>
    protected async Task<BanAppealInfo> PutAppeal(BanDef ban, NetUserId? player = null, ulong user = PlayerDiscord, int? waitForRound = null)
    {
        var result = await OnServer(() => Db.AddBanAppealAsync(new NewBanAppeal(ban.Id!.Value,
                player ?? Player,
                "Name of the player",
                user,
                FakeClerkDiscord.Guild,
                "what happened",
                "why to lift it",
                "what will be different",
                "the other accounts",
                waitForRound),
            100,
            Clock.Now));
        Assert.That(result.Status, Is.EqualTo(AddBanAppealStatus.Added));
        return result.Appeal!;
    }

    /// <summary>
    /// The appeal as it is now.
    /// </summary>
    protected async Task<BanAppealInfo> Read(BanAppealInfo appeal)
    {
        var now = await OnServer(() => Db.GetBanAppealAsync(appeal.Id));
        Assert.That(now, Is.Not.Null);
        return now!;
    }

    /// <summary>
    /// The ban as it is now.
    /// </summary>
    protected async Task<BanDef> Read(BanDef ban)
    {
        var now = await OnServer(() => Db.GetBanAsync(ban.Id!.Value));
        Assert.That(now, Is.Not.Null);
        return now!;
    }
}
