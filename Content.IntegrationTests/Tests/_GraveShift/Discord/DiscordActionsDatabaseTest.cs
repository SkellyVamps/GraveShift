// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Collections.Immutable;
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
/// The actions of staff from Discord in the database: the limits per person and hour, and whom a ban of a computer would hit.
/// </summary>
[TestOf(typeof(ServerDbBase))]
[Parallelizable(ParallelScope.Self)] // One after the other, so that they share a server.
[Description("Runs on SQLite, and also on PostgreSQL if " + CharacterDatabase.PostgresVariable + " holds a connection string. Without it nothing here covers PostgreSQL.")]
public sealed class DiscordActionsDatabaseTest : GameTest
{
    private const string MigrationBefore = "GraveShiftDiscordStanding";
    private const ulong Person = 1111111111111111111;

    private static readonly DateTimeOffset Now = new(2026, 7, 10, 21, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);
    private static readonly DiscordActionKind[] Harm = [DiscordActionKind.Ban, DiscordActionKind.RoleBan, DiscordActionKind.Kick];
    private static readonly DiscordActionKind[] Lift = [DiscordActionKind.Unban];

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

    private static async Task<List<DiscordAction>> Rows(CharacterDatabase database)
    {
        await using var context = database.OpenContext();
        return await context.DiscordAction.AsNoTracking().OrderBy(a => a.Id).ToListAsync();
    }

    [Test]
    [Description("The update leaves what is there alone, and the way back works too.")]
    public async Task Migration([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        await database.Migrate(MigrationBefore);
        var staff = await AddPlayer(database, "Staff");
        await using (var context = database.OpenContext())
        {
            context.RMCDiscordAccounts.Add(new RMCDiscordAccount { Id = Person });
            context.RMCLinkedAccounts.Add(new RMCLinkedAccount { DiscordId = Person, PlayerId = staff.UserId, IsMain = true });
            await context.SaveChangesAsync();
        }

        var db = database.Open();
        Assert.That((await db.TakeDiscordActionAsync(staff, DiscordActionKind.Ban, staff, Harm, 5, Hour, Now)).Id, Is.Not.Null);

        await database.Migrate(MigrationBefore);
        db = database.Open();
        Assert.That((await db.GetMainDiscordLinkAsync(Person, default))?.Player, Is.EqualTo(staff));
        Assert.That(await Rows(database), Is.Empty);
    }

    [Test]
    [Description("The limit counts one staff account, the kinds that share it and the last hour. What did not happen does not count.")]
    public async Task Limit([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetDiscordLinksAsync(Person, default); // Waits for the tables.
        var staff = await AddPlayer(database, "Staff");
        var other = await AddPlayer(database, "Other");
        var target = new NetUserId(Guid.NewGuid());

        Task<DiscordActionTicket> Take(NetUserId who, DiscordActionKind kind, DateTimeOffset now, int limit = 2)
        {
            return db.TakeDiscordActionAsync(who, kind, target, kind == DiscordActionKind.Unban ? Lift : Harm, limit, Hour, now);
        }

        Assert.That(await db.GetNextDiscordActionAsync(staff, Harm, 2, Hour, Now), Is.Null);
        Assert.That((await Take(staff, DiscordActionKind.Ban, Now)).Id, Is.Not.Null);
        var kick = await Take(staff, DiscordActionKind.Kick, Now.AddMinutes(10));
        Assert.That(kick.Id, Is.Not.Null);

        var refused = await Take(staff, DiscordActionKind.RoleBan, Now.AddMinutes(20));
        Assert.That(refused, Is.EqualTo(new DiscordActionTicket(null, Now + Hour)), "The first one counts until then.");
        Assert.That(await db.GetNextDiscordActionAsync(staff, Harm, 2, Hour, Now.AddMinutes(20)), Is.EqualTo(Now + Hour));
        Assert.That(await Rows(database), Has.Count.EqualTo(2), "What was refused is not noted.");

        // A restart of the server does not start the hour anew.
        db = database.Open();
        Assert.That((await Take(staff, DiscordActionKind.RoleBan, Now.AddMinutes(20))).Id, Is.Null);

        Assert.That((await Take(staff, DiscordActionKind.Unban, Now.AddMinutes(20))).Id, Is.Not.Null, "Lifted bans have their own limit.");
        Assert.That((await Take(other, DiscordActionKind.Ban, Now.AddMinutes(20))).Id, Is.Not.Null, "Somebody else has their own limit.");
        Assert.That((await Take(staff, DiscordActionKind.Ban, Now.AddMinutes(59))).Id, Is.Null);

        await db.RemoveDiscordActionAsync(kick.Id!.Value);
        Assert.That((await Take(staff, DiscordActionKind.Ban, Now.AddMinutes(20))).Id, Is.Not.Null, "The kick did not happen.");
        Assert.That((await Take(staff, DiscordActionKind.Ban, Now + Hour)).Id, Is.Not.Null, "The first one is an hour old.");

        // Without a limit it is still noted.
        Assert.That((await Take(staff, DiscordActionKind.Ban, Now + Hour, 0)).Id, Is.Not.Null);
        Assert.That(await db.GetNextDiscordActionAsync(staff, Harm, 0, Hour, Now + Hour), Is.Null);
        Assert.That(await db.GetNextDiscordActionAsync(staff, Harm, 2, Hour, Now + Hour), Is.Not.Null);
        Assert.That((await Rows(database)).All(a => a.TargetUserId == target.UserId));

        Assert.ThrowsAsync<InvalidOperationException>(() => Take(target, DiscordActionKind.Ban, Now), "Without a row to lock, the limit would not hold.");
        Assert.ThrowsAsync<ArgumentException>(() => db.TakeDiscordActionAsync(staff, DiscordActionKind.Restart, null, Harm, 2, Hour, Now));
    }

    [Test]
    [Description("Many clicks at the same moment never pass the limit together.")]
    public async Task AtTheSameTime([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        await database.Open().GetDiscordLinksAsync(Person, default);
        var staff = await AddPlayer(database, "Staff");

        var db = database.Open(threads: true);
        var tickets = await Task.WhenAll(Enumerable.Range(0, 20)
            .Select(i => Task.Run(() => db.TakeDiscordActionAsync(staff, Harm[i % 3], null, Harm, 5, Hour, Now.AddSeconds(i)))));
        Assert.That(tickets.Count(t => t.Id != null), Is.EqualTo(5));
        Assert.That(tickets.Where(t => t.Id == null).All(t => t.NextAt != null));
        Assert.That(await Rows(database), Has.Count.EqualTo(5));
    }

    [Test]
    [Description("Old actions are deleted. The data removal of a Discord account leaves the others, since they say nothing about Discord.")]
    public async Task Removal([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetDiscordLinksAsync(Person, default);
        var staff = await AddPlayer(database, "Staff");
        await db.AddDiscordLinkAsync(Person, staff, staff, "test", Now);
        await db.TakeDiscordActionAsync(staff, DiscordActionKind.Ban, null, Harm, 5, Hour, Now.AddDays(-31));
        await db.TakeDiscordActionAsync(staff, DiscordActionKind.Kick, staff, Harm, 5, Hour, Now.AddDays(-29));

        Assert.That(await db.RemoveOldDiscordActionsAsync(Now.AddDays(-30)), Is.EqualTo(1));
        Assert.That(await db.EraseDiscordDataAsync(Person, Now), Is.EqualTo(EraseDiscordStatus.Erased));
        var left = (await Rows(database)).Single();
        Assert.That((left.StaffUserId, left.Kind, left.TargetUserId), Is.EqualTo((staff.UserId, DiscordActionKind.Kick, (Guid?) staff.UserId)));
    }

    [Test]
    [Description("Finds everybody who came in last from the same computer, and nobody else.")]
    public async Task SameComputer([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        var modern = Hardware(HwidType.Modern, 1, 2, 3);
        var other = Hardware(HwidType.Modern, 1, 2, 4);
        var first = await Join(modern);
        var second = await Join(modern);
        var moved = await Join(modern);
        await db.UpdatePlayerRecord(moved, "Moved", IPAddress.Loopback, other);
        await Join(Hardware(HwidType.Legacy, 1, 2, 3));
        await Join(null);

        Assert.That(await db.GetAccountsByHardwareAsync(modern), Is.EquivalentTo(new[] { first, second }));
        Assert.That(await db.GetAccountsByHardwareAsync(other), Is.EqualTo(new[] { moved }));
        Assert.That(await db.GetAccountsByHardwareAsync(Hardware(HwidType.Modern, 9)), Is.Empty);
        return;

        ImmutableTypedHwid Hardware(HwidType type, params byte[] number) => new(number.ToImmutableArray(), type);

        async Task<NetUserId> Join(ImmutableTypedHwid? hardware)
        {
            var account = new NetUserId(Guid.NewGuid());
            await db.UpdatePlayerRecord(account, account.ToString(), IPAddress.Loopback, hardware);
            return account;
        }
    }
}
