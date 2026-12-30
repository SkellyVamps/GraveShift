// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Goobstation.Shared._GraveShift.Merits;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

/// <summary>
/// What storing a standing change did.
/// </summary>
/// <param name="Id">The id of the new history row. Null when nothing was stored.</param>
/// <param name="Applied">What the change moved the counter by.</param>
/// <param name="Points">The counter afterwards.</param>
public readonly record struct StandingApplyResult(int? Id, int Applied, int Points)
{
    public bool Stored => Id != null;
}

/// <summary>
/// What a reversal or a restore did.
/// </summary>
/// <param name="Changed">The ids whose status changed.</param>
/// <param name="Counters">Every counter that was replayed, with its new value.</param>
/// <param name="RecordId">The id of the row that records the reversal, if one was asked for and stored.</param>
public sealed record StandingReplayResult(
    List<int> Changed,
    List<(Guid User, string Department, int Points)> Counters,
    int? RecordId);

// GraveShift: storage of standing points (counters, history, rounds worked, exams).
public abstract partial class ServerDbBase
{
    private const int StandingApplied = (int) StandingChangeStatus.Applied;

    /// <summary>
    /// How often a write is tried again after another writer got in first (the first insert of a counter, or
    /// the check on its points).
    /// </summary>
    private const int StandingRetries = 1;

    #region Reading

    /// <summary>
    /// The counters of an account. A department without a row reads 0.
    /// </summary>
    public async Task<Dictionary<string, int>> GetStandingAsync(NetUserId user, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.StandingCounter
            .AsNoTracking()
            .Where(c => c.PlayerUserId == user.UserId)
            .ToDictionaryAsync(c => c.Department, c => c.Points, cancel);
    }

    /// <summary>
    /// The history an account received, newest first.
    /// </summary>
    public async Task<List<StandingChange>> GetStandingChangesAsync(NetUserId receiver, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);

        var list = await db.DbContext.StandingChange
            .AsNoTracking()
            .Where(e => e.ReceiverUserId == receiver.UserId)
            .OrderByDescending(e => e.Id)
            .ToListAsync(cancel);

        NormalizeStandingChanges(list);
        return list;
    }

    /// <summary>
    /// The rows an account made for others since a time, newest first.
    /// </summary>
    public async Task<List<StandingChange>> GetStandingChangesGivenAsync(
        NetUserId author,
        DateTime since,
        CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);

        var list = await db.DbContext.StandingChange
            .AsNoTracking()
            .Where(e => e.AuthorUserId == author.UserId && e.IssuedAt >= since)
            .OrderByDescending(e => e.Id)
            .ToListAsync(cancel);

        NormalizeStandingChanges(list);
        return list;
    }

    public async Task<StandingChange?> GetStandingChangeAsync(int id)
    {
        await using var db = await GetDb();

        var row = await db.DbContext.StandingChange
            .AsNoTracking()
            .SingleOrDefaultAsync(e => e.Id == id);

        if (row != null)
            row.IssuedAt = NormalizeDatabaseTime(row.IssuedAt);

        return row;
    }

    /// <summary>
    /// Rows of older rounds of this server that still count although they carry an antagonist mark: what a
    /// crashed round left to undo. Rows of other servers, of the current or a later round, and rows without
    /// a round row are left out.
    /// </summary>
    public async Task<List<StandingChange>> GetStaleMarkedStandingChangesAsync(int serverId, int currentRoundId)
    {
        await using var db = await GetDb();

        var list = await db.DbContext.StandingChange
            .AsNoTracking()
            .Where(e => e.Status == StandingApplied
                        && (e.Antag || e.AuthorAntag)
                        && e.RoundId < currentRoundId
                        && db.DbContext.Round.Any(r => r.Id == e.RoundId && r.ServerId == serverId))
            .OrderBy(e => e.Id)
            .ToListAsync();

        NormalizeStandingChanges(list);
        return list;
    }

    /// <summary>
    /// What the changes of one round that still count have moved, for each account and department. Sums of 0 are left out.
    /// </summary>
    public async Task<List<(Guid User, string Department, int Sum)>> GetStandingRoundSumsAsync(int roundId)
    {
        await using var db = await GetDb();

        var sums = await db.DbContext.StandingChange
            .AsNoTracking()
            .Where(e => e.RoundId == roundId && e.Status == StandingApplied && e.Applied != 0)
            .GroupBy(e => new { e.ReceiverUserId, e.Department })
            .Select(g => new { g.Key.ReceiverUserId, g.Key.Department, Sum = g.Sum(e => e.Applied) })
            .Where(e => e.Sum != 0)
            .ToListAsync();

        return sums.Select(e => (e.ReceiverUserId, e.Department, e.Sum)).ToList();
    }

    #endregion

    #region Writing

    /// <summary>
    /// Stores a change and moves the counter in one save: the counter is read, limited to 0..max, and written
    /// together with the new history row. A row that moves nothing by nature (amount 0 and no set value, such
    /// as a job change) is stored without touching a counter.
    /// </summary>
    /// <param name="change">The row. Its <see cref="StandingChange.Applied"/> is worked out here.</param>
    /// <param name="max">The highest value of a counter.</param>
    /// <param name="refuseNoEffect">
    /// Store nothing when a change that asks for points would move none (an award at the maximum, a deduction
    /// at 0).
    /// </param>
    /// <returns>Null when the receiver has no player row.</returns>
    public async Task<StandingApplyResult?> ApplyStandingChangeAsync(StandingChange change, int max, bool refuseNoEffect)
    {
        await using var db = await GetDb();

        // Checked first on purpose: a failed insert is logged at Error level by Entity Framework itself.
        if (!await db.DbContext.Player.AnyAsync(p => p.UserId == change.ReceiverUserId))
            return null;

        var moves = change.Amount != 0 || change.SetValue != null;

        for (var attempt = 0; ; attempt++)
        {
            var counter = await db.DbContext.StandingCounter
                .SingleOrDefaultAsync(c => c.PlayerUserId == change.ReceiverUserId && c.Department == change.Department);

            var points = counter?.Points ?? 0;
            var applied = 0;

            if (moves)
            {
                applied = StandingMath.Applied(points, new StandingRow(change.Amount, change.SetValue, StandingChangeStatus.Applied), max);

                // A set row that changes nothing is still a record of the decision, so only asked amounts
                // are refused.
                if (applied == 0 && refuseNoEffect && change.SetValue == null)
                    return new StandingApplyResult(null, 0, points);

                if (counter == null)
                {
                    counter = new StandingCounter
                    {
                        PlayerUserId = change.ReceiverUserId,
                        Department = change.Department,
                    };
                    db.DbContext.StandingCounter.Add(counter);
                }

                points += applied;
                counter.Points = points;
            }

            // The caller keeps its own object for its cache. A copy is stored, so the context never tracks
            // the caller's object.
            var row = CopyStandingChange(change);
            row.Applied = applied;
            db.DbContext.StandingChange.Add(row);

            try
            {
                await db.DbContext.SaveChangesAsync();
                return new StandingApplyResult(row.Id, applied, points);
            }
            catch (DbUpdateException) when (attempt < StandingRetries)
            {
                // Another writer created the counter or moved it in between. Read again and try once more.
                db.DbContext.ChangeTracker.Clear();
            }
        }
    }

    /// <summary>
    /// A reversal or a restore: sets the status of rows, then replays every counter those rows belong to and
    /// rewrites what the later rows moved, in one save.
    /// </summary>
    /// <param name="ids">The rows to change.</param>
    /// <param name="status">The new StandingChangeStatus value.</param>
    /// <param name="fromStatus">If given, only rows that have this status now are changed.</param>
    /// <param name="max">The highest value of a counter.</param>
    /// <param name="record">
    /// A row to store in the same save (the history line of an overturn). Left out when no row changed.
    /// </param>
    public async Task<StandingReplayResult> SetStandingChangeStatusAsync(
        IReadOnlyCollection<int> ids,
        int status,
        int? fromStatus,
        int max,
        StandingChange? record)
    {
        await using var db = await GetDb();

        var wanted = ids.Distinct().ToList();

        for (var attempt = 0; ; attempt++)
        {
            var changed = new List<int>();
            var counters = new List<(Guid User, string Department, int Points)>();

            var rows = await db.DbContext.StandingChange
                .Where(e => wanted.Contains(e.Id))
                .OrderBy(e => e.Id)
                .ToListAsync();

            var touched = new HashSet<(Guid User, string Department)>();
            foreach (var row in rows)
            {
                if (row.Status == status || fromStatus != null && row.Status != fromStatus)
                    continue;

                row.Status = status;
                changed.Add(row.Id);
                touched.Add((row.ReceiverUserId, row.Department));
            }

            if (changed.Count == 0)
                return new StandingReplayResult(changed, counters, null);

            foreach (var (user, department) in touched)
            {
                counters.Add((user, department, await ReplayStandingCounter(db.DbContext, user, department, max)));
            }

            StandingChange? stored = null;
            if (record != null)
            {
                stored = CopyStandingChange(record);
                db.DbContext.StandingChange.Add(stored);
            }

            try
            {
                await db.DbContext.SaveChangesAsync();
                return new StandingReplayResult(changed, counters, stored?.Id);
            }
            catch (DbUpdateException) when (attempt < StandingRetries)
            {
                db.DbContext.ChangeTracker.Clear();
            }
        }
    }

    /// <summary>
    /// Replays every counter of an account and reports each one whose stored value differs from the replay.
    /// </summary>
    /// <param name="fix">Whether to store the replayed values (and what each row moved).</param>
    public async Task<List<(string Department, int Stored, int Replayed)>> RecountStandingAsync(
        NetUserId user,
        int max,
        bool fix)
    {
        await using var db = await GetDb();

        for (var attempt = 0; ; attempt++)
        {
            var stored = await db.DbContext.StandingCounter
                .AsNoTracking()
                .Where(c => c.PlayerUserId == user.UserId)
                .ToDictionaryAsync(c => c.Department, c => c.Points);

            var departments = await db.DbContext.StandingChange
                .AsNoTracking()
                .Where(e => e.ReceiverUserId == user.UserId)
                .Select(e => e.Department)
                .Distinct()
                .ToListAsync();

            var differences = new List<(string Department, int Stored, int Replayed)>();
            foreach (var department in departments.Union(stored.Keys).OrderBy(d => d, StringComparer.Ordinal))
            {
                var replayed = await ReplayStandingCounter(db.DbContext, user.UserId, department, max);
                var was = stored.GetValueOrDefault(department);

                if (was != replayed)
                    differences.Add((department, was, replayed));
            }

            if (!fix)
            {
                db.DbContext.ChangeTracker.Clear();
                return differences;
            }

            try
            {
                await db.DbContext.SaveChangesAsync();
                return differences;
            }
            catch (DbUpdateException) when (attempt < StandingRetries)
            {
                db.DbContext.ChangeTracker.Clear();
            }
        }
    }

    /// <summary>
    /// Walks one account's rows of one department in id order and writes the result to the tracked counter
    /// and what each row moved to the tracked rows. Nothing is saved here. Rows already tracked keep the
    /// status the caller just gave them.
    /// </summary>
    private static async Task<int> ReplayStandingCounter(ServerDbContext context, Guid user, string department, int max)
    {
        var rows = await context.StandingChange
            .Where(e => e.ReceiverUserId == user && e.Department == department)
            .OrderBy(e => e.Id)
            .ToListAsync();

        var walk = new List<StandingRow>(rows.Count);
        foreach (var row in rows)
        {
            walk.Add(new StandingRow(row.Amount, row.SetValue, (StandingChangeStatus) row.Status));
        }

        var applied = new List<int?>(rows.Count);
        var points = StandingMath.Replay(walk, max, applied);

        for (var i = 0; i < rows.Count; i++)
        {
            // A row that took no part keeps what it moved when it was made: an overturned decision still
            // counts against its author's limits.
            if (applied[i] is { } moved && rows[i].Applied != moved)
                rows[i].Applied = moved;
        }

        var counter = await context.StandingCounter
            .SingleOrDefaultAsync(c => c.PlayerUserId == user && c.Department == department);

        if (counter == null)
        {
            if (points == 0)
                return points;

            counter = new StandingCounter { PlayerUserId = user, Department = department };
            context.StandingCounter.Add(counter);
        }

        if (counter.Points != points)
            counter.Points = points;

        return points;
    }

    private static StandingChange CopyStandingChange(StandingChange change)
    {
        return new StandingChange
        {
            ReceiverUserId = change.ReceiverUserId,
            AuthorUserId = change.AuthorUserId,
            Department = change.Department,
            Amount = change.Amount,
            SetValue = change.SetValue,
            Applied = change.Applied,
            Kind = change.Kind,
            Status = change.Status,
            Antag = change.Antag,
            AuthorAntag = change.AuthorAntag,
            RelatedId = change.RelatedId,
            JobFrom = change.JobFrom,
            JobTo = change.JobTo,
            Reason = change.Reason,
            AuthorName = change.AuthorName,
            AuthorJob = change.AuthorJob,
            ReceiverName = change.ReceiverName,
            ReceiverJob = change.ReceiverJob,
            RoundId = change.RoundId,
            IssuedAt = change.IssuedAt,
        };
    }

    private void NormalizeStandingChanges(List<StandingChange> rows)
    {
        foreach (var row in rows)
        {
            row.IssuedAt = NormalizeDatabaseTime(row.IssuedAt);
        }
    }

    #endregion

    #region Rounds worked

    /// <summary>
    /// The rounds an account has worked, per job.
    /// </summary>
    public async Task<Dictionary<string, int>> GetStandingJobRoundsAsync(NetUserId user, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.StandingJobRounds
            .AsNoTracking()
            .Where(j => j.PlayerUserId == user.UserId)
            .ToDictionaryAsync(j => j.Job, j => j.Rounds, cancel);
    }

    /// <summary>
    /// Counts one round worked in a job, at most once per round and job.
    /// </summary>
    /// <returns>The rounds worked in that job afterwards. Null when the account has no player row.</returns>
    public async Task<int?> AddStandingJobRoundAsync(NetUserId user, string job, int roundId)
    {
        await using var db = await GetDb();

        if (!await db.DbContext.Player.AnyAsync(p => p.UserId == user.UserId))
            return null;

        for (var attempt = 0; ; attempt++)
        {
            var row = await db.DbContext.StandingJobRounds
                .SingleOrDefaultAsync(j => j.PlayerUserId == user.UserId && j.Job == job);

            if (row == null)
            {
                row = new StandingJobRounds { PlayerUserId = user.UserId, Job = job, Rounds = 1, LastRoundId = roundId };
                db.DbContext.StandingJobRounds.Add(row);
            }
            else if (row.LastRoundId == roundId)
            {
                return row.Rounds;
            }
            else
            {
                row.Rounds++;
                row.LastRoundId = roundId;
            }

            try
            {
                await db.DbContext.SaveChangesAsync();
                return row.Rounds;
            }
            catch (DbUpdateException) when (attempt < StandingRetries)
            {
                db.DbContext.ChangeTracker.Clear();
            }
        }
    }

    #endregion

    #region Exams

    /// <summary>
    /// The exam records of an account: one per exam it has handed in.
    /// </summary>
    public async Task<List<StandingExam>> GetStandingExamsAsync(NetUserId user, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);

        var rows = await db.DbContext.StandingExam
            .AsNoTracking()
            .Where(e => e.PlayerUserId == user.UserId)
            .ToListAsync(cancel);

        foreach (var row in rows)
        {
            NormalizeStandingExam(row);
        }

        return rows;
    }

    /// <summary>
    /// Stores the result of an exam attempt. A pass is permanent: a later fail never clears it. A fail
    /// keeps its time, for the retry wait.
    /// </summary>
    /// <param name="note">Kept with a pass: the score, or who marked it as passed.</param>
    /// <returns>The record of that exam afterwards. Null when the account has no player row.</returns>
    public async Task<StandingExam?> RecordStandingExamAsync(
        NetUserId user,
        string exam,
        bool passed,
        string? note,
        DateTime atUtc)
    {
        await using var db = await GetDb();

        if (!await db.DbContext.Player.AnyAsync(p => p.UserId == user.UserId))
            return null;

        for (var attempt = 0; ; attempt++)
        {
            var row = await db.DbContext.StandingExam
                .SingleOrDefaultAsync(e => e.PlayerUserId == user.UserId && e.Exam == exam);

            if (row == null)
            {
                row = new StandingExam { PlayerUserId = user.UserId, Exam = exam };
                db.DbContext.StandingExam.Add(row);
            }

            row.Attempts++;

            if (passed)
            {
                if (!row.Passed)
                {
                    row.Passed = true;
                    row.PassedAt = atUtc;
                    row.PassedNote = note;
                }
            }
            else if (!row.Passed)
            {
                row.LastFailedAt = atUtc;
            }

            try
            {
                await db.DbContext.SaveChangesAsync();
                NormalizeStandingExam(row);
                return row;
            }
            catch (DbUpdateException) when (attempt < StandingRetries)
            {
                db.DbContext.ChangeTracker.Clear();
            }
        }
    }

    /// <summary>
    /// Removes the record of one exam of an account, pass and fails alike, so that it may sit that exam again
    /// at once. For administrators.
    /// </summary>
    /// <returns>False when there was nothing to remove.</returns>
    public async Task<bool> ResetStandingExamAsync(NetUserId user, string exam)
    {
        await using var db = await GetDb();

        var removed = await db.DbContext.StandingExam
            .Where(e => e.PlayerUserId == user.UserId && e.Exam == exam)
            .ExecuteDeleteAsync();

        return removed > 0;
    }

    private void NormalizeStandingExam(StandingExam? row)
    {
        if (row == null)
            return;

        if (row.PassedAt is { } passed)
            row.PassedAt = NormalizeDatabaseTime(passed);

        if (row.LastFailedAt is { } failed)
            row.LastFailedAt = NormalizeDatabaseTime(failed);
    }

    #endregion

    #region Administration

    /// <summary>
    /// Sets the mark "to be undone because of the receiver" on rows: an account that became an antagonist
    /// after it had received them. Only the mark changes.
    /// </summary>
    public async Task MarkStandingChangesAsync(IReadOnlyCollection<int> ids)
    {
        if (ids.Count == 0)
            return;

        await using var db = await GetDb();

        var wanted = ids.Distinct().ToList();
        await db.DbContext.StandingChange
            .Where(e => wanted.Contains(e.Id) && !e.Antag)
            .ExecuteUpdateAsync(set => set.SetProperty(e => e.Antag, true));
    }

    /// <summary>
    /// Takes both antagonist marks off rows: they were judged when their round's undo ran and are left
    /// standing. A mark that is still set therefore always means "the undo is still owed", and no later
    /// round start reads these rows again. Only the marks change.
    /// </summary>
    public async Task ClearStandingChangeMarksAsync(IReadOnlyCollection<int> ids)
    {
        if (ids.Count == 0)
            return;

        await using var db = await GetDb();

        var wanted = ids.Distinct().ToList();
        await db.DbContext.StandingChange
            .Where(e => wanted.Contains(e.Id) && (e.Antag || e.AuthorAntag))
            .ExecuteUpdateAsync(set => set
                .SetProperty(e => e.Antag, false)
                .SetProperty(e => e.AuthorAntag, false));
    }

    /// <summary>
    /// Author and receiver pairs with at least <paramref name="min"/> points given since a time, largest
    /// first. Ordinary awards only, with what they moved (the limit on a pair counts what was asked). There is no index for this:
    /// it reads every row since that time.
    /// </summary>
    public async Task<List<(Guid Author, Guid Receiver, int Sum)>> GetStandingPairSumsAsync(
        DateTime since,
        int min,
        int take,
        CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);

        const int award = (int) StandingChangeKind.Award;
        const int overturned = (int) StandingChangeStatus.Overturned;

        var sums = await db.DbContext.StandingChange
            .AsNoTracking()
            .Where(e => e.Kind == award
                        && e.Applied > 0
                        && e.AuthorUserId != null
                        && (e.Status == StandingApplied || e.Status == overturned)
                        && e.IssuedAt >= since)
            .GroupBy(e => new { e.AuthorUserId, e.ReceiverUserId })
            .Select(g => new { g.Key.AuthorUserId, g.Key.ReceiverUserId, Sum = g.Sum(e => e.Applied) })
            .Where(g => g.Sum >= min)
            .OrderByDescending(g => g.Sum)
            .Take(take)
            .ToListAsync(cancel);

        return sums.Select(s => (s.AuthorUserId!.Value, s.ReceiverUserId, s.Sum)).ToList();
    }

    /// <summary>
    /// Every counter on record. For a command an administrator runs by hand.
    /// </summary>
    public async Task<List<(Guid User, string Department, int Points)>> GetStandingCountersAllAsync(CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);

        var rows = await db.DbContext.StandingCounter
            .AsNoTracking()
            .Select(c => new { c.PlayerUserId, c.Department, c.Points })
            .ToListAsync(cancel);

        return rows.Select(r => (r.PlayerUserId, r.Department, r.Points)).ToList();
    }

    /// <summary>
    /// Every pass on record: the account and the exam.
    /// </summary>
    public async Task<List<(Guid User, string Exam)>> GetStandingExamPassersAsync(CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);

        var rows = await db.DbContext.StandingExam
            .AsNoTracking()
            .Where(e => e.Passed)
            .Select(e => new { e.PlayerUserId, e.Exam })
            .ToListAsync(cancel);

        return rows.Select(row => (row.PlayerUserId, row.Exam)).ToList();
    }

    #endregion
}
