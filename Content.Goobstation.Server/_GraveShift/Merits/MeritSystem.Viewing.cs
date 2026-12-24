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

// Opening another crew member's record. The rule: whoever's points you may change, you may open, and nobody
// else. Everything is decided here, on every request, from the viewer's own mind and the job it joined as;
// nothing from the client is trusted but the roster token.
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
        var session = args.SenderSession;

        // Not from the crew ledger of the PDA issued to the player: the one answer for every refusal.
        if (session.GetMind() is not { } mind || !PassesPdaRule(session, mind, ev.Pda))
        {
            AnswerView(session, ev.Token, MeritViewStatus.Refused);
            return;
        }

        _ = HandleView(session, ev.Token);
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
            || !CanViewAs(session, viewerMind, targetMind, out var targetAccount, out _, out _))
            return AnswerView(session, token, MeritViewStatus.Refused);

        // One record per account: two roster lines must not open the same history, which would prove that
        // two characters are one player.
        if (!IsNewestReceivingMind(targetMind, targetAccount))
            return AnswerView(session, token, MeritViewStatus.Unavailable);

        IReadOnlyList<StandingChange> rows;
        Dictionary<string, int> counters;
        List<string> passedExams;
        var roundsWorked = 0;
        var targetJob = CurrentJob(targetMind)?.Id ?? string.Empty;

        if (_manager.TryGetRows(targetAccount, out var loaded))
        {
            // Connected: in memory.
            rows = loaded;
            counters = _manager.GetStanding(targetAccount);
            passedExams = _manager.GetPassedExams(targetAccount);
            roundsWorked = _manager.GetJobRounds(targetAccount, targetJob);
        }
        else
        {
            // Not connected: read by the receiver index. Every write is immediate, so this is the whole
            // record. Nothing of other people's rows is kept afterwards.
            var roundId = _ticker.RoundId;
            _viewInFlight.Add(viewer);
            try
            {
                rows = await _manager.GetEntriesOffline(targetAccount);
                counters = await _manager.GetStandingOffline(targetAccount);
                passedExams = (await _manager.GetExamsOffline(targetAccount))
                    .Where(record => record.Passed)
                    .Select(record => record.Exam)
                    .Order()
                    .ToList();
                roundsWorked = (await _manager.GetJobRoundsOffline(targetAccount)).GetValueOrDefault(targetJob);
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
                || !CanViewAs(session, viewerMind, targetMind, out var accountAgain, out _, out _)
                || accountAgain != targetAccount
                || !IsNewestReceivingMind(targetMind, targetAccount))
                return AnswerView(session, token, MeritViewStatus.Refused);
        }

        // Asked again here, after any waiting, so that the data is built from what is true now.
        if (!CanViewAs(session, viewerMind, targetMind, out _, out var rank, out var changeable)
            || !TryComp<MindComponent>(targetMind, out var target)
            || !TryGetReceiver(targetMind, out _, out var departments))
            return AnswerView(session, token, MeritViewStatus.Refused);

        // A department head sees the own department and nothing else.
        var full = rank.StationWide;
        var visible = full
            ? counters.Keys.ToHashSet()
            : new HashSet<string> { rank.Department?.Id ?? string.Empty };

        var standing = counters
            .Where(pair => visible.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value);

        var left = RemainingFor(rank, viewer, targetAccount);

        var data = new MeritViewData(
            CharacterName(targetMind, target),
            targetJob,
            departments.Select(department => department.Id).ToList(),
            MovedFromOf(targetMind),
            full,
            standing,
            ViewableExams(passedExams, full, rank.Department?.Id),
            ViewableRows(rows, visible, row => MayOverturn(rank, viewer, row) ? GetHandle(row.Id) : 0),
            changeable.Select(department => department.Id).ToList(),
            left.Plus,
            left.Minus,
            roundsWorked,
            _spawnBody.TryGetValue(targetMind, out var body) ? body : null);

        var answer = AnswerView(session, token, MeritViewStatus.Ok, data);
        if (answer != null)
            _viewsThisRound[viewer] = _viewsThisRound.GetValueOrDefault(viewer) + 1;

        return answer;
    }

    /// <summary>
    /// Which passed exams a rank holder is told of. Who sees every department sees every exam; a department
    /// head sees the command exam and the exams of jobs that need points of their own department.
    /// </summary>
    private List<string> ViewableExams(List<string> passed, bool full, string? department)
    {
        if (full)
            return passed;

        var rules = ProtoMan.Index(MeritMath.Rules);

        return passed
            .Where(exam => exam == MeritMath.ExamId
                           || department != null
                           && rules.Gates.Any(gate => gate.Exam?.Id == exam && gate.Points.ContainsKey(department)))
            .ToList();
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
        out MeritRank rank,
        out List<ProtoId<DepartmentPrototype>> changeable)
    {
        targetAccount = default;
        rank = default;
        changeable = new List<ProtoId<DepartmentPrototype>>();

        return session.GetMind() == viewerMind
               && IsFitGiver(viewerMind, out _, out var account)
               && account == session.UserId
               && CanView(viewerMind, targetMind, out targetAccount, out rank, out changeable);
    }

    /// <summary>
    /// True when <paramref name="viewerMind"/> may open the record of <paramref name="targetMind"/> right
    /// now: whoever's points a rank holder may change, they may open, and nobody else. The answer is the
    /// same for every reason it is false.
    /// </summary>
    private bool CanView(
        EntityUid viewerMind,
        EntityUid targetMind,
        out NetUserId targetAccount,
        out MeritRank rank,
        out List<ProtoId<DepartmentPrototype>> changeable)
    {
        targetAccount = default;
        rank = default;
        changeable = new List<ProtoId<DepartmentPrototype>>();

        if (!_enabled
            || _ticker.RunLevel != GameRunLevel.InRound
            || !IsFitGiver(viewerMind, out _, out var viewerAccount)
            || !TryGetRank(viewerMind, out rank)
            || !Exists(targetMind))
            return false;

        // A record can be opened only when its owner can receive points: ghost roles, Central Command and
        // jobs outside every tracked department cannot be opened by anyone.
        if (!TryGetReceiver(targetMind, out targetAccount, out _))
            return false;

        return targetAccount != viewerAccount && InScope(rank, targetMind, out changeable);
    }

    /// <summary>
    /// Whether a mind may open the record of an account: of the character that record is shown under.
    /// </summary>
    private bool MayViewAccount(EntityUid viewerMind, NetUserId account)
    {
        foreach (var mindId in _crew.Keys)
        {
            if (CanView(viewerMind, mindId, out var target, out _, out _)
                && target == account
                && IsNewestReceivingMind(mindId, account))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether a mind is the newest character of its account that can receive points this round.
    /// </summary>
    private bool IsNewestReceivingMind(EntityUid mindId, NetUserId account)
    {
        foreach (var otherId in _crew.Keys)
        {
            if (otherId == mindId
                || !TryComp<MindComponent>(otherId, out var other)
                || AccountOf(other) != account
                || !TryGetReceiver(otherId, out _, out _))
                continue;

            if (IsNewerMind(otherId, mindId))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Whether mind <paramref name="a"/> joined the round after mind <paramref name="b"/>. Minds that joined
    /// at the same moment are ordered by when they were created.
    /// </summary>
    private bool IsNewerMind(EntityUid a, EntityUid b)
    {
        if (_crew.TryGetValue(a, out var recordA)
            && _crew.TryGetValue(b, out var recordB)
            && recordA.JoinedAt != recordB.JoinedAt)
            return recordA.JoinedAt > recordB.JoinedAt;

        return a.Id > b.Id;
    }

    /// <summary>
    /// What a rank holder is shown of someone else's history. Hidden rows are dropped first, then the rows
    /// of departments the viewer may not see, and only then is the list cut to <paramref name="max"/>: a
    /// head is never shown an empty history because the newest rows belong to another department.
    /// </summary>
    /// <remarks>
    /// This method is the one place that decides what a rank holder may read of another person's history.
    /// Shown: entries that count, and overturned ones, those undone at a round end and those an admin voided
    /// (the last three with their label), with the reason and the author's character name and job. Not shown:
    /// the auditor's own report lines and the reward line for them (either would tie this crew character to
    /// the account that played the auditor), and the name on an admin correction (it is an admin's account
    /// name). No row id is ever sent.
    /// </remarks>
    /// <param name="rows">Every row the person received, newest first.</param>
    /// <param name="departments">The departments the viewer may see.</param>
    /// <param name="handle">Gives the overturn handle of a row, 0 when the viewer may not overturn it.</param>
    public static List<MeritEntryData> ViewableRows(
        IReadOnlyList<StandingChange> rows,
        IReadOnlyCollection<string> departments,
        Func<StandingChange, int>? handle = null,
        int max = HistoryLength)
    {
        var shown = new List<MeritEntryData>();

        foreach (var row in rows)
        {
            if (shown.Count >= max)
                break;

            var kind = (StandingChangeKind) row.Kind;

            // An audit line that points at another line is the auditor's reward; a verdict's points at none.
            var auditors = kind == StandingChangeKind.AuditReport
                           || kind == StandingChangeKind.Audit && row.RelatedId != null;

            if (auditors || !departments.Contains(row.Department))
                continue;

            // The row id is a global running number and means nothing to anyone but the owner.
            shown.Add(EntryData(row, 0, handle?.Invoke(row) ?? 0, hideAuthor: kind == StandingChangeKind.Admin));
        }

        return shown;
    }
}
