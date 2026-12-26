// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Database;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

/// <summary>
/// Round trips of the standing points storage through the test database (SQLite): counters, history, the
/// replay after a reversal, rounds worked and the exam records.
/// </summary>
[TestFixture]
public sealed class StandingDatabaseTest : GameTest
{
    // Dirty: these tests count rows, and their rows must not reach other tests. A dirty pair has its
    // service record emptied before it is used again (TestPair.ClearStanding).
    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
        Connected = true,
    };

    private const int Max = 230;
    private const string Engineering = "Engineering";
    private const string Medical = "Medical";

    private const int Applied = (int) StandingChangeStatus.Applied;
    private const int Overturned = (int) StandingChangeStatus.Overturned;
    private const int Voided = (int) StandingChangeStatus.Voided;

    private static readonly DateTime Now = new(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);

    [SidedDependency(Side.Server)] private IServerDbManager _db = default!;

    private NetUserId User => ServerSession!.UserId;

    private async Task<T> RunOnServer<T>(Func<Task<T>> call)
    {
        Task<T> task = null!;
        await Server.WaitPost(() => task = call());
        return await task;
    }

    private StandingChange Change(
        int amount,
        string department = Engineering,
        StandingChangeKind? kind = null,
        int? setValue = null,
        int roundId = 1,
        Guid? author = null)
    {
        return new StandingChange
        {
            ReceiverUserId = User.UserId,
            AuthorUserId = author,
            Department = department,
            Amount = amount,
            SetValue = setValue,
            Kind = (int) (kind ?? StandingMath.KindOf(amount)),
            Status = Applied,
            Reason = "Test",
            AuthorName = "Author",
            AuthorJob = "ChiefEngineer",
            ReceiverName = "Receiver",
            ReceiverJob = "StationEngineer",
            RoundId = roundId,
            IssuedAt = Now,
        };
    }

    private async Task<StandingApplyResult> Apply(StandingChange change, bool refuseNoEffect = false)
    {
        var result = await RunOnServer(() => _db.ApplyStandingChangeAsync(change, Max, refuseNoEffect));
        Assert.That(result, Is.Not.Null, "The test account has no player row.");
        return result!.Value;
    }

    private async Task<int> Points(string department = Engineering)
    {
        var counters = await RunOnServer(() => _db.GetStandingAsync(User));
        return counters.GetValueOrDefault(department);
    }

    private async Task<StandingReplayResult> SetStatus(int id, int status, int? from = null, StandingChange record = null)
    {
        return await RunOnServer(() => _db.SetStandingChangeStatusAsync(new[] { id }, status, from, Max, record));
    }

    private async Task<int> StoredApplied(int id)
    {
        var row = await RunOnServer(() => _db.GetStandingChangeAsync(id));
        Assert.That(row, Is.Not.Null);
        return row!.Applied;
    }

    [Test]
    [Description("A change moves the counter and writes its history row in one call; the limits cut what is applied.")]
    public async Task ApplyMovesTheCounterAndWritesHistory()
    {
        var author = Guid.NewGuid();

        var first = await Apply(Change(10, author: author));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.Stored, Is.True);
            Assert.That(first.Applied, Is.EqualTo(10));
            Assert.That(first.Points, Is.EqualTo(10));
            Assert.That(await Points(), Is.EqualTo(10));
            Assert.That(await Points(Medical), Is.Zero, "A department without a row reads 0.");
        }

        // A deduction larger than the counter stops at 0.
        var second = await Apply(Change(-25, author: author));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(second.Applied, Is.EqualTo(-10));
            Assert.That(second.Points, Is.Zero);
        }

        // An administrator's set row, then an award that the maximum cuts.
        var set = await Apply(Change(0, kind: StandingChangeKind.Admin, setValue: 227));
        var cut = await Apply(Change(10, author: author));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(set.Applied, Is.EqualTo(227));
            Assert.That(cut.Applied, Is.EqualTo(3));
            Assert.That(cut.Points, Is.EqualTo(230));
            Assert.That(await Points(), Is.EqualTo(230));
        }

        // Another department has its own counter.
        await Apply(Change(4, Medical, author: author));
        Assert.That(await Points(Medical), Is.EqualTo(4));
        Assert.That(await Points(), Is.EqualTo(230));

        var history = await RunOnServer(() => _db.GetStandingChangesAsync(User));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(history.Select(h => h.Amount), Is.EqualTo(new[] { 4, 10, 0, -25, 10 }), "Newest first.");
            Assert.That(history.Select(h => h.Applied), Is.EqualTo(new[] { 4, 3, 227, -10, 10 }));
            Assert.That(history[2].SetValue, Is.EqualTo(227));
            Assert.That(history[0].IssuedAt, Is.EqualTo(Now));
            Assert.That(history[0].IssuedAt.Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That(history[0].Reason, Is.EqualTo("Test"));
            Assert.That(history[0].AuthorJob, Is.EqualTo("ChiefEngineer"));
            Assert.That(history[0].ReceiverJob, Is.EqualTo("StationEngineer"));
        }

        var given = await RunOnServer(() => _db.GetStandingChangesGivenAsync(new NetUserId(author), Now - TimeSpan.FromHours(48)));
        var none = await RunOnServer(() => _db.GetStandingChangesGivenAsync(new NetUserId(author), Now + TimeSpan.FromSeconds(1)));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(given, Has.Count.EqualTo(4), "The set row has no author.");
            Assert.That(none, Is.Empty);
        }
    }

    [Test]
    [Description("A change that would move nothing can be refused, and then stores nothing.")]
    public async Task AChangeWithoutEffectCanBeRefused()
    {
        var refused = await Apply(Change(-5), refuseNoEffect: true);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(refused.Stored, Is.False, "A deduction at 0 moves nothing.");
            Assert.That(refused.Points, Is.Zero);
            Assert.That(await RunOnServer(() => _db.GetStandingChangesAsync(User)), Is.Empty);
        }

        await Apply(Change(0, kind: StandingChangeKind.Admin, setValue: Max));

        refused = await Apply(Change(5), refuseNoEffect: true);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(refused.Stored, Is.False, "An award at the maximum moves nothing.");
            Assert.That(refused.Points, Is.EqualTo(Max));
        }

        // A row that moves nothing by nature is stored all the same, and touches no counter.
        var move = Change(0, Medical, StandingChangeKind.JobChange);
        move.JobFrom = "StationEngineer";
        move.JobTo = "MedicalDoctor";
        var stored = await Apply(move, refuseNoEffect: true);

        var counters = await RunOnServer(() => _db.GetStandingAsync(User));
        var row = await RunOnServer(() => _db.GetStandingChangeAsync(stored.Id!.Value));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(stored.Stored, Is.True);
            Assert.That(counters.ContainsKey(Medical), Is.False);
            Assert.That(row!.JobFrom, Is.EqualTo("StationEngineer"));
            Assert.That(row.JobTo, Is.EqualTo("MedicalDoctor"));
        }
    }

    [Test]
    [Description("An account without a player row gets nothing stored.")]
    public async Task AnUnknownAccountStoresNothing()
    {
        var stranger = Guid.NewGuid();
        var change = Change(5);
        change.ReceiverUserId = stranger;

        var result = await RunOnServer(() => _db.ApplyStandingChangeAsync(change, Max));
        var rounds = await RunOnServer(() => _db.AddStandingJobRoundAsync(new NetUserId(stranger), "Captain", 1));
        var exam = await RunOnServer(() => _db.RecordStandingExamAsync(new NetUserId(stranger), MeritMath.ExamId, true, "8/10", Now));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result, Is.Null);
            Assert.That(rounds, Is.Null);
            Assert.That(exam, Is.Null);
        }
    }

    [Test]
    [Description("Counter 0; award +10; deduction -8; reverse the award, then the deduction. The result is 0, not 8.")]
    public async Task ReversingAnAwardThenADeductionReplaysToZero()
    {
        var award = await Apply(Change(10));
        var deduction = await Apply(Change(-8));
        Assert.That(await Points(), Is.EqualTo(2));

        var overturn = Change(0, kind: StandingChangeKind.Overturn);
        overturn.RelatedId = award.Id;

        var result = await SetStatus(award.Id!.Value, Overturned, Applied, overturn);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Changed, Is.EqualTo(new[] { award.Id!.Value }));
            Assert.That(result.Counters, Is.EqualTo(new[] { (User.UserId, Engineering, 0) }));
            Assert.That(result.RecordId, Is.Not.Null, "The overturn's own history row is stored in the same save.");
            Assert.That(await Points(), Is.Zero);
            Assert.That(await StoredApplied(deduction.Id!.Value), Is.Zero, "The deduction is rewritten: it moves nothing now.");
            Assert.That(await StoredApplied(award.Id!.Value), Is.EqualTo(10),
                "The overturned award keeps what it moved: it still counts against its author's limits.");
        }

        var record = await RunOnServer(() => _db.GetStandingChangeAsync(result.RecordId!.Value));
        Assert.That(record!.RelatedId, Is.EqualTo(award.Id));

        // Overturning the same decision again changes nothing and writes no second record.
        var again = await SetStatus(award.Id!.Value, Overturned, Applied, overturn);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(again.Changed, Is.Empty);
            Assert.That(again.RecordId, Is.Null);
            Assert.That(await RunOnServer(() => _db.GetStandingChangesAsync(User)), Has.Count.EqualTo(3));
        }

        await SetStatus(deduction.Id!.Value, Overturned, Applied);
        Assert.That(await Points(), Is.Zero);
    }

    [Test]
    [Description("Counter 230; deduction -10; award +10; reverse the deduction, then the award. The result is 230, not 220.")]
    public async Task ReversingADeductionThenAnAwardReplaysToTheMaximum()
    {
        await Apply(Change(0, kind: StandingChangeKind.Admin, setValue: Max));
        var deduction = await Apply(Change(-10));
        var award = await Apply(Change(10));
        Assert.That(await Points(), Is.EqualTo(Max));

        await SetStatus(deduction.Id!.Value, Overturned, Applied);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Points(), Is.EqualTo(Max));
            Assert.That(await StoredApplied(award.Id!.Value), Is.Zero, "The award finds a full counter now.");
        }

        await SetStatus(award.Id!.Value, Overturned, Applied);
        Assert.That(await Points(), Is.EqualTo(Max));
    }

    [Test]
    [Description("Voiding a row and restoring it neither creates nor destroys points, and only its own counter is replayed.")]
    public async Task VoidAndRestoreReplayTheCounter()
    {
        await Apply(Change(20));
        var second = await Apply(Change(15));
        await Apply(Change(-30));
        await Apply(Change(6, Medical));
        Assert.That(await Points(), Is.EqualTo(5));

        var voided = await SetStatus(second.Id!.Value, Voided);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(voided.Counters, Is.EqualTo(new[] { (User.UserId, Engineering, 0) }));
            Assert.That(await Points(), Is.Zero, "Without the second award the deduction empties the counter.");
            Assert.That(await Points(Medical), Is.EqualTo(6));
        }

        // A restore that names the wrong present status changes nothing.
        var wrong = await SetStatus(second.Id!.Value, Applied, Overturned);
        Assert.That(wrong.Changed, Is.Empty);
        Assert.That(await Points(), Is.Zero);

        var restored = await SetStatus(second.Id!.Value, Applied, Voided);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(restored.Changed, Has.Count.EqualTo(1));
            Assert.That(await Points(), Is.EqualTo(5));
        }

        var unknown = await SetStatus(int.MaxValue, Voided);
        Assert.That(unknown.Changed, Is.Empty);
    }

    [Test]
    [Description("A recount reports nothing for counters that agree with their history.")]
    public async Task RecountAgreesWithTheStoredCounters()
    {
        await Apply(Change(20));
        var second = await Apply(Change(-5));
        await Apply(Change(6, Medical));
        await SetStatus(second.Id!.Value, Voided);

        var differences = await RunOnServer(() => _db.RecountStandingAsync(User, Max, true));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(differences, Is.Empty);
            Assert.That(await Points(), Is.EqualTo(20));
            Assert.That(await Points(Medical), Is.EqualTo(6));
        }

        // Under a lower maximum the same history replays to less: reported, and stored only when asked.
        var lower = await RunOnServer(() => _db.RecountStandingAsync(User, 10, false));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(lower, Is.EqualTo(new[] { (Engineering, 20, 10) }));
            Assert.That(await Points(), Is.EqualTo(20), "A recount that only reports stores nothing.");
        }

        await RunOnServer(() => _db.RecountStandingAsync(User, 10, true));
        Assert.That(await Points(), Is.EqualTo(10));
    }

    [Test]
    [Description("Only marked rows of older rounds of this server that still count are left to undo after a crash.")]
    public async Task StaleMarkedRowsAreFoundPerServer()
    {
        var mine = await RunOnServer(() => _db.AddOrGetServer("standing-test-a"));
        var other = await RunOnServer(() => _db.AddOrGetServer("standing-test-b"));

        var oldRound = await RunOnServer(() => _db.AddNewRound(mine));
        var otherRound = await RunOnServer(() => _db.AddNewRound(other));
        var currentRound = await RunOnServer(() => _db.AddNewRound(mine));

        StandingChange Marked(int roundId, bool antag, bool authorAntag)
        {
            var change = Change(1, roundId: roundId);
            change.Antag = antag;
            change.AuthorAntag = authorAntag;
            return change;
        }

        var received = await Apply(Marked(oldRound, true, false));
        var given = await Apply(Marked(oldRound, false, true));
        await Apply(Marked(oldRound, false, false));
        var undone = await Apply(Marked(oldRound, true, false));
        await Apply(Marked(otherRound, true, false));
        await Apply(Marked(currentRound, true, false));
        await Apply(Marked(987654, true, false));

        await SetStatus(undone.Id!.Value, (int) StandingChangeStatus.Undone);

        var stale = await RunOnServer(() => _db.GetStaleMarkedStandingChangesAsync(mine.Id, currentRound));
        Assert.That(stale.Select(s => s.Id), Is.EqualTo(new[] { received.Id!.Value, given.Id!.Value }));
    }

    [Test]
    [Description("A round worked in a job is counted once per round and job.")]
    public async Task JobRoundsCountOncePerRound()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await RunOnServer(() => _db.AddStandingJobRoundAsync(User, "Captain", 5)), Is.EqualTo(1));
            Assert.That(await RunOnServer(() => _db.AddStandingJobRoundAsync(User, "Captain", 5)), Is.EqualTo(1),
                "The same round is not counted twice.");
            Assert.That(await RunOnServer(() => _db.AddStandingJobRoundAsync(User, "Captain", 6)), Is.EqualTo(2));
            Assert.That(await RunOnServer(() => _db.AddStandingJobRoundAsync(User, "Warden", 6)), Is.EqualTo(1));
        }

        var rounds = await RunOnServer(() => _db.GetStandingJobRoundsAsync(User));
        Assert.That(rounds, Is.EquivalentTo(new Dictionary<string, int> { ["Captain"] = 2, ["Warden"] = 1 }));
    }

    [Test]
    [Description("A fail keeps its time for the retry wait; a pass is permanent; an administrator can clear the record.")]
    public async Task ExamRecordKeepsFailTimeAndAPermanentPass()
    {
        Assert.That(await ExamRecord(), Is.Null, "No attempt yet.");

        var failed = await RunOnServer(() => _db.RecordStandingExamAsync(User, MeritMath.ExamId, false, "5/10", Now));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(failed, Is.Not.Null);
            Assert.That(failed!.Passed, Is.False);
            Assert.That(failed.LastFailedAt, Is.EqualTo(Now));
            Assert.That(failed.Attempts, Is.EqualTo(1));
        }

        var later = Now + TimeSpan.FromMinutes(31);
        await RunOnServer(() => _db.RecordStandingExamAsync(User, MeritMath.ExamId, false, "7/10", later));

        var read = await ExamRecord();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(read!.LastFailedAt, Is.EqualTo(later), "The newest fail sets the wait.");
            Assert.That(read.LastFailedAt!.Value.Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That(read.Attempts, Is.EqualTo(2));
            Assert.That(read.PassedAt, Is.Null);
        }

        var passedAt = later + TimeSpan.FromMinutes(31);
        await RunOnServer(() => _db.RecordStandingExamAsync(User, MeritMath.ExamId, true, "8/10", passedAt));

        // Neither a later fail nor a second pass changes a pass.
        await RunOnServer(() => _db.RecordStandingExamAsync(User, MeritMath.ExamId, false, "0/10", passedAt + TimeSpan.FromHours(1)));
        await RunOnServer(() => _db.RecordStandingExamAsync(User, MeritMath.ExamId, true, "admin", passedAt + TimeSpan.FromHours(2)));

        read = await ExamRecord();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(read!.Passed, Is.True);
            Assert.That(read.PassedAt, Is.EqualTo(passedAt));
            Assert.That(read.PassedNote, Is.EqualTo("8/10"));
            Assert.That(read.LastFailedAt, Is.EqualTo(later));
            Assert.That(read.Attempts, Is.EqualTo(5));
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await RunOnServer(() => _db.ResetStandingExamAsync(User, MeritMath.ExamId)), Is.True);
            Assert.That(await ExamRecord(), Is.Null);
            Assert.That(await RunOnServer(() => _db.ResetStandingExamAsync(User, MeritMath.ExamId)), Is.False);
        }
    }

    [Test]
    [Description("Every exam has its own row: attempts, passes, fails and a reset of one leave the others alone.")]
    public async Task ExamRecordsAreKeptPerExam()
    {
        await RunOnServer(() => _db.RecordStandingExamAsync(User, MeritMath.ExamId, true, "8/10", Now));
        await RunOnServer(() => _db.RecordStandingExamAsync(User, "Security", false, "3/10", Now));

        var command = await ExamRecord();
        var security = await ExamRecord("Security");
        var passers = await RunOnServer(() => _db.GetStandingExamPassersAsync(default));
        using (Assert.EnterMultipleScope())
        {
            Assert.That((command!.Passed, command.Attempts, command.LastFailedAt), Is.EqualTo((true, 1, (DateTime?) null)));
            Assert.That((security!.Passed, security.Attempts, security.LastFailedAt), Is.EqualTo((false, 1, (DateTime?) Now)));
            Assert.That(passers, Is.EqualTo(new[] { (User.UserId, MeritMath.ExamId) }));
        }

        Assert.That(await RunOnServer(() => _db.ResetStandingExamAsync(User, "Security")), Is.True);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await ExamRecord("Security"), Is.Null);
            Assert.That((await ExamRecord())?.Passed, Is.True);
        }
    }

    private async Task<StandingExam> ExamRecord(string exam = MeritMath.ExamId)
    {
        var records = await RunOnServer(() => _db.GetStandingExamsAsync(User, default));
        return records.SingleOrDefault(record => record.Exam == exam);
    }
}
