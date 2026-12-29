// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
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
/// Ban appeals in the database.
/// </summary>
[TestOf(typeof(ServerDbBase))]
[Parallelizable(ParallelScope.Self)] // One after the other, so that they share a server.
[Description("Runs on SQLite, and also on PostgreSQL if " + CharacterDatabase.PostgresVariable + " holds a connection string. Without it nothing here covers PostgreSQL.")]
public sealed class DiscordAppealsDatabaseTest : GameTest
{
    private const string MigrationBefore = "GraveShiftPatronGrace";
    private const ulong Person = 1111111111111111111;
    private const ulong Other = 2222222222222222222;
    private const ulong Guild = 3333333333333333333;
    private const int PerDay = 3;

    private static readonly DateTimeOffset Now = new(2026, 7, 10, 21, 0, 0, TimeSpan.Zero);
    private static readonly NetUserId Named = new(Guid.NewGuid());
    private static readonly NetUserId Matched = new(Guid.NewGuid());
    private static readonly NetUserId Staff = new(Guid.NewGuid());

    private static IEnumerable<string> Engines => CharacterDatabase.Engines;

    [SidedDependency(Side.Server)] private readonly MarkingManager _markings = default!;
    [SidedDependency(Side.Server)] private readonly IConfigurationManager _cfg = default!;
    [SidedDependency(Side.Server)] private readonly ILogManager _log = default!;

    private Task<CharacterDatabase> Create(string engine) => CharacterDatabase.Create(engine, _cfg, _log, _markings);

    private static async Task<int> AddBan(ServerDbBase db, DateTimeOffset? end = null)
    {
        var ban = await db.AddBanAsync(new BanDef(null,
            BanType.Server,
            [Named],
            [],
            [],
            DateTimeOffset.UtcNow.AddDays(-1),
            end,
            [],
            TimeSpan.Zero,
            "test",
            NoteSeverity.High,
            null,
            null));
        return ban.Id!.Value;
    }

    private static NewBanAppeal Appeal(int ban, NetUserId? player = null, ulong person = Person)
    {
        return new NewBanAppeal(ban, player ?? Named, "Name", person, Guild, "happened", "why", "changes", "others", 7);
    }

    private static async Task<BanAppealInfo> Add(ServerDbBase db, NewBanAppeal appeal, DateTimeOffset? now = null)
    {
        var result = await db.AddBanAppealAsync(appeal, 100, now ?? Now);
        Assert.That(result.Status, Is.EqualTo(AddBanAppealStatus.Added));
        return result.Appeal!;
    }

    private static async Task<AddBanAppealStatus> Try(ServerDbBase db, NewBanAppeal appeal, DateTimeOffset? now = null, int perDay = 100)
    {
        return (await db.AddBanAppealAsync(appeal, perDay, now ?? Now)).Status;
    }

    [Test]
    [Description("The update leaves bans alone, and the way back works too. When a ban is deleted, its appeals go with it.")]
    public async Task Migration([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        await database.Migrate(MigrationBefore);
        await using (var context = database.OpenContext())
        {
            context.Ban.Add(new Ban { Type = BanType.Server, Reason = "old", BanTime = Now.UtcDateTime, Players = [new BanPlayer { UserId = Named.UserId }] });
            await context.SaveChangesAsync();
        }

        var db = database.Open();
        var old = (await db.GetBansAsync(null, Named, null, null, true, BanType.Server)).Single();
        await Add(db, Appeal(old.Id!.Value));

        await database.Migrate(MigrationBefore);
        db = database.Open();
        Assert.That((await db.GetBansAsync(null, Named, null, null, true, BanType.Server)).Single().Reason, Is.EqualTo("old"));
        Assert.That(await db.GetUnfinishedBanAppealsAsync(Guild, default), Is.Empty);

        await Add(db, Appeal(old.Id!.Value));
        await using (var context = database.OpenContext())
        {
            await context.Ban.ExecuteDeleteAsync();
            Assert.That(await context.BanAppeal.CountAsync(), Is.Zero);
        }
    }

    [Test]
    [Description("One open appeal for each ban, a waiting time that belongs to the ban, and a limit for each person.")]
    public async Task WhoMayAppeal([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        var ban = await AddBan(db);

        var first = await Add(db, Appeal(ban, Matched, Other));
        Assert.That(first.ByConnection);
        var named = await Add(db, Appeal(ban));
        Assert.That(named, Is.EqualTo(await db.GetBanAppealAsync(named.Id, default)));
        Assert.That((named.ByConnection, named.WaitForRound, named.CreatedAt, named.OtherAccounts), Is.EqualTo((false, (int?) 7, Now, "others")));
        Assert.That(await Try(db, Appeal(ban, person: Other)), Is.EqualTo(AddBanAppealStatus.AlreadyOpen));
        Assert.That(await Try(db, Appeal(ban, Matched)), Is.EqualTo(AddBanAppealStatus.AlreadyOpen));

        // The denial of somebody who is only matched says nothing about the person whom the ban names.
        Assert.That(await db.DecideBanAppealAsync(first.Id, new BanAppealDecision(BanAppealStatus.Denied, Staff, "no") { NeverAgain = true }, Now));
        Assert.That(await Try(db, Appeal(ban, Matched), Now.AddYears(1)), Is.EqualTo(AddBanAppealStatus.NeverAgain));
        Assert.That(await db.DecideBanAppealAsync(named.Id, new BanAppealDecision(BanAppealStatus.Denied, Staff, "no") { RetryAt = Now.AddDays(30) }, Now));
        var refused = await db.AddBanAppealAsync(Appeal(ban), 100, Now.AddDays(29));
        Assert.That(refused, Is.EqualTo(new AddBanAppealResult(AddBanAppealStatus.TooSoon, NextAt: Now.AddDays(30))));

        // Only the newest appeal can be opened up, only once, and only if it stands in the way.
        Assert.That(await db.AllowBanAppealAsync(named.Id, Staff, "voucher", Now.AddDays(1)));
        Assert.That(await db.AllowBanAppealAsync(named.Id, Staff, "voucher", Now.AddDays(1)), Is.False);
        var again = await Add(db, Appeal(ban), Now.AddDays(1));
        Assert.That(await db.AllowBanAppealAsync(again.Id, Staff, "voucher", Now.AddDays(1)), Is.False);
        Assert.That((await db.GetBanAppealsAsync([ban], default)).Select(a => a.Id), Is.EqualTo(new[] { again.Id, named.Id, first.Id }));
        Assert.That((await db.GetBanAppealsOfAsync(Other, default)).Single().Id, Is.EqualTo(first.Id));

        // Two were sent in on that day by this person.
        var third = await AddBan(db);
        Assert.That(await Try(db, Appeal(third), Now.AddHours(23), 2), Is.EqualTo(AddBanAppealStatus.TooMany));
        Assert.That((await db.AddBanAppealAsync(Appeal(third), 2, Now.AddHours(23))).NextAt, Is.EqualTo(Now.AddDays(1)));
        Assert.That(await Try(db, Appeal(third, person: Other), Now.AddHours(23), 2), Is.EqualTo(AddBanAppealStatus.Added));

        Assert.That(await Try(db, Appeal(await AddBan(db, DateTimeOffset.UtcNow.AddMinutes(-1)))), Is.EqualTo(AddBanAppealStatus.BanOver));
        Assert.That(await Try(db, Appeal(9999)), Is.EqualTo(AddBanAppealStatus.BanOver));
    }

    [Test]
    [Description("Of many at the same moment only one appeal is written, and only one decision counts.")]
    public async Task AtTheSameTime([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var ban = await AddBan(database.Open());
        var db = database.Open(threads: true);

        var added = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Task.Run(() => db.AddBanAppealAsync(Appeal(ban), PerDay, Now))));
        var appeal = added.Single(a => a.Status == AddBanAppealStatus.Added).Appeal!;
        Assert.That(added.Count(a => a.Status == AddBanAppealStatus.AlreadyOpen), Is.EqualTo(9));

        var decided = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(i => Task.Run(() => db.DecideBanAppealAsync(appeal.Id, new BanAppealDecision(BanAppealStatus.Accepted, Staff, $"{i}"), Now))));
        Assert.That(decided.Count(d => d), Is.EqualTo(1));
    }

    [Test]
    [Description("A decision, what is left to do after it, and the end.")]
    public async Task FromPostToEnd([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        var end = new DateTimeOffset(2099, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var appeal = await Add(db, Appeal(await AddBan(db, end)));

        Assert.That(await db.SetBanAppealPlaceAsync(appeal.Id, BanAppealPlace.ForumThread, 11));
        Assert.That(await db.SetBanAppealPlaceAsync(appeal.Id, BanAppealPlace.StaffMessage, 12));
        Assert.That(await db.SetBanAppealPlaceAsync(appeal.Id, BanAppealPlace.StaffThread, 13));
        Assert.That(await db.SetBanAppealPlaceAsync(9999, BanAppealPlace.StaffThread, 13), Is.False);
        Assert.That(await db.SetBanAppealPublicReasonAsync(appeal.Id, "public"));
        Assert.That(await db.FinishBanAppealAsync(appeal.Id, Now), Is.False, "It is open.");

        var decision = new BanAppealDecision(BanAppealStatus.Shortened, Staff, "why") { OldExpiration = end, NewExpiration = Now.AddDays(3), RetryAt = Now.AddDays(30) };
        Assert.ThrowsAsync<ArgumentException>(() => db.DecideBanAppealAsync(appeal.Id, decision with { NewExpiration = null }, Now));
        Assert.That(await db.DecideBanAppealAsync(appeal.Id, decision, Now));
        Assert.That(await db.FinishBanAppealAsync(appeal.Id, Now), Is.False, "The ban was not changed yet.");
        await db.SetBanAppealAppliedAsync(appeal.Id, Now.AddMinutes(1));

        var stored = await db.GetBanAppealByThreadAsync(Guild, 13, default);
        Assert.That(stored, Is.EqualTo(await db.GetBanAppealByThreadAsync(Guild, 11, default)));
        Assert.That(await db.GetBanAppealByThreadAsync(1, 13, default), Is.Null);
        Assert.That(stored, Is.EqualTo(appeal with
        {
            ForumThread = 11,
            StaffMessage = 12,
            StaffThread = 13,
            PublicReason = "public",
            Status = BanAppealStatus.Shortened,
            DecidedAt = Now,
            DecidedBy = Staff,
            DecisionReason = "why",
            OldExpiration = end,
            NewExpiration = Now.AddDays(3),
            AppliedAt = Now.AddMinutes(1),
            RetryAt = Now.AddDays(30),
        }));

        Assert.That(await db.GetUnfinishedBanAppealsAsync(Guild, default), Has.Count.EqualTo(1));
        Assert.That(await db.FinishBanAppealAsync(appeal.Id, Now));
        Assert.That(await db.GetUnfinishedBanAppealsAsync(Guild, default), Is.Empty);
        Assert.That(await db.AllowBanAppealAsync(appeal.Id, Staff, "voucher", Now));
        Assert.That(await db.GetUnfinishedBanAppealsAsync(Guild, default), Has.Count.EqualTo(1), "The message for staff changes.");
    }

    [Test]
    [Description("Whoever appealed with a code was never linked, and can have their data removed too. The waiting time of the ban stays.")]
    public async Task Removal([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        var ban = await AddBan(db);
        var appeal = await Add(db, Appeal(ban));
        await db.SetBanAppealPlaceAsync(appeal.Id, BanAppealPlace.ForumThread, 11);
        await db.DecideBanAppealAsync(appeal.Id, new BanAppealDecision(BanAppealStatus.Denied, Staff, "no") { NeverAgain = true }, Now);
        Assert.That(await db.FinishBanAppealAsync(appeal.Id, Now));

        Assert.That(await db.EraseDiscordDataAsync(Other, Now), Is.EqualTo(EraseDiscordStatus.NothingStored));
        Assert.That(await db.EraseDiscordDataAsync(Person, Now), Is.EqualTo(EraseDiscordStatus.Erased));
        var left = (await db.GetUnfinishedBanAppealsAsync(Guild, default)).Single();
        Assert.That((left.Discord, left.IsPublic, left.ForumThread), Is.EqualTo(((ulong?) null, false, (ulong?) 11)));
        Assert.That(await db.SetBanAppealPublicReasonAsync(appeal.Id, "public"), Is.False);
        Assert.That(await db.FinishBanAppealAsync(appeal.Id, Now), Is.False, "The public post is still there.");

        await db.SetBanAppealPlaceAsync(appeal.Id, BanAppealPlace.ForumThread, null);
        Assert.That(await db.FinishBanAppealAsync(appeal.Id, Now));
        left = (await db.GetBanAppealAsync(appeal.Id, default))!;
        Assert.That(left.WhatHappened + left.WhyLift + left.WhatChanges + left.OtherAccounts, Is.Empty);
        Assert.That(await Try(db, Appeal(ban), Now.AddYears(1)), Is.EqualTo(AddBanAppealStatus.NeverAgain));
    }

    [Test]
    [Description("Only the public posts of one person go, and what is closed gets work again. The number stays.")]
    public async Task RemovingPosts([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        var ban = await AddBan(db);
        var appeal = await Add(db, Appeal(ban));
        var matched = await Add(db, Appeal(ban, Matched));
        var other = await Add(db, Appeal(await AddBan(db), person: Other));
        await db.DecideBanAppealAsync(appeal.Id, new BanAppealDecision(BanAppealStatus.Denied, Staff, "no"), Now);
        Assert.That(await db.FinishBanAppealAsync(appeal.Id, Now));

        Assert.That(await db.RemoveBanAppealPostsAsync(Person));
        Assert.That(await db.RemoveBanAppealPostsAsync(Person), Is.False);
        var now = (await db.GetBanAppealAsync(appeal.Id, default))!;
        Assert.That((now.PostRemoved, now.FinishedAt, now.Discord), Is.EqualTo((true, (DateTimeOffset?) null, (ulong?) Person)));
        Assert.That(await db.GetBanAppealAsync(matched.Id, default), Is.EqualTo(matched));
        Assert.That(await db.GetBanAppealAsync(other.Id, default), Is.EqualTo(other));
    }

    [Test]
    [Description("On another Discord server, appeals without a finished decision come along without their posts. The others stay.")]
    public async Task TakingOver([ValueSource(nameof(Engines))] string engine)
    {
        const ulong next = 4444444444444444444;
        await using var database = await Create(engine);
        var db = database.Open();
        var open = await Add(db, Appeal(await AddBan(db)));
        var undone = await Add(db, Appeal(await AddBan(db)));
        var closed = await Add(db, Appeal(await AddBan(db)));
        foreach (var appeal in new[] { open, undone, closed })
        {
            await db.SetBanAppealPlaceAsync(appeal.Id, BanAppealPlace.ForumThread, 11);
            await db.SetBanAppealPlaceAsync(appeal.Id, BanAppealPlace.StaffMessage, 12);
            await db.SetBanAppealPlaceAsync(appeal.Id, BanAppealPlace.StaffThread, 13);
        }

        await db.DecideBanAppealAsync(undone.Id, new BanAppealDecision(BanAppealStatus.Accepted, Staff, "yes"), Now);
        await db.DecideBanAppealAsync(closed.Id, new BanAppealDecision(BanAppealStatus.Denied, Staff, "no"), Now);
        Assert.That(await db.TakeOverBanAppealsAsync(Guild), Is.Zero);
        Assert.That(await db.TakeOverBanAppealsAsync(next), Is.EqualTo(2));

        var moved = await db.GetUnfinishedBanAppealsAsync(next, default);
        Assert.That(moved.Select(a => a.Id), Is.EqualTo(new[] { open.Id, undone.Id }));
        Assert.That(moved.Select(a => (a.ForumThread, a.StaffMessage, a.StaffThread)), Is.All.EqualTo(((ulong?) null, (ulong?) null, (ulong?) null)));
        Assert.That((await db.GetUnfinishedBanAppealsAsync(Guild, default)).Single().ForumThread, Is.EqualTo((ulong?) 11));
    }
}
