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
/// What the database keeps for the roles for standing and for private messages of the Discord bot, and what a round has moved.
/// </summary>
[TestOf(typeof(ServerDbBase))]
[Parallelizable(ParallelScope.Self)] // One after the other, so that they share a server.
[Description("Runs on SQLite, and also on PostgreSQL if " + CharacterDatabase.PostgresVariable + " holds a connection string. Without it nothing here covers PostgreSQL.")]
public sealed class DiscordStandingDatabaseTest : GameTest
{
    private const string MigrationBefore = "GraveShiftDiscordAhelp";
    private const string First = IServerDbManager.FirstDiscordRoles;

    // Larger than SQLite would keep in 32 bits.
    private const ulong Person = 1111111111111111111;
    private const ulong Other = 1222222222222222222;

    private static readonly DateTimeOffset Now = new(2026, 7, 10, 21, 0, 0, TimeSpan.Zero);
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

    private static async Task Link(ServerDbBase db, ulong discord, NetUserId player)
    {
        var status = await db.AddDiscordLinkAsync(discord, player, Staff, "test", Now);
        Assert.That(status, Is.AnyOf(ChangeDiscordLinkStatus.Done, ChangeDiscordLinkStatus.DoneAsMain));
    }

    private static async Task<int> AddBan(
        CharacterDatabase database,
        NetUserId player,
        DateTimeOffset? end,
        DateTimeOffset? lifted = null,
        BanType type = BanType.Server,
        bool hidden = false)
    {
        await using var context = database.OpenContext();
        var ban = new Ban
        {
            Type = type,
            Reason = "test",
            BanTime = Now.AddDays(-5).UtcDateTime,
            ExpirationTime = end?.UtcDateTime,
            Hidden = hidden,
            Players = [new BanPlayer { UserId = player.UserId }],
            Unban = lifted is { } time ? new Unban { UnbanTime = time.UtcDateTime } : null,
        };
        context.Ban.Add(ban);
        await context.SaveChangesAsync();
        return ban.Id;
    }

    private static async Task Lift(CharacterDatabase database, int ban, DateTimeOffset when)
    {
        await using var context = database.OpenContext();
        context.Unban.Add(new Unban { BanId = ban, UnbanTime = when.UtcDateTime });
        await context.SaveChangesAsync();
    }

    #endregion

    [Test]
    [Description("The update leaves what is there alone, and the way back works too.")]
    public async Task Migration([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        await database.Migrate(MigrationBefore);
        var player = await AddPlayer(database, "Player");
        await using (var context = database.OpenContext())
        {
            context.RMCDiscordAccounts.Add(new RMCDiscordAccount { Id = Person });
            context.RMCLinkedAccounts.Add(new RMCLinkedAccount { DiscordId = Person, PlayerId = player.UserId, IsMain = true });
            await context.SaveChangesAsync();
        }

        var db = database.Open();
        Assert.That(await db.GetDiscordNoticesAsync(Person, default), Is.EqualTo(DiscordNotices.None), "Nobody gets messages before they ask for them.");
        Assert.That(await db.GetDiscordRolePostsAsync(player, default), Is.Empty);
        Assert.That(await db.SetDiscordNoticesAsync(Person, true, true, Now), Is.Not.Null);
        Assert.That(await db.AddDiscordRolePostsAsync(player, [First], Now), Has.Count.EqualTo(1));

        await database.Migrate(MigrationBefore);
        Assert.That(await db.GetMainDiscordLinkAsync(Person, default), Is.Not.Null);

        db = database.Open();
        Assert.That(await db.GetDiscordNoticesAsync(Person, default), Is.EqualTo(DiscordNotices.None));
        Assert.That(await db.GetDiscordRolePostsAsync(player, default), Is.Empty);
    }

    [Test]
    [Description("Private messages need a link and are offered once. The end of the last link switches them off.")]
    public async Task Notices([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetDiscordLinksAsync(Person, default); // Waits for the tables.
        var main = await AddPlayer(database, "Main");
        var second = await AddPlayer(database, "Second");

        Assert.That(await db.SetDiscordNoticesAsync(Person, true, true, Now), Is.Null, "There is no link.");
        Assert.That(await db.OfferDiscordNoticesAsync(Person, Now), Is.False);

        await Link(db, Person, main);
        Assert.That(await db.OfferDiscordNoticesAsync(Person, Now), Is.True);
        Assert.That(await db.OfferDiscordNoticesAsync(Person, Now.AddDays(1)), Is.False);
        Assert.That(await db.GetDiscordNoticesAsync(Person, default), Is.EqualTo(new DiscordNotices(false, false, Now)));
        Assert.That(await db.GetDiscordStandingListenersAsync(default), Is.Empty);

        Assert.That(await db.SetDiscordNoticesAsync(Person, true, null, Now), Is.EqualTo(new DiscordNotices(true, false, Now)));
        Assert.That(await db.SetDiscordNoticesAsync(Person, null, true, Now), Is.EqualTo(new DiscordNotices(true, true, Now)));
        await Link(db, Person, second);
        await Link(db, Other, await AddPlayer(database, "Somebody else"));
        Assert.That((await db.GetDiscordStandingListenersAsync(default)).Select(l => (l.Discord, l.Player)), Is.EqualTo(new[] { (Person, main), (Person, second) }));

        await db.RemoveDiscordLinkAsync(second, Staff, "test", Now);
        Assert.That((await db.GetDiscordNoticesAsync(Person, default)).Standing, "One link is left.");
        Assert.That((await db.UnlinkDiscordAsync(Person, TimeSpan.Zero, Now)).Status, Is.EqualTo(UnlinkDiscordStatus.Unlinked));
        Assert.That(await db.GetDiscordNoticesAsync(Person, default), Is.EqualTo(new DiscordNotices(false, false, Now)));

        await Link(db, Person, main);
        Assert.That(await db.GetDiscordNoticesAsync(Person, default), Is.EqualTo(new DiscordNotices(false, false, Now)), "A new link switches nothing on.");
        await db.SetDiscordNoticesAsync(Person, true, true, Now);
        Assert.That(await db.EndDiscordLinksByOwnerAsync(main, "test", Now), Has.Count.EqualTo(1));
        Assert.That((await db.GetDiscordNoticesAsync(Person, default)).BanEnd, Is.False);
    }

    [Test]
    [Description("A role is news once. After a new link or another main account, what somebody has by then is no news.")]
    public async Task RolePosts([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetDiscordLinksAsync(Person, default);
        var main = await AddPlayer(database, "Main");
        var second = await AddPlayer(database, "Second");
        var other = await AddPlayer(database, "Other");
        await Link(db, Person, main);
        await Link(db, Person, second);
        await Link(db, Other, other);

        Assert.That(await db.AddDiscordRolePostsAsync(new NetUserId(Guid.NewGuid()), ["a"], Now), Is.Empty, "Nobody knows this account.");
        Assert.That(await db.AddDiscordRolePostsAsync(main, [First, "a", "a"], Now), Is.EquivalentTo(new[] { First, "a" }));
        Assert.That(await db.AddDiscordRolePostsAsync(main, ["a", "b"], Now), Is.EqualTo(new[] { "b" }));
        await db.AddDiscordRolePostsAsync(second, [First], Now);
        await db.AddDiscordRolePostsAsync(other, [First, "a"], Now);
        Assert.That(await db.GetDiscordRolePostsAsync(main, default), Is.EquivalentTo(new[] { First, "a", "b" }));

        Assert.That(await db.SetMainDiscordLinkAsync(Person, second), Is.EqualTo(ChangeDiscordLinkStatus.Done));
        Assert.That(await db.GetDiscordRolePostsAsync(main, default), Is.EquivalentTo(new[] { "a", "b" }));
        Assert.That(await db.GetDiscordRolePostsAsync(second, default), Is.Empty);

        await db.AddDiscordRolePostsAsync(main, [First], Now);
        await db.AddDiscordRolePostsAsync(second, [First, "c"], Now);
        await db.RemoveDiscordLinkAsync(main, Staff, "test", Now);
        Assert.That(await db.GetDiscordRolePostsAsync(main, default), Is.EquivalentTo(new[] { "a", "b" }));
        Assert.That(await db.GetDiscordRolePostsAsync(second, default), Is.EquivalentTo(new[] { First, "c" }), "Its link lasts.");
        await db.UnlinkDiscordAsync(Person, TimeSpan.Zero, Now);
        Assert.That(await db.GetDiscordRolePostsAsync(second, default), Is.EqualTo(new[] { "c" }));
        Assert.That(await db.GetDiscordRolePostsAsync(other, default), Is.EquivalentTo(new[] { First, "a" }), "Nobody touched the other person.");
    }

    [Test]
    [Description("Removing somebody's data takes their settings and noted roles, also those of accounts that were linked once.")]
    public async Task Erasing([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetDiscordLinksAsync(Person, default);
        var former = await AddPlayer(database, "Former");
        var player = await AddPlayer(database, "Player");
        var other = await AddPlayer(database, "Other");
        await Link(db, Person, former);
        await db.AddDiscordRolePostsAsync(former, ["a"], Now);
        await db.RemoveDiscordLinkAsync(former, Staff, "test", Now);
        await Link(db, Person, player);
        await db.AddDiscordRolePostsAsync(player, [First, "a"], Now);
        await db.SetDiscordNoticesAsync(Person, true, true, Now);
        await Link(db, Other, other);
        await db.AddDiscordRolePostsAsync(other, ["a"], Now);
        await db.SetDiscordNoticesAsync(Other, true, true, Now);

        Assert.That(await db.EraseDiscordDataAsync(Person, Now), Is.EqualTo(EraseDiscordStatus.Erased));
        await using (var context = database.OpenContext())
        {
            Assert.That(await context.DiscordSettings.Select(s => s.DiscordId).ToListAsync(), Is.EqualTo(new[] { Other }));
            Assert.That(await context.DiscordRolePost.Select(p => p.PlayerId).ToListAsync(), Is.EqualTo(new[] { other.UserId }));

            // As the game's own command for erasing a player does.
            await context.Player.Where(p => p.UserId == other.UserId).ExecuteDeleteAsync();
            Assert.That(await context.DiscordRolePost.AnyAsync(), Is.False);
        }
    }

    [Test]
    [Description("The end of a ban is told once, and only if the person asked before and can play again.")]
    public async Task EndedBans([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetDiscordLinksAsync(Person, default);
        var player = await AddPlayer(database, "Player");
        var second = await AddPlayer(database, "Second");
        var silent = await AddPlayer(database, "Silent");
        await Link(db, Person, player);
        await Link(db, Person, second);
        await Link(db, Other, silent);

        Task<List<EndedDiscordBan>> Take(double minutes) => TakeEndedBans(db, Now.AddMinutes(minutes));

        // Before anybody asked, and exactly when they did.
        await AddBan(database, player, Now.AddMinutes(-1));
        await AddBan(database, player, Now);
        await AddBan(database, silent, Now.AddMinutes(1));
        await db.SetDiscordNoticesAsync(Person, null, true, Now);
        await db.SetDiscordNoticesAsync(Other, true, null, Now);
        Assert.That(await Take(0), Is.Empty);
        Assert.That(await Take(2), Is.Empty);
        Assert.That(await db.FindEndedDiscordBansAsync(Now.AddMinutes(2)), Is.Empty);

        var expired = await AddBan(database, player, Now.AddMinutes(3));
        Assert.That(await Take(2.5), Is.Empty);
        Assert.That(await Take(5), Is.EqualTo(new[] { new EndedDiscordBan(Person, player, "Player", expired, Now.AddMinutes(3), false) }));
        Assert.That(await Take(5), Is.Empty);
        Assert.That(await Take(6), Is.Empty);

        // Lifted early, on the other account. It would have ended by itself later.
        var lifted = await AddBan(database, second, Now.AddMinutes(12), Now.AddMinutes(8));
        Assert.That(await Take(10), Is.EqualTo(new[] { new EndedDiscordBan(Person, second, "Second", lifted, Now.AddMinutes(8), true) }));
        Assert.That(await Take(15), Is.Empty, "It had ended before.");

        // Role bans and hidden bans are no news.
        await AddBan(database, player, Now.AddMinutes(16), type: BanType.Role);
        await AddBan(database, player, Now.AddMinutes(16), hidden: true);
        Assert.That(await Take(20), Is.Empty);

        // With another ban they still can't play. The end of that one is news.
        await AddBan(database, player, Now.AddMinutes(21));
        var forever = await AddBan(database, second, null);
        Assert.That(await Take(25), Is.Empty);
        await Lift(database, forever, Now.AddMinutes(26));
        Assert.That((await Take(30)).Select(b => b.Ban), Is.EqualTo(new[] { forever }));

        // Switched off and on again: what ended in between is old.
        await db.SetDiscordNoticesAsync(Person, null, false, Now.AddMinutes(30));
        await AddBan(database, player, Now.AddMinutes(31));
        Assert.That(await Take(32), Is.Empty);
        await db.SetDiscordNoticesAsync(Person, null, true, Now.AddMinutes(33));
        await db.SetDiscordNoticesAsync(Person, null, true, Now.AddMinutes(36));
        await AddBan(database, player, Now.AddMinutes(34));
        Assert.That(await Take(40), Has.Count.EqualTo(1), "Switching on twice skips nothing.");
    }

    /// <summary>
    /// Looks for ended bans as the bot does.
    /// </summary>
    private static async Task<List<EndedDiscordBan>> TakeEndedBans(ServerDbBase db, DateTimeOffset now)
    {
        var ended = new List<EndedDiscordBan>();
        foreach (var discord in await db.FindEndedDiscordBansAsync(now))
        {
            ended.AddRange(await db.TakeEndedDiscordBansAsync(discord, now));
        }

        return ended;
    }

    [Test]
    [Description("Only whoever has an ended ban is found. For the others the look counts, so a ban from before it is no news later.")]
    public async Task FindsOnlyWhomItConcerns([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetDiscordLinksAsync(Person, default);
        var player = await AddPlayer(database, "Player");
        var other = await AddPlayer(database, "Other");
        await Link(db, Person, player);
        await Link(db, Other, other);
        await db.SetDiscordNoticesAsync(Person, null, true, Now);
        await db.SetDiscordNoticesAsync(Other, null, true, Now);
        var ban = await AddBan(database, player, Now.AddMinutes(1));

        Assert.That(await db.FindEndedDiscordBansAsync(Now.AddMinutes(5)), Is.EqualTo(new[] { Person }));

        // Nobody has taken it yet, for example because the server stopped in between.
        await AddBan(database, other, Now.AddMinutes(2));
        Assert.That(await db.FindEndedDiscordBansAsync(Now.AddMinutes(6)), Is.EqualTo(new[] { Person }));
        Assert.That((await db.TakeEndedDiscordBansAsync(Person, Now.AddMinutes(6))).Select(b => b.Ban), Is.EqualTo(new[] { ban }));
        Assert.That(await db.TakeEndedDiscordBansAsync(Person, Now.AddMinutes(6)), Is.Empty);
        Assert.That(await db.TakeEndedDiscordBansAsync(Other, Now.AddMinutes(6)), Is.Empty);
    }

    [Test]
    [Description("Two servers with one database, or two clicks, don't do the same thing twice.")]
    public async Task AtTheSameTime([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open(threads: true);
        await db.GetDiscordLinksAsync(Person, default);
        var player = await AddPlayer(database, "Player");
        await Link(db, Person, player);
        await db.SetDiscordNoticesAsync(Person, true, true, Now);
        await AddBan(database, player, Now.AddMinutes(1));

        var offers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => db.OfferDiscordNoticesAsync(Person, Now))));
        var posts = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => db.AddDiscordRolePostsAsync(player, ["a", "b"], Now))));
        var bans = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => TakeEndedBans(db, Now.AddMinutes(5)))));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(offers.Count(o => o), Is.EqualTo(1));
            Assert.That(posts.Sum(p => p.Count), Is.EqualTo(2));
            Assert.That(bans.Sum(b => b.Count), Is.EqualTo(1));
        }
    }

    [Test]
    [Description("What a round moved is added up for each account and department, without what was undone or overturned.")]
    public async Task RoundSums([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetDiscordLinksAsync(Person, default);
        var player = await AddPlayer(database, "Player");
        var other = await AddPlayer(database, "Other");

        await using (var context = database.OpenContext())
        {
            void Add(NetUserId user, string department, int applied, int round = 7, int status = 0)
            {
                context.StandingChange.Add(new StandingChange
                {
                    ReceiverUserId = user.UserId,
                    Department = department,
                    Amount = applied,
                    Applied = applied,
                    Status = status,
                    RoundId = round,
                    Reason = "test",
                    IssuedAt = Now.UtcDateTime,
                });
            }

            Add(player, "Engineering", 3);
            Add(player, "Engineering", -1);
            Add(player, "Medical", -2);
            Add(player, "Engineering", 50, round: 6);
            Add(player, "Cargo", 4, status: 1);
            Add(player, "Cargo", 4, status: 2);
            Add(other, "Medical", 2);
            Add(other, "Medical", -2);
            await context.SaveChangesAsync();
        }

        Assert.That(await db.GetStandingRoundSumsAsync(7), Is.EquivalentTo(new[]
        {
            (player.UserId, "Engineering", 2),
            (player.UserId, "Medical", -2),
        }));
        Assert.That(await db.GetStandingRoundSumsAsync(8), Is.Empty);
    }

    [Test]
    [Description("The history for the standing that is shown to others: no later rounds, nothing that was taken back, and no round in which something still has to be.")]
    public async Task SettledChanges([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetDiscordLinksAsync(Person, default);
        var player = await AddPlayer(database, "Player");
        var other = await AddPlayer(database, "Other");
        await using (var context = database.OpenContext())
        {
            void Add(NetUserId user, int amount, int round, int status = 0, bool antag = false, bool author = false, int? set = null)
            {
                context.StandingChange.Add(new StandingChange
                {
                    ReceiverUserId = user.UserId,
                    Department = "Engineering",
                    Amount = amount,
                    SetValue = set,
                    Status = status,
                    Antag = antag,
                    AuthorAntag = author,
                    RoundId = round,
                    Reason = "test",
                    IssuedAt = Now.UtcDateTime,
                });
                context.SaveChanges();
            }

            Add(player, 1, 0);
            Add(player, 0, 4, set: 50);
            Add(player, 2, 4, status: 1);

            // The mark of a change that was taken back stays, and means nothing any more.
            Add(player, 3, 4, status: 2, antag: true);

            // In these rounds something of somebody else is still owed.
            Add(player, 4, 5);
            Add(other, 5, 5, antag: true);
            Add(player, 6, 6);
            Add(other, -6, 6, author: true);

            Add(player, 7, 7);
            Add(player, 8, 8);
        }

        Assert.That(await db.GetSettledStandingChangesAsync(player, 7, default), Is.EqualTo(new (string, int, int?)[]
        {
            ("Engineering", 1, null),
            ("Engineering", 0, 50),
            ("Engineering", 7, null),
        }));
        Assert.That(await db.GetSettledStandingChangesAsync(player, 3, default), Has.Count.EqualTo(1));
        Assert.That(await db.GetSettledStandingChangesAsync(other, 8, default), Is.Empty);
    }
}
