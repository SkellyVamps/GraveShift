// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server.Database;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Roles;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.Merits;

// Opening another crew member's record. The rule: whoever you may record an entry for, you may open, and
// nobody else. Everything is decided here, on every request, from the viewer's own mind and the job it joined
// as; nothing from the client is trusted but the roster token.
public sealed partial class MeritSystem
{
    /// <summary>
    /// The shortest real time between two view requests of one player.
    /// </summary>
    public static readonly TimeSpan ViewInterval = TimeSpan.FromSeconds(0.5);

    // Round state, cleared on round restart.
    private readonly Dictionary<NetUserId, int> _viewsThisRound = new();
    private readonly Dictionary<NetUserId, TimeSpan> _lastViewRequest = new();
    private readonly HashSet<NetUserId> _viewInFlight = new();

    private void ClearViewing()
    {
        _viewsThisRound.Clear();
        _lastViewRequest.Clear();
        _viewInFlight.Clear();
    }

    private void OnViewRequest(MeritViewRequestEvent ev, EntitySessionEventArgs args)
    {
        _ = HandleView(args.SenderSession, ev.Token);
    }

    /// <summary>
    /// Answers a player's request to open the record behind a roster token. Every request is answered, never
    /// dropped, unless the player has left in the meantime.
    /// </summary>
    /// <returns>The answer that was sent to the player, or null when nothing was sent. Never faults.</returns>
    public async Task<MeritViewResultEvent?> HandleView(ICommonSession session, int token)
    {
        try
        {
            return await HandleViewInner(session, token);
        }
        catch (Exception e)
        {
            Log.Error($"Could not answer a service record view request: {e}");
            return AnswerView(session, token, MeritViewStatus.Unavailable);
        }
    }

    private async Task<MeritViewResultEvent?> HandleViewInner(ICommonSession session, int token)
    {
        var viewer = session.UserId;

        // One request per interval and one database read at a time, per player.
        var now = _timing.RealTime;
        if (_viewInFlight.Contains(viewer)
            || _lastViewRequest.TryGetValue(viewer, out var last) && now - last < ViewInterval)
            return AnswerView(session, token, MeritViewStatus.Busy);

        _lastViewRequest[viewer] = now;

        // An unknown token, a person outside the department and a person who cannot receive are told apart
        // by nothing.
        if (session.GetMind() is not { } viewerMind
            || !_tokenToMind.TryGetValue(token, out var targetMind)
            || !CanViewAs(session, viewerMind, targetMind, out var targetAccount, out _, out _, out _))
            return AnswerView(session, token, MeritViewStatus.Refused);

        // One record per account: two roster lines must not open the same history, which would prove that
        // two characters are one player.
        if (!IsNewestReceivingMind(targetMind, targetAccount))
            return AnswerView(session, token, MeritViewStatus.Unavailable);

        IReadOnlyList<MeritEntry> rows;
        if (_manager.TryGetRows(targetAccount, out var loaded))
        {
            // Connected: in memory, this round's pending rows included.
            rows = loaded;
        }
        else
        {
            // Not connected: one read by the receiver index. Every write is immediate, so this too includes
            // the pending rows. Nothing of other people's rows is kept afterwards.
            var roundId = _ticker.RoundId;
            _viewInFlight.Add(viewer);
            try
            {
                rows = await _manager.GetEntriesOffline(targetAccount);
            }
            catch (Exception e)
            {
                Log.Info($"Could not read a service record for viewing: {e}");
                return AnswerView(session, token, MeritViewStatus.Unavailable);
            }
            finally
            {
                _viewInFlight.Remove(viewer);
            }

            // The world may have changed while the database answered: everything is checked again, and it
            // must still be the same round, viewer, person and account.
            if (_ticker.RoundId != roundId
                || session.GetMind() != viewerMind
                || !_tokenToMind.TryGetValue(token, out var targetAgain)
                || targetAgain != targetMind
                || !CanViewAs(session, viewerMind, targetMind, out var accountAgain, out _, out _, out _)
                || accountAgain != targetAccount
                || !IsNewestReceivingMind(targetMind, targetAccount))
                return AnswerView(session, token, MeritViewStatus.Refused);
        }

        // Asked again here, after any waiting, so that the data is built from what is true now.
        if (!CanViewAs(session, viewerMind, targetMind, out _, out var department, out var stationWide, out var departments)
            || !TryComp<MindComponent>(targetMind, out var target))
            return AnswerView(session, token, MeritViewStatus.Refused);

        var allowed = departments.Select(d => d.Id).ToHashSet();
        var standing = _manager.ComputeStanding(rows)
            .Where(pair => stationWide || allowed.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value);

        _jobs.MindTryGetJobId(targetMind, out var jobId);
        var given = _pairRound.GetValueOrDefault((viewer, targetAccount));

        var data = new MeritViewData(
            CharacterName(targetMind, target),
            jobId?.Id ?? string.Empty,
            department.Id,
            MovedFromOf(targetMind),
            stationWide,
            standing,
            MeritManager.HasPassedExam(rows),
            ViewableRows(rows, stationWide, allowed, DateTime.UtcNow, _demeritLapseDays),
            given.Merits,
            given.Demerits);

        var answer = AnswerView(session, token, MeritViewStatus.Ok, data);
        if (answer != null)
            _viewsThisRound[viewer] = _viewsThisRound.GetValueOrDefault(viewer) + 1;

        return answer;
    }

    /// <summary>
    /// Sends the answer to the asking player only. Nothing is sent to a player who has left.
    /// </summary>
    private MeritViewResultEvent? AnswerView(
        ICommonSession session,
        int token,
        MeritViewStatus status,
        MeritViewData? data = null)
    {
        if (session.Status == SessionStatus.Disconnected
            || !_player.TryGetSessionById(session.UserId, out var current)
            || current != session)
            return null;

        var answer = new MeritViewResultEvent(token, status, data);
        RaiseNetworkEvent(answer, session);
        return answer;
    }

    /// <summary>
    /// <see cref="CanView"/> for a request that came over the network: the viewer's mind must be the one the
    /// player is in, and the player must be the account that owns it.
    /// </summary>
    private bool CanViewAs(
        ICommonSession session,
        EntityUid viewerMind,
        EntityUid targetMind,
        out NetUserId targetAccount,
        out ProtoId<DepartmentPrototype> department,
        out bool stationWide,
        out List<ProtoId<DepartmentPrototype>> departments)
    {
        targetAccount = default;
        department = default;
        stationWide = false;
        departments = new List<ProtoId<DepartmentPrototype>>();

        return session.GetMind() == viewerMind
               && IsFitGiver(viewerMind, out _, out var account)
               && account == session.UserId
               && CanView(viewerMind, targetMind, out targetAccount, out department, out stationWide, out departments);
    }

    /// <summary>
    /// True when <paramref name="viewerMind"/> may open the record of <paramref name="targetMind"/> right
    /// now. The answer is the same for every reason it is false.
    /// </summary>
    private bool CanView(
        EntityUid viewerMind,
        EntityUid targetMind,
        out NetUserId targetAccount,
        out ProtoId<DepartmentPrototype> department,
        out bool stationWide,
        out List<ProtoId<DepartmentPrototype>> departments)
    {
        targetAccount = default;
        department = default;
        stationWide = false;
        departments = new List<ProtoId<DepartmentPrototype>>();

        if (!_enabled
            || _ticker.RunLevel != GameRunLevel.InRound
            || !IsFitGiver(viewerMind, out _, out var viewerAccount)
            || !TryGetAuthority(viewerMind, out stationWide, out departments)
            || !Exists(targetMind))
            return false;

        // Question Q4 (not asked, stays as built): a record can be opened only when its owner can receive
        // entries. The Captain, the station AI, cyborgs, Central Command and ghost roles fail TryGetReceiver
        // and so cannot be opened by anyone; widening that means replacing this one condition (and giving
        // such a mind a department).
        if (!TryGetReceiver(targetMind, out targetAccount, out department))
            return false;

        // Scope is judged by the department the person is in now.
        return targetAccount != viewerAccount && InScope(targetMind, department, stationWide, departments);
    }

    /// <summary>
    /// Whether a mind is the newest character of its account that can receive entries this round.
    /// </summary>
    private bool IsNewestReceivingMind(EntityUid mindId, NetUserId account)
    {
        var query = EntityQueryEnumerator<MindComponent>();
        while (query.MoveNext(out var otherId, out var other))
        {
            if (otherId == mindId
                || AccountOf(other) != account
                || !TryGetReceiver(otherId, out _, out _))
                continue;

            if (IsNewerMind(otherId, mindId))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Whether mind <paramref name="a"/> joined the round after mind <paramref name="b"/>. A mind that was
    /// not spawned as a player (no join time) is ordered by when it was created.
    /// </summary>
    private bool IsNewerMind(EntityUid a, EntityUid b)
    {
        if (_mindJoinedAt.TryGetValue(a, out var joinedA)
            && _mindJoinedAt.TryGetValue(b, out var joinedB)
            && joinedA != joinedB)
            return joinedA > joinedB;

        return a.Id > b.Id;
    }

    /// <summary>
    /// What an authority is shown of someone else's history. Hidden rows are dropped first, then (for a
    /// department head) the rows of departments they do not head, and only then is the list cut to
    /// <paramref name="max"/>: a head is never shown an empty history because the newest rows belong to
    /// another department.
    /// </summary>
    /// <remarks>
    /// Question Q7 (not asked, stays as built): this method is the one place that decides what an authority
    /// may read of another person's entries. Shown: pending and filed entries that count, with reason, note and the giver's
    /// character name and job. Not shown: lapsed demerits, voided and struck entries, command exam results,
    /// and the name and note on an administrative entry (they hold an admin's account name and free text).
    /// The hidden rows are exactly the rows that do not count, so what is shown adds up to the standing.
    /// </remarks>
    /// <param name="rows">Every row the person received, newest first.</param>
    /// <param name="stationWide">Whether the viewer sees every department.</param>
    /// <param name="departments">The departments a viewer who is not station-wide heads.</param>
    public static List<MeritEntryData> ViewableRows(
        IReadOnlyList<MeritEntry> rows,
        bool stationWide,
        IReadOnlyCollection<string> departments,
        DateTime nowUtc,
        int lapseDays,
        int max = HistoryLength)
    {
        var shown = new List<MeritEntryData>();

        foreach (var row in rows)
        {
            if (shown.Count >= max)
                break;

            var status = (MeritEntryStatus) row.Status;
            var kind = (MeritEntryKind) row.Kind;

            if (kind == MeritEntryKind.Exam
                || status is MeritEntryStatus.Voided or MeritEntryStatus.Struck
                || MeritMath.HasLapsed(row.Amount, row.IssuedAt, nowUtc, lapseDays))
                continue;

            if (!stationWide && !departments.Contains(row.Department))
                continue;

            // The Flagged mark never leaves the server.
            if (status == MeritEntryStatus.Flagged)
                status = MeritEntryStatus.Pending;

            var admin = kind == MeritEntryKind.AdminGrant;

            shown.Add(new MeritEntryData(
                // The row id is a global running number and means nothing to anyone but the owner.
                0,
                row.Department,
                row.Amount,
                kind,
                status,
                false,
                row.ReasonId,
                admin ? null : row.Note,
                admin ? null : row.GiverName,
                row.GiverJob,
                row.RoundId,
                row.IssuedAt));
        }

        return shown;
    }
}
