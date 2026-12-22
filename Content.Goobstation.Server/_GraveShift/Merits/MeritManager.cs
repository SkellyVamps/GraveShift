// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server.Database;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.Merits;

/// <summary>
/// Keeps the service record rows of every connected player in memory and talks to the database.
/// Every write goes to the database when it happens; nothing is flushed later.
/// </summary>
public sealed partial class MeritManager : IPostInjectInit
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private UserDbDataManager _userDb = default!;
    [Dependency] private ServerDbEntryManager _entry = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ILogManager _log = default!;

    private ISawmill _sawmill = default!;

    private readonly Dictionary<NetUserId, PlayerMerits> _players = new();

    /// <summary>
    /// Raised when a player's rows have been loaded.
    /// </summary>
    public event Action<ICommonSession>? PlayerLoaded;

    void IPostInjectInit.PostInject()
    {
        _sawmill = _log.GetSawmill("merits");
        _userDb.AddOnLoadPlayer(Load);
        _userDb.AddOnFinishLoad(FinishLoad);
        _userDb.AddOnPlayerDisconnect(Drop);

        ApplyHoursOverrideDefault();
    }

    /// <summary>
    /// Owner decision: the command jobs need merits only. Unless the server's config says otherwise, the
    /// requirement override that drops their playtime requirements becomes the default of
    /// game.role_timer_override. Only the default is replaced, so a value in the config file still wins.
    /// </summary>
    private void ApplyHoursOverrideDefault()
    {
        if (!_cfg.GetCVar(MeritCVars.ReplaceHours) || _cfg.GetCVar(CCVars.GameRoleTimerOverride) != string.Empty)
            return;

        _cfg.OverrideDefault(CCVars.GameRoleTimerOverride, MeritMath.HoursOverrideId);
    }

    private async Task Load(ICommonSession session, CancellationToken cancel)
    {
        var since = DateTime.UtcNow - TimeSpan.FromDays(Math.Max(_cfg.GetCVar(MeritCVars.WatchWindowDays), 0));

        // An exception here would disconnect the player. A record that cannot be read leaves the player
        // unloaded instead, which means not locked out of any job and a standing of zero.
        List<MeritEntry> received;
        List<MeritEntry> given;
        try
        {
            received = await _db.GetMeritEntriesAsync(session.UserId, cancel);
            given = await _db.GetMeritEntriesGivenAsync(session.UserId, since, cancel);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception e)
        {
            _sawmill.Error($"Could not load the service record of {session}: {e}");
            return;
        }

        cancel.ThrowIfCancellationRequested();

        _players[session.UserId] = new PlayerMerits(received, given);
    }

    private void FinishLoad(ICommonSession session)
    {
        PlayerLoaded?.Invoke(session);
    }

    private void Drop(ICommonSession session)
    {
        _players.Remove(session.UserId);
    }

    /// <summary>
    /// Whether the rows of this user are in memory.
    /// </summary>
    public bool IsLoaded(NetUserId user)
    {
        return _players.ContainsKey(user);
    }

    /// <summary>
    /// The rows a connected user received, newest first. False when they are not loaded.
    /// </summary>
    public bool TryGetRows(NetUserId user, [NotNullWhen(true)] out IReadOnlyList<MeritEntry>? received)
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
    /// The rows a connected user recorded for others inside the watch window (as it was when they connected).
    /// Empty when they are not loaded. It limits nothing: an admin alert reads it.
    /// </summary>
    public IReadOnlyList<MeritEntry> GetGivenRecent(NetUserId user)
    {
        return _players.TryGetValue(user, out var data) ? data.GivenRecent : Array.Empty<MeritEntry>();
    }

    /// <summary>
    /// Standing per tracked department of a connected user, floor applied. All zero when they are not loaded.
    /// </summary>
    public Dictionary<string, int> GetStanding(NetUserId user)
    {
        return ComputeStanding(_players.TryGetValue(user, out var data) ? data.Received : Array.Empty<MeritEntry>());
    }

    /// <summary>
    /// Standing per tracked department from a list of received rows, floor applied.
    /// </summary>
    public Dictionary<string, int> ComputeStanding(IReadOnlyList<MeritEntry> received)
    {
        var standing = new Dictionary<string, int>();
        if (!_proto.TryIndex(MeritMath.Rules, out var rules))
            return standing;

        var now = DateTime.UtcNow;
        var lapse = _cfg.GetCVar(MeritCVars.DemeritLapseDays);
        var floor = _cfg.GetCVar(MeritCVars.StandingFloor);
        var rows = received
            .Select(e => (e.Department, e.Amount, (MeritEntryKind) e.Kind, (MeritEntryStatus) e.Status, e.IssuedAt))
            .ToList();

        foreach (var department in rules.Departments)
        {
            standing[department.Id] = MeritMath.Standing(rows, department.Id, now, lapse, floor);
        }

        return standing;
    }

    /// <summary>
    /// The true sum per tracked department from a list of received rows: what the standing would read
    /// without the floor.
    /// </summary>
    public Dictionary<string, int> ComputeSums(IReadOnlyList<MeritEntry> received)
    {
        var sums = new Dictionary<string, int>();
        if (!_proto.TryIndex(MeritMath.Rules, out var rules))
            return sums;

        var now = DateTime.UtcNow;
        var lapse = _cfg.GetCVar(MeritCVars.DemeritLapseDays);
        var rows = received
            .Select(e => (e.Department, e.Amount, (MeritEntryKind) e.Kind, (MeritEntryStatus) e.Status, e.IssuedAt))
            .ToList();

        foreach (var department in rules.Departments)
        {
            sums[department.Id] = MeritMath.Standing(rows, department.Id, now, lapse, int.MinValue);
        }

        return sums;
    }

    /// <summary>
    /// Whether a connected user has passed the command exam: a filed exam row with the pass reason.
    /// False when their rows are not loaded.
    /// </summary>
    public bool HasPassedExam(NetUserId user)
    {
        return _players.TryGetValue(user, out var data) && HasPassedExam(data.Received);
    }

    /// <summary>
    /// Whether a list of received rows holds a passed command exam.
    /// </summary>
    public static bool HasPassedExam(IReadOnlyList<MeritEntry> received)
    {
        foreach (var row in received)
        {
            if (row.Kind == (int) MeritEntryKind.Exam
                && row.Status == (int) MeritEntryStatus.Filed
                && row.ReasonId == MeritMath.ExamPassedReason)
                return true;
        }

        return false;
    }

    /// <summary>
    /// When a connected user last failed the command exam. Null when they never did, or are not loaded.
    /// </summary>
    public DateTime? LastExamFail(NetUserId user)
    {
        if (!_players.TryGetValue(user, out var data))
            return null;

        DateTime? last = null;
        foreach (var row in data.Received)
        {
            if (row.Kind != (int) MeritEntryKind.Exam
                || row.Status != (int) MeritEntryStatus.Filed
                || row.ReasonId != MeritMath.ExamFailedReason)
                continue;

            if (last == null || row.IssuedAt > last)
                last = row.IssuedAt;
        }

        return last;
    }

    /// <summary>
    /// Stores a row. Returns its id, or null when it could not be stored (the receiver has no player row).
    /// </summary>
    public async Task<int?> AddEntry(MeritEntry entry)
    {
        int? id;
        try
        {
            if (BeforeStoreForTest is { } hook)
                await hook(entry);

            id = await _db.AddMeritEntryAsync(entry);
        }
        catch (Exception e)
        {
            _sawmill.Info($"Could not store a service record entry for {entry.ReceiverUserId}: {e}");
            return null;
        }

        if (id == null)
            return null;

        entry.Id = id.Value;

        if (_players.TryGetValue(new NetUserId(entry.ReceiverUserId), out var receiver))
            receiver.Received.Insert(0, entry);

        if (entry.GiverUserId is { } giverId && _players.TryGetValue(new NetUserId(giverId), out var giver))
            giver.GivenRecent.Insert(0, entry);

        return id;
    }

    /// <summary>
    /// Ends a round's open rows: the listed ids become struck, the rest filed. The cached rows are changed
    /// before this method returns, so a caller may send state at once without awaiting.
    /// </summary>
    public Task Settle(int roundId, IReadOnlyCollection<int> struckIds)
    {
        var struck = struckIds.ToHashSet();
        SettleCached(roundId, struck);
        return SettleDatabase(roundId, struck);
    }

    private async Task SettleDatabase(int roundId, HashSet<int> struck)
    {
        try
        {
            await _db.SettleMeritEntriesAsync(roundId, struck);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Could not file the service record entries of round {roundId}: {e}");
            return;
        }

        // Once more: catches a player whose rows were loaded while the database call ran.
        SettleCached(roundId, struck);
    }

    private void SettleCached(int roundId, HashSet<int> struck)
    {
        foreach (var row in CachedRows())
        {
            if (row.RoundId != roundId || !IsOpen(row.Status))
                continue;

            row.Status = (int) (struck.Contains(row.Id) ? MeritEntryStatus.Struck : MeritEntryStatus.Filed);
        }
    }

    /// <summary>
    /// Sets the status of one row. The cached row is changed before this method returns and put back if the
    /// database has no such row.
    /// </summary>
    public Task<bool> SetStatus(int id, MeritEntryStatus status)
    {
        var changed = new List<(MeritEntry Row, int Old)>();
        foreach (var row in CachedRows())
        {
            if (row.Id != id || row.Status == (int) status)
                continue;

            changed.Add((row, row.Status));
            row.Status = (int) status;
        }

        return SetStatusDatabase(id, status, changed);
    }

    private async Task<bool> SetStatusDatabase(int id, MeritEntryStatus status, List<(MeritEntry Row, int Old)> changed)
    {
        bool found;
        try
        {
            found = await _db.SetMeritEntryStatusAsync(id, (int) status);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Could not change service record entry {id}: {e}");
            found = false;
        }

        if (found)
            return true;

        foreach (var (row, old) in changed)
        {
            row.Status = old;
        }

        return false;
    }

    /// <summary>
    /// Resolves the entries a crashed earlier round of this server left open. Returns how many changed.
    /// </summary>
    public async Task<int> FileStale(int currentRoundId)
    {
        List<(int Id, int Status)> changed;
        try
        {
            var server = await _entry.ServerEntity;
            changed = await _db.FileStaleMeritEntriesAsync(server.Id, currentRoundId);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Could not resolve leftover service record entries: {e}");
            return 0;
        }

        if (changed.Count == 0)
            return 0;

        var byId = changed.ToDictionary(c => c.Id, c => c.Status);
        foreach (var row in CachedRows())
        {
            if (byId.TryGetValue(row.Id, out var status))
                row.Status = status;
        }

        return changed.Count;
    }

    /// <summary>
    /// Filed standing of every account on record, per department, without the floor.
    /// </summary>
    public Task<List<(Guid User, string Department, int Sum)>> GetStandingSums()
    {
        var lapse = _cfg.GetCVar(MeritCVars.DemeritLapseDays);
        DateTime? cutoff = lapse > 0 ? DateTime.UtcNow - TimeSpan.FromDays(lapse) : null;
        return _db.GetMeritStandingSumsAsync(cutoff);
    }

    /// <summary>
    /// Every account on record that has passed the command exam.
    /// </summary>
    public Task<List<Guid>> GetExamPassers()
    {
        return _db.GetMeritExamPassersAsync();
    }

    public Task<MeritEntry?> GetEntry(int id)
    {
        return _db.GetMeritEntryAsync(id);
    }

    /// <summary>
    /// The rows a user received, straight from the database. Works for players who are not connected.
    /// </summary>
    public async Task<List<MeritEntry>> GetEntriesOffline(NetUserId user)
    {
        if (BeforeOfflineReadForTest is { } hook)
            await hook(user);

        return await _db.GetMeritEntriesAsync(user);
    }

    /// <summary>
    /// The rows a user recorded for others since a time, newest first, straight from the database.
    /// </summary>
    public Task<List<MeritEntry>> GetGivenOffline(NetUserId user, DateTime since)
    {
        return _db.GetMeritEntriesGivenAsync(user, since);
    }

    /// <summary>
    /// Giver and receiver pairs with at least <paramref name="min"/> merit points since a time, largest first.
    /// Scans the ledger: for a command an admin runs by hand, nothing else.
    /// </summary>
    public Task<List<(Guid Giver, Guid Receiver, int Sum)>> GetPairSums(DateTime since, int min, int take)
    {
        return _db.GetMeritPairSumsAsync(since, min, take);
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

    /// <summary>
    /// Test hook: awaited before the rows of a player who is not connected are read. The test database
    /// answers within the call, so this is how a test holds a read open, or (by throwing) makes it fail.
    /// </summary>
    public Func<NetUserId, Task>? BeforeOfflineReadForTest;

    /// <summary>
    /// Test hook: awaited before a row is written. The test database answers within the call, so this is how
    /// a test holds a write open the way a real database does, or (by throwing) makes it fail.
    /// </summary>
    public Func<MeritEntry, Task>? BeforeStoreForTest;

    /// <summary>
    /// Test hook: treats a user as loaded with no rows, like a connected account the database does not know.
    /// </summary>
    public void LoadEmptyForTest(NetUserId user)
    {
        _players[user] = new PlayerMerits(new List<MeritEntry>(), new List<MeritEntry>());
    }

    private static bool IsOpen(int status)
    {
        return status is (int) MeritEntryStatus.Pending or (int) MeritEntryStatus.Flagged;
    }

    /// <summary>
    /// Every cached row. The same row object can come up twice (once as received, once as given).
    /// </summary>
    private IEnumerable<MeritEntry> CachedRows()
    {
        foreach (var data in _players.Values)
        {
            foreach (var row in data.Received)
            {
                yield return row;
            }

            foreach (var row in data.GivenRecent)
            {
                yield return row;
            }
        }
    }

    private sealed class PlayerMerits(List<MeritEntry> received, List<MeritEntry> givenRecent)
    {
        public readonly List<MeritEntry> Received = received;
        public readonly List<MeritEntry> GivenRecent = givenRecent;
    }
}
