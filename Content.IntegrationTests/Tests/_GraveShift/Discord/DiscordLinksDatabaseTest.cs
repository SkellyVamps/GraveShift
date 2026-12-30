// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Net;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._GraveShift.Body;
using Content.Server.Database;
using Content.Shared.Database;
using Content.Shared.Humanoid.Markings;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// What the database keeps for the Discord bot: links, the reward for linking, roles and messages.
/// </summary>
[TestOf(typeof(ServerDbBase))]
[Parallelizable(ParallelScope.Self)] // One after the other, so that they share a server.
[Description("Runs on SQLite, and also on PostgreSQL if " + CharacterDatabase.PostgresVariable + " holds a connection string. Without it nothing here covers PostgreSQL.")]
public sealed class DiscordLinksDatabaseTest : GameTest
{
    private const string MigrationBefore = "GraveShiftOrganMarkings";

    // As large as real ones, which do not fit into 32 bits.
    private const ulong Person = 1111111111111111111;
    private const ulong Other = 1222222222222222222;
    private const ulong Guild = 1333333333333333333;

    private static readonly DateTimeOffset Now = new(2026, 7, 10, 21, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Month = TimeSpan.FromDays(30);
    private static readonly TimeSpan CodeAge = TimeSpan.FromMinutes(30);
    private static readonly NetUserId Staff = new(new Guid("aaaaaaaa-0000-0000-0000-000000000001"));

    private static IEnumerable<string> Engines => CharacterDatabase.Engines;

    [SidedDependency(Side.Server)] private readonly MarkingManager _markings = default!;
    [SidedDependency(Side.Server)] private readonly IConfigurationManager _cfg = default!;
    [SidedDependency(Side.Server)] private readonly ILogManager _log = default!;

    private Task<CharacterDatabase> Create(string engine) => CharacterDatabase.Create(engine, _cfg, _log, _markings);

    #region Helpers

    private static async Task<NetUserId> AddPlayer(CharacterDatabase database, string name)
    {
        var id = Guid.NewGuid();
        await using var context = database.OpenContext();
        context.Player.Add(new Player
        {
            UserId = id,
            LastSeenUserName = name,
            FirstSeenTime = Now.UtcDateTime,
            LastSeenTime = Now.UtcDateTime,
            LastSeenAddress = IPAddress.Loopback,
        });
        await context.SaveChangesAsync();
        return new NetUserId(id);
    }

    private static async Task<Guid> AddCode(CharacterDatabase database, NetUserId player, DateTimeOffset? made = null)
    {
        var code = Guid.NewGuid();
        await using var context = database.OpenContext();
        await context.RMCLinkingCodes.Where(c => c.PlayerId == player.UserId).ExecuteDeleteAsync();
        context.RMCLinkingCodes.Add(new RMCLinkingCodes { PlayerId = player.UserId, Code = code, CreationTime = (made ?? Now).UtcDateTime });
        await context.SaveChangesAsync();
        return code;
    }

    private static async Task Link(CharacterDatabase database, ServerDbBase db, ulong discord, NetUserId player, DateTimeOffset? when = null)
    {
        var code = await AddCode(database, player, when);
        var result = await db.RedeemLinkCodeAsync(discord, code, CodeAge, when ?? Now);
        Assert.That(result.Status, Is.EqualTo(RedeemLinkCodeStatus.Linked));
    }

    private static async Task<int> Coins(CharacterDatabase database, NetUserId player)
    {
        await using var context = database.OpenContext();
        return await context.Player.Where(p => p.UserId == player.UserId).Select(p => p.ServerCurrency).SingleAsync();
    }

    /// <summary>
    /// Every person with links has exactly one main account, and every link has exactly one entry in the history that lasts.
    /// </summary>
    private static async Task AssertSound(CharacterDatabase database)
    {
        await using var context = database.OpenContext();
        var links = await context.RMCLinkedAccounts.AsNoTracking().ToListAsync();
        var lasting = await context.RMCLinkedAccountLogs.AsNoTracking().Where(l => l.UnlinkedAt == null).ToListAsync();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(links.GroupBy(l => l.DiscordId).Select(g => g.Count(l => l.IsMain)), Is.All.EqualTo(1));
            Assert.That(lasting.Select(l => (l.PlayerId, l.DiscordId, l.WasMain)), Is.EquivalentTo(links.Select(l => (l.PlayerId, l.DiscordId, l.IsMain))));
        }
    }

    /// <summary>
    /// Starts all calls while the rows they need are locked, sees that all of them wait, and lets them go together.
    /// </summary>
    private static async Task<T[]> AtOnce<T>(CharacterDatabase database, params Func<Task<T>>[] calls)
    {
        await using var context = database.OpenContext();
        await using var transaction = await context.Database.BeginTransactionAsync();
        await context.RMCDiscordAccounts.ExecuteUpdateAsync(set => set.SetProperty(d => d.EraseRequestedAt, d => d.EraseRequestedAt));
        await context.Player.ExecuteUpdateAsync(set => set.SetProperty(p => p.ServerCurrency, p => p.ServerCurrency));

        var tasks = calls.Select(Task.Run).ToArray();
        await Task.Delay(500);
        Assert.That(tasks.Select(t => t.IsCompleted), Is.All.False, "A change did not wait for the other one.");
        await transaction.CommitAsync();
        return await Task.WhenAll(tasks);
    }

    #endregion

    [Test]
    [Description("Links of the version before become main accounts, get their date from the history and give no staff rights. The way back works too.")]
    public async Task OldLinksAreKept([ValueSource(nameof(Engines))] string engine)
    {
        const ulong third = 1444444444444444444;
        var first = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var second = first.AddDays(40);
        await using var database = await Create(engine);
        await database.Migrate(MigrationBefore);
        var plain = await AddPlayer(database, "Without history");
        var known = await AddPlayer(database, "With history");
        var gone = await AddPlayer(database, "No longer linked");
        var code = Guid.NewGuid();
        await using (var context = database.OpenContext())
        {
            foreach (var discord in new[] { Person, Other, third })
            {
                await context.Database.ExecuteSqlAsync($"INSERT INTO rmc_discord_accounts (rmc_discord_accounts_id) VALUES ({discord})");
            }

            await context.Database.ExecuteSqlAsync($"INSERT INTO rmc_linked_accounts (player_id, discord_id) VALUES ({plain.UserId}, {Person})");
            await context.Database.ExecuteSqlAsync($"INSERT INTO rmc_linked_accounts (player_id, discord_id) VALUES ({known.UserId}, {Other})");
            await context.Database.ExecuteSqlAsync($"""INSERT INTO rmc_linked_accounts_logs (player_id, discord_id, "at") VALUES ({known.UserId}, {Other}, {first})""");
            await context.Database.ExecuteSqlAsync($"""INSERT INTO rmc_linked_accounts_logs (player_id, discord_id, "at") VALUES ({known.UserId}, {Other}, {second})""");
            await context.Database.ExecuteSqlAsync($"""INSERT INTO rmc_linked_accounts_logs (player_id, discord_id, "at") VALUES ({gone.UserId}, {third}, {first})""");
            await context.Database.ExecuteSqlAsync($"INSERT INTO rmc_linking_codes (player_id, code, creation_time) VALUES ({gone.UserId}, {code}, {Now.UtcDateTime})");
        }

        var started = DateTimeOffset.UtcNow.AddMinutes(-1);
        var db = database.Open();
        Assert.That(await db.GetDiscordLinkAsync(plain, default), Is.EqualTo(new DiscordLinkInfo(plain, "Without history", Person, true, null, null, null, null)));
        Assert.That(await db.GetMainDiscordLinkAsync(Other, default),
            Is.EqualTo(new DiscordLinkInfo(known, "With history", Other, true, new DateTimeOffset(second), null, null, null)));
        Assert.That(await db.GetDiscordLinkAsync(gone, default), Is.Null);

        var made = (await db.GetDiscordLinkHistoryAsync(plain, default)).Single();
        var kept = await db.GetDiscordLinkHistoryAsync(known, default);
        var ended = (await db.GetDiscordLinkHistoryAsync(third, default)).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(made.LinkedAt, Is.InRange(started, DateTimeOffset.UtcNow.AddMinutes(1)));
            Assert.That((made.UnlinkedAt, made.WasMain), Is.EqualTo(((DateTimeOffset?) null, true)));
            Assert.That(kept.Select(l => (l.LinkedAt.UtcDateTime, l.UnlinkedAt?.UtcDateTime)), Is.EqualTo(new[] { (second, (DateTime?) null), (first, first) }));
            Assert.That((ended.Player, ended.UnlinkedAt?.UtcDateTime, ended.WasMain), Is.EqualTo((gone, (DateTime?) first, true)));
            Assert.That((made.EndIsKnown, kept[0].EndIsKnown, kept[1].EndIsKnown, ended.EndIsKnown), Is.EqualTo((true, true, false, false)));
        }

        await AssertSound(database);
        Assert.That((await db.GiveDiscordLinkRewardAsync(plain, 500, Now)), Is.EqualTo(DiscordLinkRewardStatus.Given));
        Assert.That((await db.RedeemLinkCodeAsync(third, code, CodeAge, Now)).Status, Is.EqualTo(RedeemLinkCodeStatus.Linked));

        // The date that stands in for the unknown end is no unlink by the player.
        var soon = new DateTimeOffset(first.AddDays(1));
        Assert.That((await db.UnlinkDiscordAsync(third, Month, soon)).Status, Is.EqualTo(UnlinkDiscordStatus.Unlinked));
        Assert.That((await db.GetDiscordLinkHistoryAsync(third, default)).Select(l => l.EndIsKnown), Is.EquivalentTo(new[] { true, false }));
        await Link(database, db, third, gone, soon);
        Assert.That((await db.UnlinkDiscordAsync(third, Month, soon)).Status, Is.EqualTo(UnlinkDiscordStatus.TooSoon));

        // The version before knows one link for each person: the additional one goes.
        var extra = await AddPlayer(database, "Additional");
        Assert.That(await db.AddDiscordLinkAsync(Person, extra, Staff, "same person", Now), Is.EqualTo(ChangeDiscordLinkStatus.Done));
        await database.Migrate(MigrationBefore);
        await using (var context = database.OpenContext())
        {
            var left = await context.Database.SqlQuery<Guid>($"""SELECT player_id AS "Value" FROM rmc_linked_accounts""").ToListAsync();
            Assert.That(left, Is.EquivalentTo(new[] { plain.UserId, known.UserId, gone.UserId }));
        }

        db = database.Open();
        Assert.That((await db.GetDiscordLinksAsync(Person, default)).Select(l => l.Player), Is.EqualTo(new[] { plain }));
        await AssertSound(database);
    }

    [Test]
    public async Task TheDatabaseRefusesTwoMainAccounts([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetDiscordLinksAsync(Person, default); // Waits for the tables.
        var one = await AddPlayer(database, "One");
        var two = await AddPlayer(database, "Two");
        await Link(database, db, Person, one);

        await using var context = database.OpenContext();
        context.RMCLinkedAccounts.Add(new RMCLinkedAccount { PlayerId = two.UserId, DiscordId = Person, IsMain = true });
        Assert.That(async () => await context.SaveChangesAsync(), Throws.InstanceOf<DbUpdateException>());
        context.ChangeTracker.Clear();
        context.RMCLinkedAccounts.Add(new RMCLinkedAccount { PlayerId = two.UserId, DiscordId = Person });
        Assert.That(async () => await context.SaveChangesAsync(), Throws.Nothing);
    }

    [Test]
    public async Task ACodeWorksOnceAndOnlyForAWhile([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetDiscordLinksAsync(Person, default);
        var player = await AddPlayer(database, "Player");
        var second = await AddPlayer(database, "Second");
        var bad = new RedeemLinkCodeResult(RedeemLinkCodeStatus.BadCode, null, null);

        Assert.That(await db.RedeemLinkCodeAsync(Person, Guid.NewGuid(), CodeAge, Now), Is.EqualTo(bad));
        var code = await AddCode(database, player);
        Assert.That(await db.RedeemLinkCodeAsync(Person, code, CodeAge, Now + CodeAge + TimeSpan.FromSeconds(1)), Is.EqualTo(bad));
        Assert.That(await db.GetDiscordLinkHistoryAsync(Person, default), Is.Empty);

        Assert.That(await db.RedeemLinkCodeAsync(Person, code, CodeAge, Now + CodeAge),
            Is.EqualTo(new RedeemLinkCodeResult(RedeemLinkCodeStatus.Linked, player, "Player")));
        Assert.That(await db.RedeemLinkCodeAsync(Person, code, CodeAge, Now + CodeAge), Is.EqualTo(bad));
        var link = new DiscordLinkInfo(player, "Player", Person, true, Now + CodeAge, null, null, null) { OwnerTold = false };
        Assert.That(await db.GetDiscordLinkAsync(player, default), Is.EqualTo(link));
        await db.SetDiscordLinkToldAsync(player, Other);
        Assert.That(await db.GetDiscordLinkAsync(player, default), Is.EqualTo(link));
        await db.SetDiscordLinkToldAsync(player, Person);
        Assert.That(await db.GetDiscordLinkAsync(player, default), Is.EqualTo(link with { OwnerTold = true }));

        code = await AddCode(database, player);
        Assert.That((await db.RedeemLinkCodeAsync(Person, code, CodeAge, Now)).Status, Is.EqualTo(RedeemLinkCodeStatus.AlreadyYours));
        Assert.That((await db.RedeemLinkCodeAsync(Other, code, CodeAge, Now)).Status, Is.EqualTo(RedeemLinkCodeStatus.AlreadyTaken));
        code = await AddCode(database, second);
        Assert.That((await db.RedeemLinkCodeAsync(Person, code, CodeAge, Now)).Status, Is.EqualTo(RedeemLinkCodeStatus.HasMainAccount));
        Assert.That((await db.RedeemLinkCodeAsync(Other, code, CodeAge, Now)).Status, Is.EqualTo(RedeemLinkCodeStatus.Linked));
        await AssertSound(database);
    }

    [Test]
    [Description("Staff add, change and remove links. There is always exactly one main account, and a new main account has no confirmed rights.")]
    public async Task StaffChangeLinks([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetDiscordLinksAsync(Person, default);
        var one = await AddPlayer(database, "One");
        var two = await AddPlayer(database, "Two");

        Assert.That(await db.AddDiscordLinkAsync(Person, new NetUserId(Guid.NewGuid()), Staff, "who", Now), Is.EqualTo(ChangeDiscordLinkStatus.UnknownPlayer));
        Assert.That(await db.AddDiscordLinkAsync(Person, one, Staff, "first", Now), Is.EqualTo(ChangeDiscordLinkStatus.DoneAsMain));
        Assert.That(await db.AddDiscordLinkAsync(Person, two, Staff, "brother", Now), Is.EqualTo(ChangeDiscordLinkStatus.Done));
        Assert.That(await db.AddDiscordLinkAsync(Person, two, Staff, "again", Now), Is.EqualTo(ChangeDiscordLinkStatus.NoChange));
        Assert.That(await db.GetLinkedDiscordsAsync(default), Is.EqualTo(new[] { Person }), "Each person once.");
        Assert.That(await db.AddDiscordLinkAsync(Other, two, Staff, "again", Now), Is.EqualTo(ChangeDiscordLinkStatus.AlreadyTaken));
        Assert.That((await db.GetDiscordLinkAsync(two, default))!.Reason, Is.EqualTo("brother"));
        await AssertSound(database);

        Assert.That(await db.ConfirmDiscordRightsAsync(one, Other, Now), Is.False);
        Assert.That(await db.ConfirmDiscordRightsAsync(one, Person, Now), Is.True);
        Assert.That(await db.ConfirmDiscordRightsAsync(two, Person, Now), Is.True);
        Assert.That((await db.GetMainDiscordLinkAsync(Person, default))!.RightsConfirmedAt, Is.EqualTo(Now));

        Assert.That(await db.SetMainDiscordLinkAsync(Other, two), Is.EqualTo(ChangeDiscordLinkStatus.NotLinked));
        Assert.That(await db.SetMainDiscordLinkAsync(Person, one), Is.EqualTo(ChangeDiscordLinkStatus.NoChange));
        Assert.That(await db.SetMainDiscordLinkAsync(Person, two), Is.EqualTo(ChangeDiscordLinkStatus.Done));
        var links = await db.GetDiscordLinksAsync(Person, default);
        Assert.That(links.Select(l => (l.Player, l.IsMain, l.RightsConfirmedAt)), Is.EqualTo(new[] { (two, true, (DateTimeOffset?) null), (one, false, null) }));
        await AssertSound(database);

        Assert.That(await db.RemoveDiscordLinkAsync(two, Staff, "wrong", Now), Is.EqualTo(ChangeDiscordLinkStatus.OtherLinksLeft));
        Assert.That(await db.RemoveDiscordLinkAsync(one, Staff, "wrong", Now), Is.EqualTo(ChangeDiscordLinkStatus.Done));
        Assert.That(await db.RemoveDiscordLinkAsync(one, Staff, "wrong", Now), Is.EqualTo(ChangeDiscordLinkStatus.NotLinked));
        await AssertSound(database);
        Assert.That(await db.RemoveDiscordLinkAsync(two, Staff, "all", Now), Is.EqualTo(ChangeDiscordLinkStatus.Done));
        Assert.That((await db.GetDiscordLinkHistoryAsync(one, default)).Single(),
            Is.EqualTo(new DiscordLinkHistory(one, "One", Person, Now, Staff, "first", Now, Staff, false) { UnlinkReason = "wrong" }));
        Assert.That((await db.GetDiscordLinkHistoryAsync(Person, default)).Select(l => (l.Player, l.WasMain)), Is.EquivalentTo(new[] { (one, false), (two, true) }));
    }

    [Test]
    [Description("A player ends all links at once, and again only after the wait. What staff ended does not count.")]
    public async Task UnlinkingHasAWait([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetDiscordLinksAsync(Person, default);
        var one = await AddPlayer(database, "One");
        var two = await AddPlayer(database, "Two");

        Assert.That((await db.UnlinkDiscordAsync(Person, Month, Now)).Status, Is.EqualTo(UnlinkDiscordStatus.NotLinked));
        await Link(database, db, Person, one);
        await db.RemoveDiscordLinkAsync(one, Staff, "mistake", Now);
        await Link(database, db, Person, one);
        await db.AddDiscordLinkAsync(Person, two, Staff, "brother", Now);

        var result = await db.UnlinkDiscordAsync(Person, Month, Now);
        Assert.That(result.Status, Is.EqualTo(UnlinkDiscordStatus.Unlinked));
        Assert.That(result.Ended.Select(l => l.Player), Is.EqualTo(new[] { one, two }));
        Assert.That(await db.GetLinkedDiscordsAsync(default), Is.Empty);
        Assert.That(await db.GetDiscordLinksAsync(Person, default), Is.Empty);
        await AssertSound(database);

        var later = Now + Month - TimeSpan.FromMinutes(1);
        await Link(database, db, Person, two, later);
        result = await db.UnlinkDiscordAsync(Person, Month, later);
        Assert.That((result.Status, result.AllowedAt), Is.EqualTo((UnlinkDiscordStatus.TooSoon, (DateTimeOffset?) (Now + Month))));
        Assert.That(await db.GetMainDiscordLinkAsync(Person, default), Is.Not.Null);
        Assert.That((await db.UnlinkDiscordAsync(Person, Month, Now + Month)).Status, Is.EqualTo(UnlinkDiscordStatus.Unlinked));
    }

    [Test]
    [Description("The owner of the main account ends all links from inside the game, at any time, and the person on Discord need not wait after it.")]
    public async Task TheOwnerEndsLinks([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetDiscordLinksAsync(Person, default);
        var one = await AddPlayer(database, "One");
        var two = await AddPlayer(database, "Two");
        await Link(database, db, Person, one);
        await db.AddDiscordLinkAsync(Person, two, Staff, "brother", Now);

        Assert.That(await db.EndDiscordLinksByOwnerAsync(two, "stolen", Now), Is.Empty, "It is not the main account.");
        Assert.That((await db.EndDiscordLinksByOwnerAsync(one, "stolen", Now)).Select(l => l.Player), Is.EqualTo(new[] { one, two }));
        Assert.That(await db.EndDiscordLinksByOwnerAsync(one, "stolen", Now), Is.Empty);
        Assert.That((await db.GetDiscordLinkHistoryAsync(Person, default)).Select(l => (l.UnlinkedAt, l.UnlinkedBy, l.UnlinkReason)),
            Is.All.EqualTo(((DateTimeOffset?) Now, (NetUserId?) one, (string?) "stolen")));
        await AssertSound(database);

        await Link(database, db, Person, one);
        Assert.That((await db.UnlinkDiscordAsync(Person, Month, Now)).Status, Is.EqualTo(UnlinkDiscordStatus.Unlinked));
    }

    [Test]
    [Description("Coins that are added and taken at the same moment as the reward all count.")]
    public async Task CoinsAtTheSameTime([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open(threads: true);
        await db.GetDiscordLinksAsync(Person, default);
        var player = await AddPlayer(database, "Player");
        Assert.That(await db.ModifyServerCurrency(player, 100), Is.EqualTo(100));
        Assert.That(await db.ModifyServerCurrency(new NetUserId(Guid.NewGuid()), 7), Is.EqualTo(7), "As before for an account that does not exist.");
        await Link(database, db, Person, player);

        var balances = await AtOnce<object>(database,
            async () => await db.GiveDiscordLinkRewardAsync(player, 500, Now),
            async () => await db.ModifyServerCurrency(player, 30),
            async () => await db.ModifyServerCurrency(player, -10));
        Assert.That(balances[0], Is.EqualTo(DiscordLinkRewardStatus.Given));
        Assert.That(await Coins(database, player), Is.EqualTo(620));
    }

    [Test]
    [Description("The coins come once for a game account and once for a Discord account, whatever is linked anew.")]
    public async Task TheRewardComesOnce([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetDiscordLinksAsync(Person, default);
        var one = await AddPlayer(database, "One");
        var two = await AddPlayer(database, "Two");
        await db.ModifyServerCurrency(one, 20);

        Assert.That(await db.GetDiscordLinkRewardAsync(one, default), Is.EqualTo(DiscordLinkRewardStatus.NotMain));
        await Link(database, db, Person, one);
        await db.AddDiscordLinkAsync(Person, two, Staff, "brother", Now);
        Assert.That(await db.GiveDiscordLinkRewardAsync(two, 500, Now), Is.EqualTo(DiscordLinkRewardStatus.NotMain));
        Assert.That(await db.GetDiscordLinkRewardAsync(one, default), Is.EqualTo(DiscordLinkRewardStatus.Open));
        Assert.That(await db.GiveDiscordLinkRewardAsync(one, 500, Now), Is.EqualTo(DiscordLinkRewardStatus.Given));
        Assert.That(await db.GiveDiscordLinkRewardAsync(one, 500, Now), Is.EqualTo(DiscordLinkRewardStatus.AlreadyHad));

        // The same person with another account, and the same account with another person.
        await db.SetMainDiscordLinkAsync(Person, two);
        Assert.That(await db.GiveDiscordLinkRewardAsync(two, 500, Now), Is.EqualTo(DiscordLinkRewardStatus.AlreadyHad));
        await db.UnlinkDiscordAsync(Person, Month, Now);
        await Link(database, db, Other, one);
        Assert.That(await db.GetDiscordLinkRewardAsync(one, default), Is.EqualTo(DiscordLinkRewardStatus.AlreadyHad));
        Assert.That(await db.GiveDiscordLinkRewardAsync(one, 500, Now), Is.EqualTo(DiscordLinkRewardStatus.AlreadyHad));
        Assert.That((await Coins(database, one), await Coins(database, two)), Is.EqualTo((520, 0)));
    }

    [Test]
    [Description("Changes for the same person at the same time come one after the other.")]
    public async Task ChangesAtTheSameTime([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open(threads: true);
        await db.GetDiscordLinksAsync(Person, default);
        var one = await AddPlayer(database, "One");
        var two = await AddPlayer(database, "Two");

        // One person with the codes of two accounts.
        var codeOne = await AddCode(database, one);
        var codeTwo = await AddCode(database, two);
        var redeemed = await AtOnce(database,
            () => db.RedeemLinkCodeAsync(Person, codeOne, CodeAge, Now),
            () => db.RedeemLinkCodeAsync(Person, codeTwo, CodeAge, Now));
        Assert.That(redeemed.Select(r => r.Status), Is.EquivalentTo(new[] { RedeemLinkCodeStatus.Linked, RedeemLinkCodeStatus.HasMainAccount }));
        await AssertSound(database);

        var main = (await db.GetMainDiscordLinkAsync(Person, default))!.Player;
        var free = main == one ? two : one;
        var given = await AtOnce(database,
            () => db.GiveDiscordLinkRewardAsync(main, 500, Now),
            () => db.GiveDiscordLinkRewardAsync(main, 500, Now));
        Assert.That(given, Is.EquivalentTo(new[] { DiscordLinkRewardStatus.Given, DiscordLinkRewardStatus.AlreadyHad }));
        Assert.That(await Coins(database, main), Is.EqualTo(500));

        // Two people with the same code.
        var code = await AddCode(database, free);
        redeemed = await AtOnce(database,
            () => db.RedeemLinkCodeAsync(Other, code, CodeAge, Now),
            () => db.RedeemLinkCodeAsync(Other + 1, code, CodeAge, Now));
        Assert.That(redeemed.Select(r => r.Status), Is.EquivalentTo(new[] { RedeemLinkCodeStatus.Linked, RedeemLinkCodeStatus.BadCode }));
        await db.RemoveDiscordLinkAsync(free, Staff, "again", Now);

        // Staff add an account while the person ends all links. Whoever is first, no link is left without a main account.
        await AtOnce<object>(database,
            async () => await db.UnlinkDiscordAsync(Person, Month, Now),
            async () => await db.AddDiscordLinkAsync(Person, free, Staff, "brother", Now));
        await AssertSound(database);
    }

    [Test]
    [Description("Removing the data takes links and history, but the reward does not come again. An active ban on an account, also a former one, delays it.")]
    public async Task ErasingWaitsForBans([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetDiscordLinksAsync(Person, default);
        var former = await AddPlayer(database, "Former");
        var player = await AddPlayer(database, "Player");
        var end = Now + TimeSpan.FromDays(3);

        Assert.That(await db.EraseDiscordDataAsync(Person, Now), Is.EqualTo(EraseDiscordStatus.NothingStored));
        await Link(database, db, Person, former);
        await db.RemoveDiscordLinkAsync(former, Staff, "other account", Now);
        await Link(database, db, Person, player);
        await db.GiveDiscordLinkRewardAsync(player, 500, Now);
        await Link(database, db, Other, former);
        await using (var context = database.OpenContext())
        {
            context.Ban.Add(new Ban
            {
                Type = BanType.Server,
                Reason = "test",
                BanTime = Now.UtcDateTime,
                ExpirationTime = end.UtcDateTime,
                Players = [new BanPlayer { UserId = former.UserId }],
            });
            await context.SaveChangesAsync();
        }

        Assert.That(await db.EraseDiscordDataAsync(Person, Now), Is.EqualTo(EraseDiscordStatus.AfterBan));
        Assert.That(await db.GetWaitingDiscordErasuresAsync(default), Is.EqualTo(new[] { Person }));
        Assert.That(await db.GetMainDiscordLinkAsync(Person, default), Is.Not.Null);

        Assert.That(await db.EraseDiscordDataAsync(Person, end), Is.EqualTo(EraseDiscordStatus.Erased));
        Assert.That(await db.GetWaitingDiscordErasuresAsync(default), Is.Empty);
        Assert.That(await db.GetDiscordLinkAsync(player, default), Is.Null);
        Assert.That(await db.GetDiscordLinkHistoryAsync(Person, default), Is.Empty);
        Assert.That(await db.GetMainDiscordLinkAsync(Other, default), Is.Not.Null, "The data of somebody else must stay.");
        await using (var context = database.OpenContext())
        {
            Assert.That((await context.LinkReward.SingleAsync()).DiscordId, Is.Null);
        }

        await Link(database, db, Person, player);
        Assert.That(await db.GiveDiscordLinkRewardAsync(player, 500, Now), Is.EqualTo(DiscordLinkRewardStatus.AlreadyHad));
        await AssertSound(database);
    }

    [Test]
    [Description("Role bans, bans that were lifted and bans that are over do not delay the removal of data. A ban without an end does.")]
    public async Task OnlyActiveServerBansDelayErasing([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetDiscordLinksAsync(Person, default);
        var player = await AddPlayer(database, "Player");
        await Link(database, db, Person, player);
        await AddBan(BanType.Role, null, false);
        await AddBan(BanType.Server, null, true);
        await AddBan(BanType.Server, Now, false);
        Assert.That(await db.EraseDiscordDataAsync(Person, Now), Is.EqualTo(EraseDiscordStatus.Erased));

        await Link(database, db, Person, player);
        await AddBan(BanType.Server, null, false);
        Assert.That(await db.EraseDiscordDataAsync(Person, Now), Is.EqualTo(EraseDiscordStatus.AfterBan));
        return;

        async Task AddBan(BanType type, DateTimeOffset? end, bool lifted)
        {
            await using var context = database.OpenContext();
            context.Ban.Add(new Ban
            {
                Type = type,
                Reason = "test",
                BanTime = Now.UtcDateTime,
                ExpirationTime = end?.UtcDateTime,
                Players = [new BanPlayer { UserId = player.UserId }],
                Unban = lifted ? new Unban { UnbanTime = Now.UtcDateTime } : null,
            });
            await context.SaveChangesAsync();
        }
    }

    [Test]
    public async Task RolesAndMessagesAreRemembered([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.SetDiscordRoleAsync(Guild, "linked", 5);
        await db.SetDiscordRoleAsync(Guild, "linked", ulong.MaxValue / 2);
        await db.SetDiscordRoleAsync(Guild, "lobby", 7);
        await db.SetDiscordRoleAsync(Guild + 1, "linked", 8);
        await db.SetDiscordRoleAsync(Guild, "lobby", null);
        Assert.That(await db.GetDiscordRolesAsync(Guild, default), Is.EqualTo(new Dictionary<string, ulong> { ["linked"] = ulong.MaxValue / 2 }));

        var later = Now + TimeSpan.FromHours(1);
        var panel = new DiscordMessageInfo(Guild, "panel", "link") { Channel = 1, Message = 2 };
        var help = new DiscordMessageInfo(Guild, "ahelp", "player") { Channel = 3, Thread = 4, Round = 9, Pinged = true, LastHandled = 6 };
        await db.SaveDiscordMessageAsync(panel, Now);
        await db.SaveDiscordMessageAsync(help, Now);
        await db.SaveDiscordMessageAsync(help with { Key = "second", Thread = 5 }, Now);
        Assert.That(await db.GetDiscordMessageAsync(Guild, "panel", "link", default), Is.EqualTo(panel with { CreatedAt = Now, UpdatedAt = Now }));
        Assert.That(await db.GetDiscordMessageAsync(Guild + 1, "panel", "link", default), Is.Null);
        Assert.That(await db.GetDiscordMessageByThreadAsync(Guild, 4, default), Is.EqualTo(help with { CreatedAt = Now, UpdatedAt = Now }));
        Assert.That((await db.GetOpenDiscordMessagesAsync(Guild, "ahelp", default)).Select(m => m.Key), Is.EqualTo(new[] { "player", "second" }));

        await db.SaveDiscordMessageAsync(help with { State = DiscordMessageState.Closed, LastHandled = null }, later);
        Assert.That(await db.GetDiscordMessageByThreadAsync(Guild, 4, default),
            Is.EqualTo(help with { State = DiscordMessageState.Closed, LastHandled = null, CreatedAt = Now, UpdatedAt = later }));
        Assert.That((await db.GetOpenDiscordMessagesAsync(Guild, "ahelp", default)).Select(m => m.Key), Is.EqualTo(new[] { "second" }));
    }
}
