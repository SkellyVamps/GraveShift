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
/// What the database keeps of admin help for the Discord bot: answers to players who have left, and lines on their way to Discord.
/// </summary>
[TestOf(typeof(ServerDbBase))]
[Parallelizable(ParallelScope.Self)] // One after the other, so that they share a server.
[Description("Runs on SQLite, and also on PostgreSQL if " + CharacterDatabase.PostgresVariable + " holds a connection string. Without it nothing here covers PostgreSQL.")]
public sealed class DiscordAhelpDatabaseTest : GameTest
{
    private const string MigrationBefore = "GraveShiftDiscordLinks";
    private const ulong Guild = 1333333333333333333;

    private static readonly DateTimeOffset Now = new(2026, 7, 10, 21, 0, 0, TimeSpan.Zero);
    private static readonly NetUserId Staff = new(new Guid("aaaaaaaa-0000-0000-0000-000000000001"));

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

    private static LateAhelpAnswer Answer(string text) => new(Staff, "Tester", "Admin", "#ffffff", true, text, Now, 7);

    [Test]
    [Description("The update leaves what is there alone, and the way back works too.")]
    public async Task Migration([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        await database.Migrate(MigrationBefore);
        var player = await AddPlayer(database, "Player");
        await using (var context = database.OpenContext())
        {
            context.DiscordRole.Add(new DiscordRole { GuildId = Guild, Key = "linked", RoleId = 5 });
            await context.SaveChangesAsync();
        }

        var db = database.Open();
        Assert.That(await db.GetLateAhelpAnswersAsync(player, default), Is.Empty);
        Assert.That(await db.AddLateAhelpAnswerAsync(player, Answer("one"), false), Is.True);
        await database.Migrate(MigrationBefore);
        Assert.That((await db.GetDiscordRolesAsync(Guild, default)).Keys, Is.EqualTo(new[] { "linked" }));

        db = database.Open();
        Assert.That(await db.GetLateAhelpAnswersAsync(player, default), Is.Empty);
        Assert.That(await db.GetAhelpOutboxAsync(default), Is.Empty);
    }

    [Test]
    public async Task AnswersWaitForTheirPlayer([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        await db.GetAhelpOutboxAsync(default); // Waits for the tables.
        var player = await AddPlayer(database, "Player");
        var other = await AddPlayer(database, "Other");

        Assert.That(await db.AddLateAhelpAnswerAsync(player, Answer("secret"), true), Is.False, "Only for staff.");
        Assert.That(await db.AddLateAhelpAnswerAsync(player, Answer("mine") with { Sender = player }, false), Is.False, "From the player.");
        Assert.That(await db.AddLateAhelpAnswerAsync(new NetUserId(Guid.NewGuid()), Answer("nobody"), false), Is.False);

        var first = Answer("first\0 [b] \\") with { SentAt = Now.AddMinutes(5) };
        var second = Answer("second") with { Title = null, FromDiscord = false, Round = null };
        Assert.That(await db.AddLateAhelpAnswerAsync(player, first, false), Is.True);
        Assert.That(await db.AddLateAhelpAnswerAsync(other, Answer("other"), false), Is.True);
        Assert.That(await db.AddLateAhelpAnswerAsync(player, second, false), Is.True);

        var waiting = await db.GetLateAhelpAnswersAsync(player, default);
        Assert.That(waiting.Select(a => a with { Id = 0 }), Is.EqualTo(new[] { first with { Text = "first [b] \\" }, second }));

        await db.DeleteLateAhelpAnswersAsync([waiting[0].Id]);
        Assert.That((await db.GetLateAhelpAnswersAsync(player, default)).Select(a => a.Text), Is.EqualTo(new[] { "second" }));
        Assert.That(await db.GetLateAhelpAnswersAsync(other, default), Has.Count.EqualTo(1));

        await using var context = database.OpenContext();
        await context.Player.Where(p => p.UserId == other.UserId).ExecuteDeleteAsync();
        Assert.That(await context.AhelpPending.CountAsync(), Is.EqualTo(1), "They go with the player.");
    }

    [Test]
    public async Task LinesWaitForDiscord([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        var one = new AhelpOutboxLine(Staff, "ahelp", "one\0", true, 7, Now.AddDays(-4));
        var two = one with { Player = new NetUserId(Guid.NewGuid()), Text = "two", Unanswered = false, CreatedAt = Now };
        var ids = new[] { await db.AddAhelpOutboxAsync(one), await db.AddAhelpOutboxAsync(two), await db.AddAhelpOutboxAsync(two) };

        var lines = await db.GetAhelpOutboxAsync(default);
        Assert.That(lines.Select(l => l.Id), Is.EqualTo(ids));
        Assert.That(lines[0] with { Id = 0 }, Is.EqualTo(one with { Text = "one" }));
        Assert.That(lines[1] with { Id = 0 }, Is.EqualTo(two));

        Assert.That(await db.DeleteOldAhelpOutboxAsync(Now.AddDays(-3)), Is.EqualTo(1));
        Assert.That(await db.DeleteOldAhelpOutboxAsync(Now.AddDays(-3)), Is.Zero);
        await db.DeleteAhelpOutboxAsync([ids[1]]);
        Assert.That((await db.GetAhelpOutboxAsync(default)).Select(l => l.Id), Is.EqualTo(new[] { ids[2] }));
        await db.DeleteAhelpOutboxAsync([]);
    }

    [Test]
    [Description("The last conversation of a player, and the last ping for a lobby.")]
    public async Task LatestMessages([ValueSource(nameof(Engines))] string engine)
    {
        await using var database = await Create(engine);
        var db = database.Open();
        var message = new DiscordMessageInfo(Guild, "ahelp", "a_/1") { Channel = 1 };
        await db.SaveDiscordMessageAsync(message with { Pinged = true }, Now);
        await db.SaveDiscordMessageAsync(message with { Key = "a_/2", State = DiscordMessageState.Closed }, Now);
        await db.SaveDiscordMessageAsync(message with { Key = "ab/3" }, Now);
        await db.SaveDiscordMessageAsync(message with { Kind = "round", Key = "a_/4" }, Now);
        await db.SaveDiscordMessageAsync(message with { Pinged = true }, Now);

        Assert.That((await db.GetLatestDiscordMessageAsync(Guild, "ahelp", "a_/", false, null, default))?.Key, Is.EqualTo("a_/2"));
        Assert.That((await db.GetLatestDiscordMessageAsync(Guild, "ahelp", "", false, null, default))?.Key, Is.EqualTo("ab/3"));
        Assert.That((await db.GetLatestDiscordMessageAsync(Guild, "ahelp", "", true, null, default))?.Key, Is.EqualTo("a_/1"));
        Assert.That((await db.GetLatestDiscordMessageAsync(Guild, "ahelp", "a_/", false, "a_/2", default))?.Key, Is.EqualTo("a_/1"));
        Assert.That(await db.GetLatestDiscordMessageAsync(Guild + 1, "ahelp", "", false, null, default), Is.Null);
        Assert.That(await db.GetLatestDiscordMessageAsync(Guild, "ahelp", "c", false, null, default), Is.Null);
    }
}
