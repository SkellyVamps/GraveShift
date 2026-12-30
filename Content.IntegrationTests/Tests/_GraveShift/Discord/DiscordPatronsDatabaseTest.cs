// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Net;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._GraveShift.Body;
using Content.Server.Database;
using Content.Shared.Humanoid.Markings;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// Patron levels from Discord in the database: what the update does to old rows, and that a level given by hand always wins.
/// </summary>
[TestOf(typeof(ServerDbBase))]
[Parallelizable(ParallelScope.Self)] // One after the other, so that they share a server.
[Description("Runs on SQLite, and also on PostgreSQL if " + CharacterDatabase.PostgresVariable + " holds a connection string. Without it nothing here covers PostgreSQL.")]
public sealed class DiscordPatronsDatabaseTest : GameTest
{
    private const string MigrationBefore = "GraveShiftDiscordActions";
    private const ulong Person = 1111111111111111111;
    private const int Low = 5;
    private const int High = 1;

    // Not a whole second, because the time has to come back from both engines as it was stored.
    private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 7, 10, 21, 0, 0, TimeSpan.Zero).AddTicks(1234560);

    private static IEnumerable<string> Engines => CharacterDatabase.Engines;

    [SidedDependency(Side.Server)] private readonly MarkingManager _markings = default!;
    [SidedDependency(Side.Server)] private readonly IConfigurationManager _cfg = default!;
    [SidedDependency(Side.Server)] private readonly ILogManager _log = default!;

    private Task<CharacterDatabase> Create(string engine) => CharacterDatabase.Create(engine, _cfg, _log, _markings);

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

    private static async Task AddTiers(CharacterDatabase database)
    {
        await using var context = database.OpenContext();
        context.RMCPatronTiers.Add(new RMCPatronTier { Id = Low, Name = "Low", DiscordRole = 5 });
        context.RMCPatronTiers.Add(new RMCPatronTier { Id = High, Name = "High", DiscordRole = 1 });
        await context.SaveChangesAsync();
    }

    [Test]
    [Description("Levels from before the update count as given by hand and go on. The way back works too.")]
    public async Task Migration([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        await database.Migrate(MigrationBefore);
        var player = await AddPlayer(database, "Patron");
        await AddTiers(database);
        await using (var context = database.OpenContext())
        {
            // The model has columns that are not there yet.
            var id = player.UserId;
            await context.Database.ExecuteSqlAsync(
                $"INSERT INTO rmc_patrons (player_id, tier_id, ghost_hat) VALUES ({id}, {High}, 'hat')");
        }

        var db = database.Open();
        Assert.That(await db.GetDiscordPatronAsync(player, default), Is.EqualTo(new DiscordPatronRow(player, false, new DiscordPatronState(High))));
        Assert.That((await db.GetPatron(player, default))?.GhostHat, Is.EqualTo("hat"));

        await database.Migrate(MigrationBefore);
        db = database.Open();
        Assert.That((await db.GetPatron(player, default))?.TierId, Is.EqualTo(High));
    }

    [Test]
    [Description("The bot only changes what it has read. A level that was given by hand is out of its reach.")]
    public async Task Saving([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetDiscordPatronsAsync(default); // Waits for the tables.
        var player = await AddPlayer(database, "Patron");
        await AddTiers(database);

        var first = new DiscordPatronState(High);
        Assert.That(await db.SaveDiscordPatronAsync(player, first, new DiscordPatronState(Low)), Is.False, "There is no row yet.");
        Assert.That(await db.SaveDiscordPatronAsync(player, null, first));
        Assert.That(await db.SaveDiscordPatronAsync(player, null, first), Is.False);
        await db.SetOocIcon(player, "icon");

        var lost = first with { RoleLostAt = Now };
        Assert.That(await db.SaveDiscordPatronAsync(player, first, lost));
        Assert.That(await db.SaveDiscordPatronAsync(player, first, lost), Is.False, "It is not like that any more.");
        Assert.That((await db.GetDiscordPatronAsync(player, default))?.State, Is.EqualTo(lost));
        Assert.That((await db.GetPatron(player, default))?.TierId, Is.EqualTo(High), "The perks go on for some days.");

        var ended = lost with { EndedAt = Now.AddDays(7) };
        Assert.That(await db.SaveDiscordPatronAsync(player, lost, ended));
        Assert.That(await db.SaveDiscordPatronAsync(player, ended, new DiscordPatronState(Low)));
        Assert.That((await db.GetPatron(player, default))?.OocIcon, Is.EqualTo("icon"), "What they chose is still there.");

        Assert.That(await db.SaveDiscordPatronAsync(player, new DiscordPatronState(Low), ended));
        Assert.That(await db.SetPatron(player, Low));
        var row = new DiscordPatronRow(player, false, new DiscordPatronState(Low));
        Assert.That(await db.GetDiscordPatronsAsync(default), Is.EqualTo(new[] { row }));
        Assert.That(await db.SaveDiscordPatronAsync(player, row.State, first), Is.False);

        Assert.ThrowsAsync<DbUpdateException>(() => db.SaveDiscordPatronAsync(new NetUserId(Guid.NewGuid()), null, first), "Never on this server.");
    }

    [Test]
    [Description("Perks that have ended show nowhere in the game.")]
    public async Task Ended([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetDiscordPatronsAsync(default);
        await AddTiers(database);
        var here = await AddPlayer(database, "Here");
        var gone = await AddPlayer(database, "Gone");
        foreach (var player in new[] { here, gone })
        {
            await db.SaveDiscordPatronAsync(player, null, new DiscordPatronState(High));
            await db.SetLobbyMessage(player, "message");
            await db.SetNTShoutout(player, "shoutout");
        }

        await db.SaveDiscordPatronAsync(gone, new DiscordPatronState(High), new DiscordPatronState(High, Now, Now));
        Assert.That(await db.GetPatron(gone, default), Is.Null);
        Assert.That((await db.GetAllPatrons()).Select(p => p.PlayerId), Is.EqualTo(new[] { here.UserId }));
        Assert.That(await db.GetLobbyMessages(), Is.EqualTo(new[] { ("message", "Here", High) }));
        Assert.That(await db.GetShoutouts(), Is.EqualTo(new[] { ("shoutout", High) }));
        Assert.That(await db.GetDiscordPatronsAsync(default), Has.Count.EqualTo(2));
    }

    [Test]
    [Description("Removing somebody's data takes the levels that the bot gave their accounts, former ones too. Those given by hand and those of others stay.")]
    public async Task Erasing([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetDiscordPatronsAsync(default);
        await AddTiers(database);
        var main = await AddPlayer(database, "Main");
        var former = await AddPlayer(database, "Former");
        var byHand = await AddPlayer(database, "By hand");
        var moved = await AddPlayer(database, "Moved");
        var other = await AddPlayer(database, "Other");
        foreach (var player in new[] { main, former, byHand, moved })
        {
            await db.AddDiscordLinkAsync(Person, player, main, "test", Now);
        }

        foreach (var player in new[] { former, moved })
        {
            await db.RemoveDiscordLinkAsync(player, main, "test", Now);
        }

        await db.AddDiscordLinkAsync(Person + 1, moved, main, "test", Now);
        foreach (var player in new[] { main, former, moved, other })
        {
            Assert.That(await db.SaveDiscordPatronAsync(player, null, new DiscordPatronState(High)));
            await db.SetLobbyMessage(player, "message");
            await db.SetNTShoutout(player, "shoutout");
        }

        await db.SaveDiscordPatronAsync(former, new DiscordPatronState(High), new DiscordPatronState(High, Now, Now));
        await db.SetPatron(byHand, Low);

        Assert.That(await db.EraseDiscordDataAsync(Person, Now), Is.EqualTo(EraseDiscordStatus.Erased));
        Assert.That((await db.GetDiscordPatronsAsync(default)).Select(row => row.Player), Is.EquivalentTo(new[] { byHand, moved, other }));
        await using var context = database.OpenContext();
        Assert.That(await context.RMCPatronLobbyMessages.CountAsync(), Is.EqualTo(2));
        Assert.That(await context.RMCPatronRoundEndNTShoutouts.CountAsync(), Is.EqualTo(2));
    }

    [Test]
    [Description("Only main accounts, each under the number of its person on Discord.")]
    public async Task MainAccounts([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        Assert.That(await db.GetMainDiscordAccountsAsync(default), Is.Empty);
        var main = await AddPlayer(database, "Main");
        var second = await AddPlayer(database, "Second");
        await db.AddDiscordLinkAsync(Person, main, main, "test", Now);
        await db.AddDiscordLinkAsync(Person, second, main, "test", Now);
        Assert.That(await db.GetMainDiscordAccountsAsync(default), Is.EqualTo(new Dictionary<ulong, NetUserId> { [Person] = main }));
    }
}
