// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading;
using System.Threading.Tasks;
using Robust.Shared.Network;

namespace Content.Server.Database;

// GraveShift: storage of standing points (counters, history, rounds worked, exams).
public partial interface IServerDbManager
{
    Task<Dictionary<string, int>> GetStandingAsync(NetUserId user, CancellationToken cancel = default);

    Task<List<StandingChange>> GetStandingChangesAsync(NetUserId receiver, CancellationToken cancel = default);

    Task<List<StandingChange>> GetStandingChangesGivenAsync(
        NetUserId author,
        DateTime since,
        CancellationToken cancel = default);

    Task<StandingChange?> GetStandingChangeAsync(int id);

    Task<List<StandingChange>> GetStaleMarkedStandingChangesAsync(int serverId, int currentRoundId);

    /// <summary>
    /// What the changes of one round that still count have moved, for each account and department.
    /// </summary>
    Task<List<(Guid User, string Department, int Sum)>> GetStandingRoundSumsAsync(int roundId);

    Task<StandingApplyResult?> ApplyStandingChangeAsync(StandingChange change, int max, bool refuseNoEffect = false);

    Task<StandingReplayResult> SetStandingChangeStatusAsync(
        IReadOnlyCollection<int> ids,
        int status,
        int? fromStatus,
        int max,
        StandingChange? record = null);

    Task<List<(string Department, int Stored, int Replayed)>> RecountStandingAsync(NetUserId user, int max, bool fix);

    Task<Dictionary<string, int>> GetStandingJobRoundsAsync(NetUserId user, CancellationToken cancel = default);

    Task<int?> AddStandingJobRoundAsync(NetUserId user, string job, int roundId);

    Task<List<StandingExam>> GetStandingExamsAsync(NetUserId user, CancellationToken cancel = default);

    Task<StandingExam?> RecordStandingExamAsync(
        NetUserId user,
        string exam,
        bool passed,
        string? note,
        DateTime atUtc);

    Task<bool> ResetStandingExamAsync(NetUserId user, string exam);

    Task MarkStandingChangesAsync(IReadOnlyCollection<int> ids);

    Task ClearStandingChangeMarksAsync(IReadOnlyCollection<int> ids);

    Task<List<(Guid Author, Guid Receiver, int Sum)>> GetStandingPairSumsAsync(
        DateTime since,
        int min,
        int take,
        CancellationToken cancel = default);

    Task<List<(Guid User, string Department, int Points)>> GetStandingCountersAllAsync(CancellationToken cancel = default);

    Task<List<(Guid User, string Exam)>> GetStandingExamPassersAsync(CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<Dictionary<string, int>> GetStandingAsync(NetUserId user, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetStandingAsync(user, cancel));
    }

    public Task<List<StandingChange>> GetStandingChangesAsync(NetUserId receiver, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetStandingChangesAsync(receiver, cancel));
    }

    public Task<List<StandingChange>> GetStandingChangesGivenAsync(
        NetUserId author,
        DateTime since,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetStandingChangesGivenAsync(author, since, cancel));
    }

    public Task<StandingChange?> GetStandingChangeAsync(int id)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetStandingChangeAsync(id));
    }

    public Task<List<StandingChange>> GetStaleMarkedStandingChangesAsync(int serverId, int currentRoundId)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetStaleMarkedStandingChangesAsync(serverId, currentRoundId));
    }

    public Task<List<(Guid User, string Department, int Sum)>> GetStandingRoundSumsAsync(int roundId)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetStandingRoundSumsAsync(roundId));
    }

    public Task<StandingApplyResult?> ApplyStandingChangeAsync(StandingChange change, int max, bool refuseNoEffect = false)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.ApplyStandingChangeAsync(change, max, refuseNoEffect));
    }

    public Task<StandingReplayResult> SetStandingChangeStatusAsync(
        IReadOnlyCollection<int> ids,
        int status,
        int? fromStatus,
        int max,
        StandingChange? record = null)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetStandingChangeStatusAsync(ids, status, fromStatus, max, record));
    }

    public Task<List<(string Department, int Stored, int Replayed)>> RecountStandingAsync(NetUserId user, int max, bool fix)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.RecountStandingAsync(user, max, fix));
    }

    public Task<Dictionary<string, int>> GetStandingJobRoundsAsync(NetUserId user, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetStandingJobRoundsAsync(user, cancel));
    }

    public Task<int?> AddStandingJobRoundAsync(NetUserId user, string job, int roundId)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddStandingJobRoundAsync(user, job, roundId));
    }

    public Task<List<StandingExam>> GetStandingExamsAsync(NetUserId user, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetStandingExamsAsync(user, cancel));
    }

    public Task<StandingExam?> RecordStandingExamAsync(
        NetUserId user,
        string exam,
        bool passed,
        string? note,
        DateTime atUtc)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.RecordStandingExamAsync(user, exam, passed, note, atUtc));
    }

    public Task<bool> ResetStandingExamAsync(NetUserId user, string exam)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.ResetStandingExamAsync(user, exam));
    }

    public Task MarkStandingChangesAsync(IReadOnlyCollection<int> ids)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.MarkStandingChangesAsync(ids));
    }

    public Task ClearStandingChangeMarksAsync(IReadOnlyCollection<int> ids)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.ClearStandingChangeMarksAsync(ids));
    }

    public Task<List<(Guid Author, Guid Receiver, int Sum)>> GetStandingPairSumsAsync(
        DateTime since,
        int min,
        int take,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetStandingPairSumsAsync(since, min, take, cancel));
    }

    public Task<List<(Guid User, string Department, int Points)>> GetStandingCountersAllAsync(CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetStandingCountersAllAsync(cancel));
    }

    public Task<List<(Guid User, string Exam)>> GetStandingExamPassersAsync(CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetStandingExamPassersAsync(cancel));
    }
}
