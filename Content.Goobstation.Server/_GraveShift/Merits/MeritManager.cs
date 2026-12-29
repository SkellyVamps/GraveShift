// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server.Database;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.Merits;

/// <summary>
/// Keeps the standing points of every connected player in memory (counters, history, what they gave, the
/// exams, rounds worked) and talks to the database. Every write goes to the database when it happens.
/// </summary>
/// <remarks>
/// Everything that reads or writes the counters of one account runs through one queue for that account, in
/// the order it was asked for: changes, reversals, the load at connect and writes for a player who is not
/// connected. After a write the cache is refreshed from what the database call returned.
/// </remarks>
public sealed partial class MeritManager : IPostInjectInit
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private UserDbDataManager _userDb = default!;
    [Dependency] private ServerDbEntryManager _entry = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ILogManager _log = default!;

    private ISawmill _sawmill = default!;

    private readonly Dictionary<NetUserId, PlayerStanding> _players = new();

    /// <summary>
    /// The last task of each account's queue.
    /// </summary>
    private readonly Dictionary<NetUserId, Task> _tails = new();

    /// <summary>
    /// The counters of accounts that are not connected, as far as a write or a read of this round told them.
    /// Display only: the roster of a rank holder reads it.
    /// </summary>
    private readonly Dictionary<NetUserId, Dictionary<string, int>> _lastKnown = new();

    /// <summary>
    /// What each author account gave since the last round was cleaned up. A load of the author's record
    /// that read the database before one of these writes landed is completed from here.
    /// </summary>
    private readonly Dictionary<NetUserId, List<StandingChange>> _givenLately = new();

    /// <summary>
    /// Raised when a player's standing has been loaded.
    /// </summary>
    public event Action<ICommonSession>? PlayerLoaded;

    /// <summary>
    /// Raised with a receiver's rows, newest first, as the database has them after a reversal, a restore or
    /// a recount: a replay rewrites what later rows moved.
    /// </summary>
    public event Action<NetUserId, IReadOnlyList<StandingChange>>? RowsReplayed;

    /// <summary>
    /// Raised after the points or an exam of an account were changed in the database, connected or not.
    /// </summary>
    public event Action<NetUserId>? RecordChanged;

    void IPostInjectInit.PostInject()
    {
        _sawmill = _log.GetSawmill("merits");
        _userDb.AddOnLoadPlayer(Load);
        _userDb.AddOnFinishLoad(FinishLoad);
        _userDb.AddOnPlayerDisconnect(Drop);
    }

    /// <summary>
    /// The highest value of a counter.
    /// </summary>
    public int Max => Math.Max(_cfg.GetCVar(MeritCVars.PointsMax), 0);

    #region Queue

    /// <summary>
    /// Runs work for an account after everything asked for it earlier has finished.
    /// </summary>
    private Task<T> Enqueue<T>(NetUserId user, Func<Task<T>> work)
    {
        var previous = _tails.GetValueOrDefault(user) ?? Task.CompletedTask;
        var task = Chain(previous, work);
        _tails[user] = task;
        _ = Forget(user, task);
        return task;
    }

    private static async Task<T> Chain<T>(Task previous, Func<Task<T>> work)
    {
        try
        {
            await previous;
        }
        catch
        {
            // Whoever asked for the earlier work has its failure. The queue goes on.
        }

        return await work();
    }

    private async Task Forget(NetUserId user, Task task)
    {
        try
        {
            await task;
        }
        catch
        {
            // As above.
        }

        if (_tails.GetValueOrDefault(user) == task)
            _tails.Remove(user);
    }

    #endregion

    /// <summary>
    /// Waits until nothing is under way for any account, also not what the work under way asks for in turn.
    /// </summary>
    public async Task WaitForWrites()
    {
        // Work that follows from finished work is there on the next look. The limit is for a server that never rests.
        for (var i = 0; i < 20 && _tails.Count > 0; i++)
        {
            try
            {
                await Task.WhenAll(_tails.Values.ToList());
            }
            catch
            {
                // Whoever asked for the work has its failure.
            }
        }
    }

    /// <summary>
    /// A listener's fault must not make a stored change look like a failed one.
    /// </summary>
    private void OnRecordChanged(NetUserId user)
    {
        try
        {
            RecordChanged?.Invoke(user);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Could not pass on that the service record of {user} changed: {e}");
        }
    }

    #region Loading

    private TimeSpan GivenWindow()
    {
        var days = TimeSpan.FromDays(Math.Max(_cfg.GetCVar(MeritCVars.WatchWindowDays), 0));
        var pair = TimeSpan.FromHours(Math.Max(_cfg.GetCVar(MeritCVars.PairHours), 0));
        return days > pair ? days : pair;
    }

    private Task Load(ICommonSession session, CancellationToken cancel)
    {
        var user = session.UserId;
        return Enqueue(user, async () =>
        {
            // The limit on one author and one player must never be cut short by the watch window.
            var since = DateTime.UtcNow - GivenWindow();

            // An exception here would disconnect the player. A record that cannot be read leaves the player
            // unloaded instead, which means not locked out of any job and no points shown.
            PlayerStanding data;
            try
            {
                data = new PlayerStanding(
                    await _db.GetStandingAsync(user, cancel),
                    await _db.GetStandingChangesAsync(user, cancel),
                    await _db.GetStandingChangesGivenAsync(user, since, cancel),
                    await _db.GetStandingExamsAsync(user, cancel),
                    await _db.GetStandingJobRoundsAsync(user, cancel));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                _sawmill.Error($"Could not load the service record of {session}: {e}");
                return false;
            }

            cancel.ThrowIfCancellationRequested();

            // A change of this author that was written while the rows above were being read (it runs on
            // the receiver's queue, not on this one) is missing from them.
            if (_givenLately.TryGetValue(user, out var lately))
            {
                var known = data.Given.Select(row => row.Id).ToHashSet();
                foreach (var row in lately)
                {
                    if (known.Add(row.Id))
                        data.Given.Add(row);
                }

                data.Given.Sort((a, b) => b.Id.CompareTo(a.Id));
            }

            _players[user] = data;
            _lastKnown.Remove(user);
            return true;
        });
    }

    private void FinishLoad(ICommonSession session)
    {
        PlayerLoaded?.Invoke(session);
    }

    private void Drop(ICommonSession session)
    {
        if (_players.Remove(session.UserId, out var data))
            _lastKnown[session.UserId] = data.Counters;
    }

    /// <summary>
    /// Forgets the counters remembered for players who are not connected. Called when a round is over.
    /// </summary>
    public void ForgetOffline()
    {
        _lastKnown.Clear();
        _givenLately.Clear();
    }

    #endregion

    #region Reading the cache

    /// <summary>
    /// Whether the standing of this user is in memory.
    /// </summary>
    public bool IsLoaded(NetUserId user)
    {
        return _players.ContainsKey(user);
    }

    /// <summary>
    /// The rows a connected user received, newest first. False when they are not loaded.
    /// </summary>
    public bool TryGetRows(NetUserId user, [NotNullWhen(true)] out IReadOnlyList<StandingChange>? received)
    {
        if (_players.TryGetValue(user, out var data))
        {
            received = data.Received;
            return true;
        }

        received = null;
        return false;
    }

    /// <summary>
    /// The rows a connected user made for others inside the window of the pair limit and the watch window
    /// (as they were when the user connected), this round's included. Empty when they are not loaded.
    /// </summary>
    public IReadOnlyList<StandingChange> GetGiven(NetUserId user)
    {
        return _players.TryGetValue(user, out var data) ? data.Given : Array.Empty<StandingChange>();
    }

    /// <summary>
    /// Points per tracked department of a connected user. All zero when they are not loaded.
    /// </summary>
    public Dictionary<string, int> GetStanding(NetUserId user)
    {
        return Tracked(_players.TryGetValue(user, out var data) ? data.Counters : null);
    }

    /// <summary>
    /// The points of an account as far as they are known without asking the database: a connected player's,
    /// or what this round's writes and reads told of one who is not. False when nothing is known.
    /// </summary>
    public bool TryGetKnownStanding(NetUserId user, [NotNullWhen(true)] out Dictionary<string, int>? standing)
    {
        if (_players.TryGetValue(user, out var data))
        {
            standing = Tracked(data.Counters);
            return true;
        }

        if (_lastKnown.TryGetValue(user, out var known))
        {
            standing = Tracked(known);
            return true;
        }

        standing = null;
        return false;
    }

    /// <summary>
    /// A counter set with every tracked department present and nothing else.
    /// </summary>
    public Dictionary<string, int> Tracked(IReadOnlyDictionary<string, int>? counters)
    {
        var standing = new Dictionary<string, int>();
        if (!_proto.TryIndex(MeritMath.Rules, out var rules))
            return standing;

        foreach (var department in rules.Departments)
        {
            standing[department.Id] = counters?.GetValueOrDefault(department.Id) ?? 0;
        }

        return standing;
    }

    /// <summary>
    /// Whether a connected user has passed an exam. False when they are not loaded.
    /// </summary>
    public bool HasPassedExam(NetUserId user, string exam)
    {
        return _players.TryGetValue(user, out var data)
               && data.Exams.TryGetValue(exam, out var record)
               && record.Passed;
    }

    /// <summary>
    /// The ids of the exams a connected user has passed. Empty when they are not loaded.
    /// </summary>
    public List<string> GetPassedExams(NetUserId user)
    {
        return _players.TryGetValue(user, out var data)
            ? data.Exams.Values.Where(record => record.Passed).Select(record => record.Exam).Order().ToList()
            : new List<string>();
    }

    /// <summary>
    /// When a connected user last failed an exam. Null when they never did, have passed it since, or are not
    /// loaded.
    /// </summary>
    public DateTime? LastExamFail(NetUserId user, string exam)
    {
        return _players.TryGetValue(user, out var data)
               && data.Exams.TryGetValue(exam, out var record)
               && !record.Passed
            ? record.LastFailedAt
            : null;
    }

    /// <summary>
    /// How many rounds a connected user has worked in a job. 0 when they are not loaded.
    /// </summary>
    public int GetJobRounds(NetUserId user, string job)
    {
        return _players.TryGetValue(user, out var data) ? data.JobRounds.GetValueOrDefault(job) : 0;
    }

    #endregion

    #region Writing

    /// <summary>
    /// Stores a change and moves the counter. The row's id and what it moved are written back to
    /// <paramref name="change"/>.
    /// </summary>
    /// <param name="refuseNoEffect">Store nothing when a change that asks for points would move none.</param>
    /// <returns>
    /// Null when it could not be stored (the receiver has no player row, or the database failed). A result
    /// that is not <see cref="StandingApplyResult.Stored"/> when it was refused for moving nothing.
    /// </returns>
    public Task<StandingApplyResult?> Apply(StandingChange change, bool refuseNoEffect = false)
    {
        var receiver = new NetUserId(change.ReceiverUserId);
        var max = Max;

        return Enqueue(receiver, async () =>
        {
            StandingApplyResult? result;
            try
            {
                if (BeforeStoreForTest is { } hook)
                    await hook(change);

                result = await _db.ApplyStandingChangeAsync(change, max, refuseNoEffect);
            }
            catch (Exception e)
            {
                _sawmill.Info($"Could not store a standing change for {change.ReceiverUserId}: {e}");
                return null;
            }

            if (result is not { } stored)
                return null;

            Know(receiver, change.Department, stored.Points);

            if (stored.Id is not { } id)
                return result;

            change.Id = id;
            change.Applied = stored.Applied;

            if (_players.TryGetValue(receiver, out var data))
                data.Received.Insert(0, change);

            if (change.AuthorUserId is { } author)
            {
                _givenLately.GetOrNew(new NetUserId(author)).Add(change);

                // The author's record may have been loaded after the write landed, and then it has the
                // row already.
                if (_players.TryGetValue(new NetUserId(author), out var authorData)
                    && authorData.Given.All(row => row.Id != id))
                    authorData.Given.Insert(0, change);
            }

            OnRecordChanged(receiver);
            return result;
        });
    }

    /// <summary>
    /// A reversal or a restore: sets the status of rows of one receiver, replays the counters they belong to
    /// and, if <paramref name="record"/> is given, stores it as the history line of the reversal.
    /// </summary>
    /// <param name="fromStatus">If given, only rows that have this status now are changed.</param>
    /// <returns>Null when the database failed.</returns>
    public Task<StandingReplayResult?> SetStatus(
        NetUserId receiver,
        IReadOnlyCollection<int> ids,
        StandingChangeStatus status,
        StandingChangeStatus? fromStatus,
        StandingChange? record = null)
    {
        var max = Max;

        return Enqueue(receiver, async () =>
        {
            StandingReplayResult result;
            List<StandingChange> rows;
            try
            {
                if (BeforeStatusForTest is { } hook)
                    await hook(ids);

                result = await _db.SetStandingChangeStatusAsync(ids, (int) status, (int?) fromStatus, max, record);
                if (result.Changed.Count == 0)
                    return result;

                // A replay rewrites what later rows moved, so the receiver's rows are read again.
                rows = await _db.GetStandingChangesAsync(receiver);
            }
            catch (Exception e)
            {
                _sawmill.Error($"Could not change the status of standing changes of {receiver}: {e}");
                return null;
            }

            foreach (var (user, department, points) in result.Counters)
            {
                Know(new NetUserId(user), department, points);
            }

            if (_players.TryGetValue(receiver, out var data))
            {
                data.Received.Clear();
                data.Received.AddRange(rows);
            }

            // What the authors of those rows have cached.
            var byId = rows.ToDictionary(row => row.Id);
            foreach (var given in _players.Values.Select(player => player.Given).Concat(_givenLately.Values))
            {
                for (var i = 0; i < given.Count; i++)
                {
                    if (given[i].ReceiverUserId == receiver.UserId && byId.TryGetValue(given[i].Id, out var fresh))
                        given[i] = fresh;
                }
            }

            if (result.RecordId is { } recordId
                && byId.TryGetValue(recordId, out var stored)
                && stored.AuthorUserId is { } author)
            {
                _givenLately.GetOrNew(new NetUserId(author)).Add(stored);

                if (_players.TryGetValue(new NetUserId(author), out var authorData)
                    && authorData.Given.All(row => row.Id != recordId))
                    authorData.Given.Insert(0, stored);
            }

            RowsReplayed?.Invoke(receiver, rows);
            OnRecordChanged(receiver);
            return result;
        });
    }

    /// <summary>
    /// Sets the mark "to be undone because of the receiver" on rows of one receiver, in the database and in
    /// the cache.
    /// </summary>
    public Task<bool> Mark(NetUserId receiver, IReadOnlyCollection<int> ids)
    {
        return Enqueue(receiver, async () =>
        {
            try
            {
                await _db.MarkStandingChangesAsync(ids);
            }
            catch (Exception e)
            {
                _sawmill.Error($"Could not mark standing changes of {receiver}: {e}");
                return false;
            }

            var wanted = ids.ToHashSet();
            foreach (var row in CachedRows())
            {
                if (wanted.Contains(row.Id))
                    row.Antag = true;
            }

            return true;
        });
    }

    /// <summary>
    /// Takes the antagonist marks off rows that were judged and left standing when their round's undo ran,
    /// in the database and in the cache. False when the database failed; the marks then stay and the rows
    /// are judged again at the next round start.
    /// </summary>
    public async Task<bool> ClearMarks(IReadOnlyCollection<int> ids)
    {
        if (ids.Count == 0)
            return true;

        try
        {
            await _db.ClearStandingChangeMarksAsync(ids);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Could not clear the marks of standing changes: {e}");
            return false;
        }

        var wanted = ids.ToHashSet();
        foreach (var row in CachedRows())
        {
            if (!wanted.Contains(row.Id))
                continue;

            row.Antag = false;
            row.AuthorAntag = false;
        }

        return true;
    }

    /// <summary>
    /// Replays every counter of an account and reports each one whose stored value differed.
    /// </summary>
    /// <param name="fix">Whether to store the replayed values.</param>
    public Task<List<(string Department, int Stored, int Replayed)>> Recount(NetUserId user, bool fix)
    {
        var max = Max;

        return Enqueue(user, async () =>
        {
            var differences = await _db.RecountStandingAsync(user, max, fix);

            if (fix && differences.Count > 0)
            {
                foreach (var (department, _, replayed) in differences)
                {
                    Know(user, department, replayed);
                }

                var rows = await _db.GetStandingChangesAsync(user);
                if (_players.TryGetValue(user, out var data))
                {
                    data.Received.Clear();
                    data.Received.AddRange(rows);
                }

                RowsReplayed?.Invoke(user, rows);
                OnRecordChanged(user);
            }

            return differences;
        });
    }

    /// <summary>
    /// Counts one round worked in a job for an account, at most once per round and job.
    /// </summary>
    public Task<int?> AddJobRound(NetUserId user, string job, int roundId)
    {
        return Enqueue(user, async () =>
        {
            int? rounds;
            try
            {
                rounds = await _db.AddStandingJobRoundAsync(user, job, roundId);
            }
            catch (Exception e)
            {
                _sawmill.Info($"Could not count a round worked for {user}: {e}");
                return null;
            }

            if (rounds is { } count && _players.TryGetValue(user, out var data))
                data.JobRounds[job] = count;

            return rounds;
        });
    }

    /// <summary>
    /// Stores the result of an exam attempt.
    /// </summary>
    /// <returns>The record of that exam afterwards. Null when it could not be stored.</returns>
    public Task<StandingExam?> RecordExam(NetUserId user, string exam, bool passed, string? note)
    {
        return Enqueue(user, async () =>
        {
            StandingExam? record;
            try
            {
                if (BeforeExamStoreForTest is { } hook)
                    await hook();

                record = await _db.RecordStandingExamAsync(user, exam, passed, note, DateTime.UtcNow);
            }
            catch (Exception e)
            {
                _sawmill.Info($"Could not store an exam result for {user}: {e}");
                return null;
            }

            if (record != null && _players.TryGetValue(user, out var data))
                data.Exams[exam] = record;

            if (record != null)
                OnRecordChanged(user);

            return record;
        });
    }

    /// <summary>
    /// Removes the record of one exam of an account. False when there was none.
    /// </summary>
    public Task<bool> ResetExam(NetUserId user, string exam)
    {
        return Enqueue(user, async () =>
        {
            var removed = await _db.ResetStandingExamAsync(user, exam);

            if (_players.TryGetValue(user, out var data))
                data.Exams.Remove(exam);

            if (removed)
                OnRecordChanged(user);

            return removed;
        });
    }

    private void Know(NetUserId user, string department, int points)
    {
        if (_players.TryGetValue(user, out var data))
            data.Counters[department] = points;
        else
            _lastKnown.GetOrNew(user)[department] = points;
    }

    #endregion

    #region Reading the database

    public Task<StandingChange?> GetEntry(int id)
    {
        return _db.GetStandingChangeAsync(id);
    }

    /// <summary>
    /// The rows a user received, straight from the database. Works for players who are not connected.
    /// </summary>
    public async Task<List<StandingChange>> GetEntriesOffline(NetUserId user)
    {
        if (BeforeOfflineReadForTest is { } hook)
            await hook(user);

        return await _db.GetStandingChangesAsync(user);
    }

    /// <summary>
    /// The counters of a user, straight from the database, every tracked department present. Remembered for
    /// the roster when the user is not connected.
    /// </summary>
    public async Task<Dictionary<string, int>> GetStandingOffline(NetUserId user)
    {
        var counters = await _db.GetStandingAsync(user);

        if (!_players.ContainsKey(user))
            _lastKnown[user] = counters;

        return Tracked(counters);
    }

    /// <summary>
    /// The rows a user made for others since a time, newest first, straight from the database.
    /// </summary>
    public Task<List<StandingChange>> GetGivenOffline(NetUserId user, DateTime since)
    {
        return _db.GetStandingChangesGivenAsync(user, since);
    }

    /// <summary>
    /// The record of one exam of an account, straight from the database. Null when it never handed that exam
    /// in.
    /// </summary>
    public async Task<StandingExam?> GetExamOffline(NetUserId user, string exam)
    {
        return (await _db.GetStandingExamsAsync(user)).FirstOrDefault(record => record.Exam == exam);
    }

    /// <summary>
    /// The records of every exam of an account, straight from the database.
    /// </summary>
    public Task<List<StandingExam>> GetExamsOffline(NetUserId user)
    {
        return _db.GetStandingExamsAsync(user);
    }

    public Task<Dictionary<string, int>> GetJobRoundsOffline(NetUserId user)
    {
        return _db.GetStandingJobRoundsAsync(user);
    }

    /// <summary>
    /// Rows of older rounds of this server that still count although they carry an antagonist mark: what a
    /// crashed round left to undo.
    /// </summary>
    public async Task<List<StandingChange>> GetStaleMarked(int currentRoundId)
    {
        var server = await _entry.ServerEntity;
        return await _db.GetStaleMarkedStandingChangesAsync(server.Id, currentRoundId);
    }

    /// <summary>
    /// What a round moved, for each account and department, straight from the database. Changes that were undone
    /// or overturned are not in it, and neither is what came to nothing.
    /// </summary>
    public async Task<Dictionary<NetUserId, Dictionary<string, int>>> GetRoundSums(int roundId)
    {
        var sums = new Dictionary<NetUserId, Dictionary<string, int>>();
        foreach (var (user, department, sum) in await _db.GetStandingRoundSumsAsync(roundId))
        {
            sums.GetOrNew(new NetUserId(user))[department] = sum;
        }

        return sums;
    }

    /// <summary>
    /// Author and receiver pairs with at least <paramref name="min"/> points given since a time, largest
    /// first. Scans the history: for a command an admin runs by hand, nothing else.
    /// </summary>
    public Task<List<(Guid Author, Guid Receiver, int Sum)>> GetPairSums(DateTime since, int min, int take)
    {
        return _db.GetStandingPairSumsAsync(since, min, take);
    }

    /// <summary>
    /// Every counter on record. For a command an admin runs by hand.
    /// </summary>
    public Task<List<(Guid User, string Department, int Points)>> GetAllCounters()
    {
        return _db.GetStandingCountersAllAsync();
    }

    /// <summary>
    /// Every pass on record: the account and the exam.
    /// </summary>
    public Task<List<(Guid User, string Exam)>> GetExamPassers()
    {
        return _db.GetStandingExamPassersAsync();
    }

    /// <summary>
    /// The user name an account was last seen with, for an admin command's output. The id when the database
    /// does not know the account or cannot be read.
    /// </summary>
    public async Task<string> GetUserName(Guid user)
    {
        try
        {
            var record = await _db.GetPlayerRecordByUserId(new NetUserId(user));
            return record?.LastSeenUserName ?? user.ToString();
        }
        catch (Exception e)
        {
            _sawmill.Info($"Could not look up the name of {user}: {e}");
            return user.ToString();
        }
    }

    #endregion

    #region Test hooks

    /// <summary>
    /// Test hook: awaited before the rows of a player who is not connected are read. The test database
    /// answers within the call, so this is how a test holds a read open, or (by throwing) makes it fail.
    /// </summary>
    public Func<NetUserId, Task>? BeforeOfflineReadForTest;

    /// <summary>
    /// Test hook: awaited before a change is written. The test database answers within the call, so this is
    /// how a test holds a write open the way a real database does, or (by throwing) makes it fail.
    /// </summary>
    public Func<StandingChange, Task>? BeforeStoreForTest;

    /// <summary>
    /// Test hook: awaited before the status of stored changes is rewritten; by throwing, a test makes it fail.
    /// </summary>
    public Func<IReadOnlyCollection<int>, Task>? BeforeStatusForTest;

    /// <summary>
    /// Test hook: awaited before an exam result is stored. The test database answers within the call,
    /// so this is how a test gets to act while a real database would still be storing.
    /// </summary>
    public Func<Task>? BeforeExamStoreForTest;

    /// <summary>
    /// Test hook: treats a user as loaded with nothing on record, like a connected account the database does
    /// not know. Counters can be given to it, which no real account without a player row can have.
    /// </summary>
    public void LoadEmptyForTest(NetUserId user, Dictionary<string, int>? counters = null)
    {
        _players[user] = new PlayerStanding(
            counters ?? new Dictionary<string, int>(),
            new List<StandingChange>(),
            new List<StandingChange>(),
            new List<StandingExam>(),
            new Dictionary<string, int>());
    }

    /// <summary>
    /// Test hook: drops a user from memory, as when they disconnect.
    /// </summary>
    public void UnloadForTest(NetUserId user)
    {
        if (_players.Remove(user, out var data))
            _lastKnown[user] = data.Counters;
    }

    #endregion

    /// <summary>
    /// Every cached row. The same row object can come up twice (once as received, once as given).
    /// </summary>
    private IEnumerable<StandingChange> CachedRows()
    {
        foreach (var data in _players.Values)
        {
            foreach (var row in data.Received)
            {
                yield return row;
            }

            foreach (var row in data.Given)
            {
                yield return row;
            }
        }
    }

    private sealed class PlayerStanding(
        Dictionary<string, int> counters,
        List<StandingChange> received,
        List<StandingChange> given,
        List<StandingExam> exams,
        Dictionary<string, int> jobRounds)
    {
        public readonly Dictionary<string, int> Counters = counters;
        public readonly List<StandingChange> Received = received;
        public readonly List<StandingChange> Given = given;
        public readonly Dictionary<string, StandingExam> Exams = exams.ToDictionary(record => record.Exam);
        public readonly Dictionary<string, int> JobRounds = jobRounds;
    }
}
