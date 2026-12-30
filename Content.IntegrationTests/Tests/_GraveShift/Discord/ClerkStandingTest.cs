// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Reflection;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Standing;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;
using Microsoft.Data.Sqlite;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// The roles for standing on Discord and the posts about them, in a real game.
/// </summary>
[TestOf(typeof(ClerkStandingSystem))]
public sealed class ClerkStandingTest : ClerkTest
{
    private const ulong Channel = 2041;
    private const string Engineering = "Engineering";
    private const string Medical = "Medical";
    private const string Security = "Security";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
        DummyTicker = false,
        InLobby = true,
    };

    [SidedDependency(Side.Server)] private readonly ClerkStandingSystem _standing = default!;
    [SidedDependency(Side.Server)] private readonly MeritManager _records = default!;
    [SidedDependency(Side.Server)] private readonly MeritSystem _merits = default!;
    [SidedDependency(Side.Server)] private readonly ServerDbEntryManager _entry = default!;
    [SidedDependency(Side.Server)] private readonly ServerGameTicker _ticker = default!;

    private Dictionary<string, ulong> _numbers = new();

    #region Helpers

    private Task Do(Func<Task> work)
    {
        return OnServer(async () =>
        {
            await work();
            return true;
        });
    }

    /// <summary>
    /// Lets the bot finish. Roles change once a second, so the clock moves on with it.
    /// </summary>
    private async Task Finish()
    {
        await Settle();
        for (var i = 0; i < 300 && (_standing.IsComparing || Clerk.Outbox.Waiting > 0); i++)
        {
            Clock.Now += TimeSpan.FromSeconds(1);
            await Settle();
        }

        Assert.That(_standing.IsComparing, Is.False, "The comparison did not come to an end.");
    }

    /// <summary>
    /// Time goes by, and the bot does what it does every few seconds.
    /// </summary>
    private async Task Wait(TimeSpan? time = null)
    {
        await Pass(time ?? TimeSpan.FromSeconds(5));
        await Finish();
    }

    /// <summary>
    /// Has the owner of the Discord server make all roles.
    /// </summary>
    private async Task MakeRoles()
    {
        var card = await Interact(new FakeInteraction(Discord)
        {
            User = Stranger,
            Channel = StaffChannel,
            DiscordAdministrator = true,
            Kind = ClerkInteractionKind.Command,
            Route = "clerk roles",
        });
        await Interact(new FakeInteraction(Discord)
        {
            User = Stranger,
            Channel = StaffChannel,
            DiscordAdministrator = true,
            Kind = ClerkInteractionKind.Button,
            Route = card.Answers.Last().Buttons[0].Id,
        });
        _numbers = await OnServer(() => Db.GetDiscordRolesAsync(FakeClerkDiscord.Guild));
        await Finish();
    }

    private Task OpenChannel() => Set(ClerkCVars.StandingChannel, Channel.ToString());

    /// <summary>
    /// Sets the points of an account, as an admin does in the game.
    /// </summary>
    private async Task SetPoints(string department, int points, NetUserId? account = null)
    {
        await Do(async () =>
        {
            var result = await _merits.AdminGrant(account ?? Player, department, 0, "Test Admin", "test", points);
            Assert.That(result, Is.Not.Null, "The points could not be set.");
        });
    }

    private Task PassExam(string exam) => Do(() => _records.RecordExam(Player, exam, true, null));

    /// <summary>
    /// The keys of the roles for standing that the player has on Discord.
    /// </summary>
    private List<string> Held()
    {
        return _numbers
            .Where(role => StandingRoles.IsStanding(role.Key) && Discord.Members[PlayerDiscord].Roles.Contains(role.Value))
            .Select(role => role.Key)
            .ToList();
    }

    private List<string> Posts() => Sent(Channel).Select(message => message.Post.Text).ToList();

    private List<string> Faults() => Sent(StaffLogChannel).Select(m => m.Post.Text).Where(t => t.Contains("I can't give or take a role for standing")).ToList();

    private async Task Round(Action change)
    {
        await Server.WaitPost(change);
        await Finish();
    }

    /// <summary>
    /// Links the player with a code, as they do it themselves.
    /// </summary>
    private async Task<string> LinkByCode()
    {
        var code = Guid.NewGuid();
        await Do(() => Db.SetLinkingCode(Player, code));
        var answer = await CommandIn(PlayerDiscord, LinkChannel, "link", ("code", code.ToString()));
        await Finish();
        return answer.Text!;
    }

    /// <summary>
    /// The player gets 100 points in this round, as the service record keeps it for somebody who is an antagonist.
    /// </summary>
    private async Task AwardToAntagonist()
    {
        var rows = typeof(MeritSystem).GetField("_roundRows", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(rows, Is.Not.Null);
        await Do(async () =>
        {
            var award = new StandingChange
            {
                ReceiverUserId = Player.UserId,
                Department = Engineering,
                Amount = 100,
                Kind = (int) StandingChangeKind.Award,
                Status = (int) StandingChangeStatus.Applied,
                Antag = true,
                Reason = "test",
                AuthorName = "Test Author",
                RoundId = _ticker.RoundId,
                IssuedAt = DateTime.UtcNow,
            };
            var stored = await _records.Apply(award);
            Assert.That(stored, Is.Not.Null);
            ((Dictionary<int, StandingChange>) rows!.GetValue(_merits)!)[award.Id] = award;
        });
    }

    /// <summary>
    /// The points that the player has in the database.
    /// </summary>
    private async Task<int> Points(string department) => (await OnServer(() => _records.GetStandingOffline(Player)))[department];

    /// <summary>
    /// While this runs, the database can't take back any points. The errors in the log are expected.
    /// </summary>
    private async Task WithoutUndo(Func<Task> work)
    {
        static bool Expected(string sawmill, Serilog.Events.LogEvent log)
        {
            var text = log.RenderMessage();
            return text.Contains("test: the database is away") || text.Contains("Points that an earlier round left to antagonists could not be taken back");
        }

        Pair.ServerLogHandler.JudgeLog += Expected;
        try
        {
            await Server.WaitPost(() => _records.BeforeStatusForTest = _ => throw new InvalidOperationException("test: the database is away"));
            await work();
        }
        finally
        {
            await Server.WaitPost(() => _records.BeforeStatusForTest = null);
            Pair.ServerLogHandler.JudgeLog -= Expected;
        }
    }

    #endregion

    [Test]
    [Description("The highest rank of a department follows the points up and down. A command role also needs the exam. Only the top ones are posted, once.")]
    public async Task RolesFollowTheRecord()
    {
        const ulong foreign = 777;
        await OpenChannel();
        Discord.ChangeRoles(PlayerDiscord, foreign);
        await MakeRoles();
        Assert.That(await LinkByCode(), Does.Not.Contain("after the round"));
        Assert.That(Held(), Is.Empty);

        async Task Expect(string department, int points, params string[] roles)
        {
            await SetPoints(department, points);
            await Wait();
            Assert.That(Held(), Is.EquivalentTo(roles), $"With {points} points.");
        }

        await Expect(Engineering, 29);
        await Expect(Engineering, 30, "standing.Engineering.1");
        await Expect(Engineering, 99, "standing.Engineering.1");
        await Expect(Engineering, 100, "standing.Engineering.2");
        await Expect(Medical, 30, "standing.Engineering.2", "standing.Medical.1");
        await Expect(Medical, 0, "standing.Engineering.2");
        await Expect(Engineering, 199, "standing.Engineering.2");
        Assert.That(Posts(), Is.Empty);

        await Expect(Engineering, 200, "standing.Engineering.3");
        Assert.That(Posts(), Has.Count.EqualTo(1));
        Assert.That(Posts()[0], Does.StartWith($"<@{PlayerDiscord}> is now <@&{_numbers["standing.Engineering.3"]}>."));

        await PassExam(Engineering);
        await Wait();
        Assert.That(Held(), Is.EquivalentTo(new[] { "standing.Engineering.3", "command.ChiefEngineer" }));
        Assert.That(Posts(), Has.Count.EqualTo(2));
        Assert.That(Posts()[1], Does.Contain("qualifies").And.Contain($"<@&{_numbers["command.ChiefEngineer"]}>"));

        await Do(() => _records.ResetExam(Player, Engineering));
        await Wait();
        Assert.That(Held(), Is.EqualTo(new[] { "standing.Engineering.3" }));

        await PassExam(Engineering);
        await Expect(Engineering, 199, "standing.Engineering.2");
        await Expect(Engineering, 200, "standing.Engineering.3", "command.ChiefEngineer");
        Assert.That(Posts(), Has.Count.EqualTo(2), "Both were announced before.");
        Assert.That(Posts(), Has.None.Contain(ServerSession!.Name));
        Assert.That(Discord.Members[PlayerDiscord].Roles, Does.Contain(foreign).And.Contain(_numbers["linked"]));
    }

    [Test]
    [Description("What somebody has when the bot sees them for the first time, or after a new link, is no news. The end of the link takes all roles.")]
    public async Task NoOldNews()
    {
        await OpenChannel();
        await LinkPlayer();
        await SetPoints(Engineering, 200);
        await MakeRoles();
        Assert.That(Held(), Is.EqualTo(new[] { "standing.Engineering.3" }));
        Assert.That(Posts(), Is.Empty);

        await SetPoints(Medical, 200);
        await Wait();
        Assert.That(Posts(), Has.Count.EqualTo(1));

        // Somebody comes back to the Discord server, which took their roles.
        Discord.Leave(PlayerDiscord);
        Discord.Join(PlayerDiscord, "Back again");
        await Finish();
        Assert.That(Held(), Is.EquivalentTo(new[] { "standing.Engineering.3", "standing.Medical.3" }));

        await ClickIn(await Command(PlayerDiscord, "unlink"), "Confirm");
        await Finish();
        Assert.That(Held(), Is.Empty);
        await SetPoints(Security, 200);
        await Wait();
        Assert.That(Held(), Is.Empty);

        await LinkByCode();
        Assert.That(Held(), Is.EquivalentTo(new[] { "standing.Engineering.3", "standing.Medical.3", "standing.Security.3" }));
        Assert.That(Posts(), Has.Count.EqualTo(1));
    }

    [Test]
    [Description("Without a channel nothing is posted, and it does not come later either.")]
    public async Task NoChannel()
    {
        await LinkPlayer();
        await MakeRoles();
        await SetPoints(Engineering, 200);
        await Wait();
        Assert.That(Held(), Is.EqualTo(new[] { "standing.Engineering.3" }));

        await OpenChannel();
        await Wait(TimeSpan.FromDays(1));
        Assert.That(Posts(), Is.Empty);
        await SetPoints(Medical, 200);
        await Wait();
        Assert.That(Posts(), Has.Count.EqualTo(1));
    }

    [Test]
    [Description("Nothing about standing changes on Discord during a round, whatever happens. After it the roles and posts come, then the word for private messages.")]
    public async Task NothingDuringARound()
    {
        var done = new List<(int Round, List<string> Held)>();
        Task OnDone(int round, IReadOnlyDictionary<NetUserId, Dictionary<string, int>> sums)
        {
            done.Add((round, Held()));
            return Task.CompletedTask;
        }

        await OpenChannel();
        await MakeRoles();
        await Server.WaitPost(() => _standing.RoundDone += OnDone);
        try
        {
            await Round(() => _ticker.StartRound());
            Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            var round = _ticker.RoundId;

            Assert.That(await LinkByCode(), Does.Contain("The roles for your standing come after the round."));
            Assert.That(Discord.Members[PlayerDiscord].Roles, Does.Contain(_numbers["linked"]));

            // The first of them is taken back before the end.
            await SetPoints(Medical, 200);
            await SetPoints(Engineering, 200);
            await Wait();
            await Wait(TimeSpan.FromDays(1));
            await ChangeState(ClerkState.Connecting);
            await ChangeState(ClerkState.Ready);
            await Finish();
            Discord.Leave(PlayerDiscord);
            Discord.Join(PlayerDiscord, "Back again");
            await Finish();
            await Server.WaitPost(() => _ = _standing.CompareAll());
            await Finish();
            Assert.That(Held(), Is.Empty);
            await SetPoints(Medical, 0);

            await Round(() => _ticker.EndRound());
            Assert.That(Held(), Is.EqualTo(new[] { "standing.Engineering.3" }));
            Assert.That(Posts(), Is.Empty, "This was the first look after the link.");
            Assert.That(done, Has.Count.EqualTo(1));
            Assert.That(done[0].Round, Is.EqualTo(round));
            Assert.That(done[0].Held, Is.EqualTo(new[] { "standing.Engineering.3" }), "The role comes first.");

            await Round(() => _ticker.RestartRound());
            Assert.That(done, Has.Count.EqualTo(1));

            await Round(() => _ticker.StartRound());
            await SetPoints(Security, 200);
            await Wait();
            Assert.That(Held(), Has.Count.EqualTo(1));
            Assert.That(Posts(), Is.Empty);

            // "Restart now" has no end of the round.
            await Round(() => _ticker.RestartRound());
            await Wait();
            Assert.That(Held(), Is.EquivalentTo(new[] { "standing.Engineering.3", "standing.Security.3" }));
            Assert.That(Posts(), Has.Count.EqualTo(1));
            Assert.That(done, Has.Count.EqualTo(2));
        }
        finally
        {
            await Server.WaitPost(() => _standing.RoundDone -= OnDone);
        }
    }

    [Test]
    [Description("Somebody who ends their link loses the roles at once, also during a round.")]
    public async Task UnlinkDuringARound()
    {
        const ulong foreign = 777;
        await LinkPlayer();
        await SetPoints(Engineering, 200);
        await PassExam(Engineering);
        Discord.ChangeRoles(PlayerDiscord, foreign);
        await MakeRoles();
        Assert.That(Held(), Has.Count.EqualTo(2));

        await Round(() => _ticker.StartRound());
        await ClickIn(await Command(PlayerDiscord, "unlink"), "Confirm");
        await Finish();
        Assert.That(Discord.Members[PlayerDiscord].Roles, Is.EquivalentTo(new[] { foreign }));
    }

    [Test]
    [Description("After the end of a round the bot waits until its points are final.")]
    public async Task WaitsForTheSettlement()
    {
        await LinkPlayer();
        await MakeRoles();
        await Round(() => _ticker.StartRound());
        await SetPoints(Medical, 30);

        // One more change is on its way to the database when the round ends.
        var gate = new TaskCompletionSource();
        Task? late = null;
        try
        {
            await Server.WaitPost(() =>
            {
                _records.BeforeStoreForTest = _ => gate.Task;
                late = _merits.AdminGrant(Player, Engineering, 0, "Test Admin", "test", 100);
            });
            await Round(() => _ticker.EndRound());
            await Wait();
            Assert.That(_merits.IsSettling);
            Assert.That(Held(), Is.Empty);
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                _records.BeforeStoreForTest = null;
                gate.TrySetResult();
            });
        }

        await RunTicksSync(5);
        await late!;
        await Finish();
        Assert.That(Held(), Is.EquivalentTo(new[] { "standing.Medical.1", "standing.Engineering.2" }));
    }

    [Test]
    [Description("What an antagonist got in a round is taken back at its end, before the bot looks. Nothing of it ever shows on Discord.")]
    public async Task PointsOfAnAntagonist()
    {
        await OpenChannel();
        await LinkPlayer();
        await SetPoints(Engineering, 100);
        await MakeRoles();
        Assert.That(Held(), Is.EqualTo(new[] { "standing.Engineering.2" }));
        await Round(() => _ticker.StartRound());
        var calls = Discord.Calls.Count(c => c == nameof(IClerkDiscord.SetMemberRole));

        await AwardToAntagonist();

        await Round(() => _ticker.EndRound());
        await Wait();
        Assert.That(await Points(Engineering), Is.EqualTo(100));
        Assert.That(Held(), Is.EqualTo(new[] { "standing.Engineering.2" }));
        Assert.That(Discord.Calls.Count(c => c == nameof(IClerkDiscord.SetMemberRole)), Is.EqualTo(calls), "Not even for a moment.");
        Assert.That(Posts(), Is.Empty);
    }

    [Test]
    [Description("If the word that a round is settled never comes, the next lobby waits two minutes and then compares everybody.")]
    public async Task SettlementNeverComes()
    {
        await LinkPlayer();
        await MakeRoles();
        await Round(() => _ticker.StartRound());
        await SetPoints(Engineering, 30);

        // The service record believes that it has given the word for this round.
        var field = typeof(MeritSystem).GetField("_settledRound", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null);
        await Server.WaitPost(() => field!.SetValue(_merits, _ticker.RoundId));

        await Round(() => _ticker.EndRound());
        await Wait(ClerkStandingSystem.SettleTime);
        Assert.That(Held(), Is.Empty, "This only counts in the lobby.");
        await Round(() => _ticker.RestartRound());
        await Wait(ClerkStandingSystem.SettleTime - TimeSpan.FromSeconds(30));
        Assert.That(Held(), Is.Empty);
        await Wait(TimeSpan.FromMinutes(1));
        Assert.That(Held(), Is.EqualTo(new[] { "standing.Engineering.1" }));
    }

    [Test]
    [Description("If the points of an antagonist can't be taken back at the end of a round, nothing shows on Discord until it worked in the next lobby.")]
    public async Task UndoFails()
    {
        var told = 0;
        Task OnDone(int round, IReadOnlyDictionary<NetUserId, Dictionary<string, int>> sums)
        {
            told++;
            return Task.CompletedTask;
        }

        await OpenChannel();
        await LinkPlayer();
        await SetPoints(Engineering, 100);
        await MakeRoles();
        await Server.WaitPost(() => _standing.RoundDone += OnDone);
        try
        {
            await Round(() => _ticker.StartRound());
            await AwardToAntagonist();
            await WithoutUndo(async () =>
            {
                await Round(() => _ticker.EndRound());
                await Wait(ClerkStandingSystem.SettleTime);
                Assert.That(_merits.IsSettling, Is.False);
                Assert.That(_standing.PointsAreFinal, Is.False);

                // The database still fails in the next lobby.
                await Round(() => _ticker.RestartRound());
                await Wait(ClerkStandingSystem.SettleTime);
                await Wait();
            });
            Assert.That(await Points(Engineering), Is.EqualTo(200));
            Assert.That(_standing.PointsAreFinal, Is.False);
            Assert.That(Held(), Is.EqualTo(new[] { "standing.Engineering.2" }));

            await Wait(TimeSpan.FromMinutes(5));
            Assert.That(await Points(Engineering), Is.EqualTo(100));
            Assert.That(_standing.PointsAreFinal);
            Assert.That(Held(), Is.EqualTo(new[] { "standing.Engineering.2" }));
            Assert.That(Posts(), Is.Empty);
            Assert.That(told, Is.Zero);

            // It was never noted as news, so it still is when they earn it.
            await SetPoints(Engineering, 200);
            await Wait();
            Assert.That(Posts(), Has.Count.EqualTo(1));
        }
        finally
        {
            await Server.WaitPost(() => _standing.RoundDone -= OnDone);
        }
    }

    [Test]
    [Description("A crowd that joins the Discord server costs no request to Discord and changes no role. A linked player among them gets theirs.")]
    public async Task CrowdJoins()
    {
        await LinkPlayer();
        await SetPoints(Engineering, 100);
        await MakeRoles();
        Discord.Leave(PlayerDiscord);
        await Finish();
        Discord.Calls.Clear();

        for (var i = 0ul; i < 50; i++)
        {
            Discord.Join(500_000 + i, "Stranger");
        }

        await Finish();
        Assert.That(Discord.Calls, Is.Empty);

        Discord.Join(PlayerDiscord, "Back again");
        await Finish();
        Assert.That(Held(), Is.EqualTo(new[] { "standing.Engineering.2" }));
    }

    [Test]
    [Description("What a crashed round left to an antagonist is taken back before the bot looks at anybody.")]
    public async Task CrashedRound()
    {
        var crashed = await OnServer(async () => await Db.AddNewRound(await _entry.ServerEntity));

        // The next lobby has a higher number.
        await Round(() => _ticker.RestartRound());
        Assert.That(_ticker.RoundId, Is.GreaterThan(crashed));

        await OpenChannel();
        await LinkPlayer();
        await Do(async () =>
        {
            var stored = await _records.Apply(new StandingChange
            {
                ReceiverUserId = Player.UserId,
                Department = Engineering,
                Amount = 200,
                Kind = (int) StandingMath.KindOf(200),
                Status = (int) StandingChangeStatus.Applied,
                Antag = true,
                Reason = "test",
                AuthorName = "Earlier Author",
                RoundId = crashed,
                IssuedAt = DateTime.UtcNow,
            });
            Assert.That(stored, Is.Not.Null);
        });
        await MakeRoles();
        await Wait();

        Assert.That(await Points(Engineering), Is.Zero);
        Assert.That(Held(), Is.Empty);

        // Had they ever been seen with it, this would be no news.
        await SetPoints(Engineering, 200);
        await Wait();
        Assert.That(Posts(), Has.Count.EqualTo(1));
    }

    [Test]
    [Description("While the service record is switched off, or the database does not answer, all roles stay.")]
    public async Task ErrorsChangeNothing()
    {
        await LinkPlayer();
        await SetPoints(Engineering, 100);
        await MakeRoles();
        Assert.That(Held(), Is.EqualTo(new[] { "standing.Engineering.2" }));

        await Set(MeritCVars.Enabled, false);
        await SetPoints(Engineering, 0);
        await Wait(TimeSpan.FromDays(1));
        Assert.That(Held(), Is.EqualTo(new[] { "standing.Engineering.2" }));

        // The table with the exams is gone for a moment.
        var errors = 0;
        bool Expected(string sawmill, Serilog.Events.LogEvent log)
        {
            if (log.RenderMessage().StartsWith("Error while comparing the roles for standing:"))
                errors++;
            return true;
        }

        Pair.ServerLogHandler.JudgeLog += Expected;
        await RenameTable("gs_exam", "gs_exam_away");
        try
        {
            await Set(MeritCVars.Enabled, true);
            await Wait();
            Assert.That(errors, Is.EqualTo(1));
            Assert.That(Held(), Is.EqualTo(new[] { "standing.Engineering.2" }));
            await Wait();
            Assert.That(errors, Is.EqualTo(1), "It waits before it tries again.");
        }
        finally
        {
            await RenameTable("gs_exam_away", "gs_exam");
            Pair.ServerLogHandler.JudgeLog -= Expected;
        }

        await Wait(TimeSpan.FromMinutes(1));
        Assert.That(Held(), Is.Empty);
    }

    private async Task RenameTable(string from, string to)
    {
        await Server.WaitPost(() =>
        {
            var field = Db.GetType().GetField("_sqliteInMemoryConnection", BindingFlags.Instance | BindingFlags.NonPublic);
            var connection = (SqliteConnection) field!.GetValue(Db)!;
            using var command = connection.CreateCommand();
            command.CommandText = $"ALTER TABLE {from} RENAME TO {to};";
            command.ExecuteNonQuery();
        });
    }

    [Test]
    [Description("If Discord does not answer, the roles come later without a new login.")]
    public async Task DiscordFails()
    {
        await LinkPlayer();
        await MakeRoles();
        Discord.Fail = method => method == nameof(IClerkDiscord.SetMemberRole) ? new ClerkException(ClerkErrorKind.Unreachable, "test") : null;
        await SetPoints(Engineering, 30);
        await Wait();
        Assert.That(Held(), Is.Empty);

        Discord.Fail = null;
        await Wait(TimeSpan.FromMinutes(1));
        Assert.That(Held(), Is.EqualTo(new[] { "standing.Engineering.1" }));
    }

    [Test]
    [Description("If a role stands too high, the others still come, staff hear about it once, and it is given when that is mended.")]
    public async Task RoleTooHigh()
    {
        await OpenChannel();
        await LinkPlayer();
        await MakeRoles();
        var role = Discord.Roles.Single(r => r.Id == _numbers["standing.Engineering.3"]);
        role.Position = 100;
        await SetPoints(Engineering, 200);
        await SetPoints(Medical, 30);
        await Wait();
        Assert.That(Held(), Is.EqualTo(new[] { "standing.Medical.1" }));
        Assert.That(Posts(), Is.Empty);

        await SetPoints(Medical, 31);
        await Wait();
        await Wait(TimeSpan.FromHours(1));
        Assert.That(Faults(), Has.Count.EqualTo(1));

        role.Position = 1;
        await Wait(TimeSpan.FromHours(1));
        Assert.That(Held(), Is.EquivalentTo(new[] { "standing.Engineering.3", "standing.Medical.1" }));
        Assert.That(Posts(), Has.Count.EqualTo(1));
    }

    [Test]
    [Description("Only the main account counts. Another main account brings its own roles, without a post.")]
    public async Task OnlyTheMainAccount()
    {
        await OpenChannel();
        await LinkPlayer();
        var other = new NetUserId(Guid.NewGuid());
        MadeAccounts.Add(other);
        await Do(async () =>
        {
            await Db.UpdatePlayerRecordAsync(other, "StandingOther", IPAddress.Loopback, null);
            var status = await Db.AddDiscordLinkAsync(PlayerDiscord, other, Player, "test", Clock.Now);
            Assert.That(status, Is.EqualTo(ChangeDiscordLinkStatus.Done));
        });
        await MakeRoles();
        await SetPoints(Medical, 100);
        await SetPoints(Engineering, 200, other);
        await Wait();
        Assert.That(Held(), Is.EqualTo(new[] { "standing.Medical.2" }));

        await Do(() => Db.SetMainDiscordLinkAsync(PlayerDiscord, other));
        await Server.WaitPost(() => _ = _standing.Compare(PlayerDiscord));
        await Finish();
        Assert.That(Held(), Is.EqualTo(new[] { "standing.Engineering.3" }));
        Assert.That(Posts(), Is.Empty);
    }

    [Test]
    [Description("Before anybody has made the roles, the bot asks Discord nothing for them.")]
    public async Task WithoutRoles()
    {
        await LinkPlayer();
        await SetPoints(Engineering, 200);
        await Wait();
        Assert.That(Discord.Calls, Does.Not.Contain(nameof(IClerkDiscord.GetMembers)).And.Not.Contain(nameof(IClerkDiscord.GetRoles)));
        Assert.That(await OnServer(() => Db.GetDiscordRolePostsAsync(Player)), Is.Empty);
    }
}
