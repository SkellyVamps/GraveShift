// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Database;
using Content.Shared.GameTicking;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

/// <summary>
/// What the service record tells others: that a record changed, and that the points of a round are final.
/// </summary>
[TestOf(typeof(MeritSystem))]
public sealed class MeritRoundSettledTest : MeritGameTest
{
    private readonly List<(int Round, IReadOnlyDictionary<NetUserId, Dictionary<string, int>> Sums)> _settled = new();
    private readonly List<NetUserId> _changed = new();

    private void OnSettled(int round, IReadOnlyDictionary<NetUserId, Dictionary<string, int>> sums)
    {
        Assert.That(Merits.IsSettling, Is.False, "Whoever listens can compare at once.");
        _settled.Add((round, sums));
    }

    private void OnChanged(NetUserId user) => _changed.Add(user);

    public override async Task DoSetup()
    {
        await base.DoSetup();
        _settled.Clear();
        _changed.Clear();
        await Server.WaitPost(() =>
        {
            Merits.RoundSettled += OnSettled;
            Manager.RecordChanged += OnChanged;
        });
    }

    public override async Task DoTeardown()
    {
        await Server.WaitPost(() =>
        {
            Merits.RoundSettled -= OnSettled;
            Manager.RecordChanged -= OnChanged;
            Manager.BeforeStoreForTest = null;
            Manager.BeforeStatusForTest = null;
        });
        await base.DoTeardown();
    }

    private async Task WidePools()
    {
        await OverrideCVar(Side.Server, MeritCVars.StationPoolPlusPerX, 100);
        await OverrideCVar(Side.Server, MeritCVars.StationPoolMinusPerX, 100);
    }

    [Test]
    [Description("A round that ends and is then restarted gives one signal, without what an antagonist received or what was overturned.")]
    public async Task OneSignalForEachRound()
    {
        await OpenIssuing();
        await WidePools();

        var round = Ticker.RoundId;
        var captain = await PlayerAs(Captain);
        var personnel = await MakeCrew(HeadOfPersonnel);
        var engineer = await MakeCrew(StationEngineer);
        var other = await MakeCrew(StationEngineer);
        var traitor = await MakeCrew(StationEngineer);

        // Of another round, so not part of the sums.
        await Seed(engineer.User, null, 20, roundId: 0);

        Assert.That((await Change(captain, engineer.Mind, Engineering, 3)).Success, Is.True);
        Assert.That((await Change(captain, engineer.Mind, Engineering, -1)).Success, Is.True);
        var (_, _, award) = await Change(captain, other.Mind, Engineering, 2);
        Assert.That((await Overturn(personnel.Mind, award.Id, investigated: true)).Success, Is.True);

        await MakeAntagonist(traitor.Mind);
        Assert.That((await Change(captain, traitor.Mind, Engineering, 3)).Success, Is.True);
        Assert.That(await StoredStanding(traitor.User, Engineering), Is.EqualTo(3));

        // The scoreboard in the middle of a round ends nothing.
        await Server.WaitPost(() => Ticker.ShowRoundEndScoreboard());
        await RunTicksSync(5);
        Assert.That(_settled, Is.Empty);

        await EndRound();
        Assert.That(_settled, Has.Count.EqualTo(1));
        Assert.That(_settled[0].Round, Is.EqualTo(round));
        Assert.That(_settled[0].Sums, Has.Count.EqualTo(1), "Only one account has gained or lost anything in the end.");
        Assert.That(_settled[0].Sums[engineer.User], Is.EqualTo(new Dictionary<string, int> { [Engineering] = 2 }));
        Assert.That(await StoredStanding(traitor.User, Engineering), Is.Zero);

        await Server.WaitPost(() => Ticker.RestartRound());
        await RunTicksSync(10);
        Assert.That(_settled, Has.Count.EqualTo(1), "The restart does its undo again, but gives no second signal.");
        Assert.That(Merits.IsSettling, Is.False);
    }

    [Test]
    [Description("\"Restart now\" has no round end and still gives one signal. It waits for a change that is on its way to the database.")]
    public async Task RestartNow()
    {
        await OpenIssuing();
        await WidePools();

        var round = Ticker.RoundId;
        var captain = await PlayerAs(Captain);
        var engineer = await MakeCrew(StationEngineer);
        var traitor = await MakeCrew(StationEngineer);
        await MakeAntagonist(traitor.Mind);
        Assert.That((await Change(captain, engineer.Mind, Engineering, 2)).Success, Is.True);
        Assert.That((await Change(captain, traitor.Mind, Engineering, 2)).Success, Is.True);

        var gate = new TaskCompletionSource();
        var late = new List<Task<MeritChangeResult>>();
        await Server.WaitPost(() =>
        {
            Manager.BeforeStoreForTest = _ => gate.Task;
            late.Add(Merits.TryChange(captain, engineer.Mind, Engineering, 1, Reason).Done);
            late.Add(Merits.TryChange(captain, traitor.Mind, Engineering, 1, Reason).Done);
        });

        await Server.WaitPost(() => Ticker.RestartRound());
        await RunTicksSync(10);
        Assert.That(_settled, Is.Empty, "Two changes are still on their way.");
        Assert.That(Merits.IsSettling);

        await Server.WaitPost(() =>
        {
            Manager.BeforeStoreForTest = null;
            gate.SetResult();
        });
        await RunTicksSync(10);
        Assert.That((await Task.WhenAll(late)).Select(result => result.Stored), Is.All.True);

        Assert.That(_settled, Has.Count.EqualTo(1));
        Assert.That(_settled[0].Round, Is.EqualTo(round));
        Assert.That(_settled[0].Sums.Keys, Is.EquivalentTo(new[] { engineer.User }));
        Assert.That(_settled[0].Sums[engineer.User][Engineering], Is.EqualTo(3));
        Assert.That(await StoredStanding(traitor.User, Engineering), Is.Zero);
        Assert.That(Merits.IsSettling, Is.False);
    }

    [Test]
    [Description("If the points of an antagonist can't be taken back, there is no signal. The housekeeping says that it failed, and does it later.")]
    public async Task FailedUndo([Values] bool restartNow)
    {
        await OpenIssuing();
        var round = Ticker.RoundId;
        var captain = await PlayerAs(Captain);
        var traitor = await MakeCrew(StationEngineer);
        await MakeAntagonist(traitor.Mind);
        Assert.That((await Change(captain, traitor.Mind, Engineering, 3)).Success, Is.True);

        static bool Expected(string sawmill, Serilog.Events.LogEvent log) => log.RenderMessage().Contains("test: the database is away");

        Pair.ServerLogHandler.JudgeLog += Expected;
        try
        {
            await Server.WaitPost(() => Manager.BeforeStatusForTest = _ => throw new InvalidOperationException("test: the database is away"));
            if (!restartNow)
                await EndRound();
            await Server.WaitPost(() => Ticker.RestartRound());
            await RunTicksSync(10);
            Assert.That(await RunOnServer(() => Merits.RoundStartHousekeeping(round + 1)), Is.Null);
        }
        finally
        {
            await Server.WaitPost(() => Manager.BeforeStatusForTest = null);
            Pair.ServerLogHandler.JudgeLog -= Expected;
        }

        Assert.That(_settled, Is.Empty);
        Assert.That(Merits.IsSettling, Is.False);
        Assert.That(await StoredStanding(traitor.User, Engineering), Is.EqualTo(3));

        Assert.That(await RunOnServer(() => Merits.RoundStartHousekeeping(round + 1)), Is.EqualTo(1));
        Assert.That(await StoredStanding(traitor.User, Engineering), Is.Zero);
    }

    [Test]
    [Description("What a crashed round left over is undone once, when it is asked for at the start of the server and again at the start of the round.")]
    public async Task HousekeepingTwice()
    {
        await OpenIssuing();
        var round = Ticker.RoundId;

        // A round of this server that never came to its end.
        var crashed = await RunOnServer(async () =>
        {
            var server = await Server.ResolveDependency<ServerDbEntryManager>().ServerEntity;
            return await Db.AddNewRound(server);
        });

        await Seed(PlayerUser, null, 10, roundId: crashed);
        await Seed(PlayerUser, null, 5, roundId: crashed, antag: true);
        await Seed(PlayerUser, null, 1, roundId: round, antag: true);
        Assert.That(await StoredStanding(PlayerUser, Engineering), Is.EqualTo(16));

        // Both at the same time first: the second one asks before the first one is done.
        var undone = await RunOnServer(async () =>
        {
            var first = Merits.RoundStartHousekeeping(crashed + 1);
            var second = Merits.RoundStartHousekeeping(crashed + 1);
            return await first + await second;
        });
        var again = await RunOnServer(() => Merits.RoundStartHousekeeping(crashed + 1));
        await RunTicksSync(5);

        var rows = await Rows(PlayerUser);
        using (Assert.EnterMultipleScope())
        {
            // The round that runs has a lower number here, so its marked row was a leftover too.
            Assert.That(undone, Is.EqualTo(2));
            Assert.That(again, Is.Zero);
            Assert.That(await StoredStanding(PlayerUser, Engineering), Is.EqualTo(10));
            Assert.That(await Standing(PlayerUser, Engineering), Is.EqualTo(10));
            Assert.That(rows.Count(row => row.Status == (int) StandingChangeStatus.Undone), Is.EqualTo(2));
        }
    }

    [Test]
    [Description("Every write that changes a record says whose it was, and a write that changed nothing says nothing.")]
    public async Task RecordChanged()
    {
        var gate = Gate.Gates.First(g => g.Exam != null && Gate.NeedsExam(g));
        var exam = gate.Exam!.Value.Id;

        async Task Expect(int count, string what)
        {
            await RunTicksSync(2);
            Assert.That(_changed, Has.Count.EqualTo(count), what);
            Assert.That(_changed, Is.All.EqualTo(PlayerUser));
            _changed.Clear();
        }

        var row = await Seed(PlayerUser, null, 5);
        await Expect(1, "A change.");

        await RunOnServer(() => Manager.SetStatus(PlayerUser, new[] { row.Id }, StandingChangeStatus.Undone, StandingChangeStatus.Applied));
        await Expect(1, "An undo.");
        await RunOnServer(() => Manager.SetStatus(PlayerUser, new[] { row.Id }, StandingChangeStatus.Undone, StandingChangeStatus.Applied));
        await Expect(0, "It was undone already.");

        await RunOnServer(() => Manager.RecordExam(PlayerUser, exam, true, null));
        await Expect(1, "An exam.");
        await RunOnServer(() => Manager.ResetExam(PlayerUser, exam));
        await Expect(1, "An exam that was taken away.");
        await RunOnServer(() => Manager.ResetExam(PlayerUser, exam));
        await Expect(0, "There was no exam to take away.");

        await RunOnServer(() => Manager.Recount(PlayerUser, true));
        await Expect(0, "Nothing was wrong.");
    }

    [Test]
    [Description("The gate can be asked with a record from the database, and gives the same answer as for a player in the game.")]
    public async Task QualifiesFromTheDatabase()
    {
        var gate = Gate.Gates.First(g => g.Exam != null && Gate.NeedsExam(g));
        var exam = gate.Exam!.Value.Id;

        async Task<(bool Memory, bool Database)> Ask()
        {
            return await RunOnServer(async () =>
            {
                var points = await Manager.GetStandingOffline(PlayerUser);
                var exams = (await Manager.GetExamsOffline(PlayerUser)).Where(e => e.Passed).Select(e => e.Exam).ToList();
                return (Gate.Qualifies(PlayerUser, gate), Gate.Qualifies(points, exams, gate));
            });
        }

        Assert.That(await Ask(), Is.EqualTo((false, false)));
        await GivePointsFor(PlayerUser, gate.Job);
        Assert.That(await Ask(), Is.EqualTo((false, false)), "The exam is missing.");
        await RunOnServer(() => Manager.RecordExam(PlayerUser, exam, false, null));
        Assert.That(await Ask(), Is.EqualTo((false, false)), "A failed exam does not count.");
        await RunOnServer(() => Manager.RecordExam(PlayerUser, exam, true, null));
        Assert.That(await Ask(), Is.EqualTo((true, true)));

        var (department, needed) = gate.Points.First();
        await SetPoints(PlayerUser, department, needed - 1);
        Assert.That(await Ask(), Is.EqualTo((false, false)), "One point is missing.");
    }
}
