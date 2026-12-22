// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Shared.Access.Components;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.PDA;
using Content.Shared.Players;
using Content.Shared.Roles;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.Merits;

// Reassignment: a department per mind for the rest of the round. It is set by a job change at the ID card
// console or by the Assign control of the Head of Personnel, Captain and AI. It changes where the person's
// future entries are stored and who their head is. It never makes anyone a giver and never moves a head.
public sealed partial class MeritSystem
{
    /// <summary>
    /// The shortest real time between two assign requests of one player.
    /// </summary>
    public static readonly TimeSpan AssignInterval = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The move of one person in a round that tells the admins.
    /// </summary>
    private const int PersonMovesAlert = 3;

    // Round state, cleared on round restart.
    private readonly Dictionary<EntityUid, MeritAssignment> _assigned = new();
    private readonly Dictionary<EntityUid, EntityUid> _cardToMind = new();
    private readonly Dictionary<EntityUid, int> _movesOf = new();
    private readonly Dictionary<NetUserId, int> _movesBy = new();
    private readonly Dictionary<NetUserId, TimeSpan> _lastAssignRequest = new();
    private readonly HashSet<EntityUid> _demoted = new();
    private int _movesThisRound;

    private sealed class MeritAssignment
    {
        public ProtoId<DepartmentPrototype> Department;
        public ProtoId<DepartmentPrototype> From;
        public TimeSpan At;
    }

    private void ClearReassignment()
    {
        _assigned.Clear();
        _cardToMind.Clear();
        _movesOf.Clear();
        _movesBy.Clear();
        _lastAssignRequest.Clear();
        _demoted.Clear();
        _movesThisRound = 0;
    }

    /// <summary>
    /// The department a mind's entries are stored under: the assignment, else the primary department of its
    /// job, which is also returned as <paramref name="home"/>. False for a mind whose job has no department.
    /// </summary>
    public bool TryGetMeritDepartment(
        EntityUid mindId,
        out ProtoId<DepartmentPrototype> department,
        out ProtoId<DepartmentPrototype> home)
    {
        department = default;
        home = default;

        if (!_jobs.MindTryGetJobId(mindId, out var jobId)
            || jobId is not { } job
            || !_jobs.TryGetPrimaryDepartment(job.Id, out var primary))
            return false;

        home = primary.ID;
        department = _assigned.TryGetValue(mindId, out var assignment) ? assignment.Department : home;
        return true;
    }

    /// <summary>
    /// The home department of a mind that is assigned elsewhere, else null.
    /// </summary>
    private string? MovedFromOf(EntityUid mindId)
    {
        return _assigned.ContainsKey(mindId) && TryGetMeritDepartment(mindId, out _, out var home)
            ? home.Id
            : null;
    }

    /// <summary>
    /// Whether a mind was moved into this department less than <paramref name="wait"/> ago. Someone who was
    /// sent back to their own department has no assignment and so no wait.
    /// </summary>
    private bool MovedInTooRecently(EntityUid mindId, ProtoId<DepartmentPrototype> department, TimeSpan wait)
    {
        // Question Q6 (switch: MeritCVars.MovedInWait, default off: the owner removed the wait).
        return _cfg.GetCVar(MeritCVars.MovedInWait)
               && _assigned.TryGetValue(mindId, out var assignment)
               && assignment.Department == department
               && _ticker.RoundDuration() - assignment.At < wait;
    }

    /// <summary>
    /// Whether a mind can be moved to another department at all, by either path.
    /// </summary>
    private bool IsMovable(EntityUid mindId)
    {
        // Question Q5 (not asked, stays as built): a mind that joined as an authority (the six heads, Captain,
        // AI) is never moved. This is the one condition that says so, for the console and for the Assign
        // control.
        return !TryGetJobAuthority(mindId, out _, out _);
    }

    /// <summary>
    /// Whether the player in this mind gets the Assign control and may use it.
    /// </summary>
    private bool CanAssign(ICommonSession session, EntityUid mindId)
    {
        return TryGetRules(out var rules)
               && session.GetMind() == mindId
               && IsFitGiver(mindId, out _, out var account)
               && account == session.UserId
               && _jobs.MindTryGetJobId(mindId, out var jobId)
               && jobId is { } job
               && rules.Assigners.Contains(job)
               // An assigner must also be an authority. With the shipped rules every assigner is station-wide
               // (a test pins it), so this only matters for Q3, where a demoted head of personnel or captain
               // loses the control with the rest. The control travels in the authority's state, so a job that
               // is listed under assigners but is no authority could not be shown it either.
               && TryGetAuthority(mindId, out _, out _);
    }

    /// <summary>
    /// Remembers which ID card a character spawned with: the card in the id slot, or the one inside the PDA
    /// there. Only that card moves its owner when the ID card console writes a job to it.
    /// </summary>
    private void RememberSpawnCard(EntityUid mob, EntityUid mindId)
    {
        if (!_inventory.TryGetSlotEntity(mob, "id", out var item))
            return;

        EntityUid? card = null;
        if (HasComp<IdCardComponent>(item))
            card = item;
        else if (TryComp<PdaComponent>(item, out var pda))
            card = pda.ContainedId;

        if (card is { } found)
            _cardToMind[found] = mindId;
    }

    #region ID card console

    private void OnIdJobWritten(ref IdCardJobWrittenEvent ev)
    {
        if (!_enabled
            || _ticker.RunLevel != GameRunLevel.InRound
            || !_cardToMind.TryGetValue(ev.Card, out var mindId)
            || !TryComp<MindComponent>(mindId, out var mind))
            return;

        _player.TryGetSessionByEntity(ev.Actor, out var actor);
        var who = actor?.Name ?? "nobody";
        var whom = AccountOf(mind) is { } account ? PlayerName(account) : "nobody";

        // A write whose previous job says nothing about what the person at the console chose. The console's
        // window then shows its default job and sends it with every save, a rename included.
        // 1. A card with no job behind it: its station record is gone (cryostorage, a clerical error,
        //    deleted) and nothing ever stored a job on the card.
        // 2. A job the window cannot show (an event job that nobody can pick).
        // Either way the write has stored the new job, so a second, deliberate change is a change.
        string? unclear = null;
        if (ev.PreviousJob == null)
        {
            unclear = "had no job on record";
        }
        else if (ev.PreviousJob != ev.NewJob
                 && ProtoMan.TryIndex(ev.PreviousJob.Value, out var previous)
                 && !(previous.OverrideConsoleVisibility ?? previous.SetPreference))
        {
            unclear = $"stood for {ev.PreviousJob}, which the console cannot show";
        }

        if (!IsMovable(mindId))
        {
            OnAuthorityJobWritten(ref ev, mindId, mind, who, whom, unclear);
            return;
        }

        if (unclear != null)
        {
            AdminLog(LogImpact.Low,
                $"ID card console, used by {who}: the card of {whom} ({EntryName(mindId)}) {unclear}; {ev.NewJob} was written and nobody was moved");
            return;
        }

        if (ev.PreviousJob == ev.NewJob)
            return;

        if (!TryGetRules(out var rules)
            || !TryGetReceiver(mindId, out _, out _)
            || !_jobs.TryGetPrimaryDepartment(ev.NewJob.Id, out var target)
            || !rules.Departments.Contains(target.ID))
            return;

        Assign(mindId, target.ID, actor, console: true);
    }

    /// <summary>
    /// The job the ID card console's window picks for a card that has none, and so sends with every save of
    /// such a card. The same as <c>IdCardConsoleWindow._defaultJob</c> in the client; a test compares them.
    /// </summary>
    public static readonly ProtoId<JobPrototype> ConsoleDefaultJob = "Passenger";

    /// <summary>
    /// A job was written to the spawn card of a mind that joined as an authority. Its service record never
    /// moves (Q5). Question Q3 (switch: MeritCVars.ConsoleDemotes, default on): a job other than the one the
    /// mind joined as takes its authority away, and the job it joined as gives it back. Only a mind that
    /// joined as an authority ever gets here: the console takes authority away and gives it back, and never
    /// grants it. The demotion is remembered whatever the switch says, so that the switch can be flipped
    /// during a round; it is only read when the switch is on.
    /// </summary>
    /// <param name="unclear">Why the previous job says nothing about a choice, null when it does.</param>
    private void OnAuthorityJobWritten(
        ref IdCardJobWrittenEvent ev,
        EntityUid mindId,
        MindComponent mind,
        string who,
        string whom,
        string? unclear)
    {
        var card = $"ID card console, used by {who}: the card of {whom} ({EntryName(mindId)})";
        var joined = _jobs.MindTryGetJobId(mindId, out var joinedId) ? joinedId : null;

        // Written to the job they joined as. That restores a demoted head whatever the card stood for
        // before: the station record may have gone since the demotion (cryostorage, a clerical error), and
        // then the card names no previous job at all. Nobody chooses a head's own job by accident, and only
        // a mind that was demoted, so one that joined as an authority, has anything to get back.
        if (joined != null && joined == ev.NewJob)
        {
            if (unclear != null)
            {
                AdminLog(LogImpact.Low, $"{card} {unclear}; {ev.NewJob} was written and nobody was moved");
            }
            else if (ev.PreviousJob != ev.NewJob)
            {
                AdminLog(LogImpact.Low,
                    $"{card} was written from {ev.PreviousJob} to {ev.NewJob}; an authority's service record does not move");
            }

            if (_demoted.Remove(mindId))
                TellDemotion(mindId, mind, false, who, whom, joined);

            return;
        }

        if (ev.PreviousJob == ev.NewJob)
            return;

        if (unclear != null)
        {
            // The window's default job comes with every save of such a card, a rename included, so it is
            // no demotion. Any other job was picked from the list by hand, so it is one. The default job
            // is stored on the card by this write; a later write to another job demotes as usual.
            if (ev.NewJob == ConsoleDefaultJob)
            {
                var missed = !_demoted.Contains(mindId) && _cfg.GetCVar(MeritCVars.ConsoleDemotes);
                AdminLog(missed ? LogImpact.Medium : LogImpact.Low,
                    $"{card} {unclear}; {ev.NewJob} was written, which the console sends with every save of such a card, so nobody was moved and nobody lost any authority. A write to any other job takes it away");
                return;
            }

            AdminLog(LogImpact.Low,
                $"{card} {unclear}; {ev.NewJob} was written; an authority's service record does not move");
        }
        else
        {
            AdminLog(LogImpact.Low,
                $"{card} was written from {ev.PreviousJob} to {ev.NewJob}; an authority's service record does not move");
        }

        if (_demoted.Add(mindId))
            TellDemotion(mindId, mind, true, who, whom, joined);
    }

    /// <summary>
    /// Tells the admin log, the head and every window that a head lost or got back their authority at the
    /// ID card console. Nothing is said while the switch of Q3 is off.
    /// </summary>
    private void TellDemotion(
        EntityUid mindId,
        MindComponent mind,
        bool demoted,
        string who,
        string whom,
        ProtoId<JobPrototype>? joined)
    {
        if (!_cfg.GetCVar(MeritCVars.ConsoleDemotes))
            return;

        AdminLog(LogImpact.Medium,
            demoted
                ? $"ID card console, used by {who}: {whom} ({EntryName(mindId)}) lost the authority to record entries, open records and assign until the card is written back to {joined}"
                : $"ID card console, used by {who}: the card of {whom} ({EntryName(mindId)}) was written back to {joined}; their authority in the service record is restored");

        // The head is told, and like every console notice it names nobody. Only a player who is this
        // character now is told. Assigning is named only to a job that could assign.
        if (AccountOf(mind) is { } head
            && _player.TryGetSessionById(head, out var headSession)
            && headSession.GetMind() == mindId)
        {
            var jobName = _jobs.MindTryGetJob(mindId, out var joinedJob) ? joinedJob.LocalizedName : string.Empty;
            var assigner = joined is { } job && TryGetRules(out var rules) && rules.Assigners.Contains(job);
            Tell(headSession,
                Loc.GetString(demoted ? "merits-demote-notice" : "merits-demote-restored",
                    ("job", jobName),
                    ("assigner", assigner ? "true" : "false")));
        }

        SendStateToAll();
    }

    #endregion

    #region Assign control

    private void OnAssignRequest(MeritAssignRequestEvent ev, EntitySessionEventArgs args)
    {
        HandleAssign(args.SenderSession, ev.Token, ev.Department);
    }

    /// <summary>
    /// Answers a player's request to assign the crew member behind a roster token to a department, or with
    /// a null department back to their own.
    /// </summary>
    /// <returns>The answer that was sent to the player.</returns>
    public MeritAssignResultEvent HandleAssign(ICommonSession session, int token, string? department)
    {
        var success = TryAssign(session, token, department, out var message);
        var answer = new MeritAssignResultEvent(success, message);
        RaiseNetworkEvent(answer, session);
        return answer;
    }

    private bool TryAssign(ICommonSession session, int token, string? department, out string message)
    {
        var assigner = session.UserId;

        var now = _timing.RealTime;
        if (_lastAssignRequest.TryGetValue(assigner, out var last) && now - last < AssignInterval)
        {
            message = Loc.GetString("merits-assign-fail-busy");
            return false;
        }

        _lastAssignRequest[assigner] = now;

        // One answer for everything that is not named below.
        message = Loc.GetString("merits-assign-fail");

        if (!_enabled
            || _ticker.RunLevel != GameRunLevel.InRound
            || !TryGetRules(out var rules)
            || session.GetMind() is not { } assignerMind
            || !CanAssign(session, assignerMind)
            || !_tokenToMind.TryGetValue(token, out var targetMind)
            || !Exists(targetMind)
            || !TryComp<MindComponent>(targetMind, out var target)
            || !TryGetReceiver(targetMind, out var targetAccount, out var current)
            || targetAccount == assigner
            || !TryGetMeritDepartment(targetMind, out _, out var home))
            return false;

        if (!IsMovable(targetMind))
        {
            message = Loc.GetString("merits-assign-fail-head");
            return false;
        }

        // The department the client names is only ever compared with the ids the rules list. It is never
        // used as a prototype id, written to a log or sent back.
        ProtoId<DepartmentPrototype>? wanted = null;
        if (department == null)
        {
            wanted = home;
        }
        else
        {
            foreach (var known in rules.Departments)
            {
                if (string.Equals(known.Id, department, StringComparison.Ordinal))
                    wanted = known;
            }
        }

        if (wanted is not { } to)
            return false;

        if (to == current)
        {
            message = Loc.GetString("merits-assign-fail-same");
            return false;
        }

        Assign(targetMind, to, session, console: false);

        message = Loc.GetString("merits-assign-ok",
            ("name", CharacterName(targetMind, target)),
            ("department", DepartmentName(to)));
        return true;
    }

    #endregion

    /// <summary>
    /// Moves a mind to a department: sets, replaces or (for the home department) removes its assignment, and
    /// tells the admin log, the person, and the heads of the department they left and the one they joined.
    /// The caller has checked that the move is allowed.
    /// </summary>
    /// <param name="actor">The player who made the move, if any.</param>
    /// <param name="console">Whether it was made at the ID card console and not with the Assign control.</param>
    /// <returns>False when the mind is in that department already: nothing happens and nobody is told.</returns>
    private bool Assign(EntityUid mindId, ProtoId<DepartmentPrototype> to, ICommonSession? actor, bool console)
    {
        if (!TryComp<MindComponent>(mindId, out var mind)
            || !TryGetMeritDepartment(mindId, out var from, out var home)
            || from == to)
            return false;

        if (to == home)
        {
            _assigned.Remove(mindId);
        }
        else
        {
            _assigned[mindId] = new MeritAssignment
            {
                Department = to,
                From = from,
                At = _ticker.RoundDuration(),
            };
        }

        var moves = _movesOf[mindId] = _movesOf.GetValueOrDefault(mindId) + 1;
        _movesThisRound++;

        var movesByActor = 0;
        if (actor != null)
            movesByActor = _movesBy[actor.UserId] = _movesBy.GetValueOrDefault(actor.UserId) + 1;

        var account = AccountOf(mind);
        var whom = $"{(account is { } known ? PlayerName(known) : "nobody")} ({EntryName(mindId)})";

        // Who did it, for the admins and (on the Assign path only) for the crew.
        var actorJob = string.Empty;
        var actorName = string.Empty;
        if (actor?.GetMind() is { } actorMind && TryComp<MindComponent>(actorMind, out var actorMindComp))
        {
            actorName = CharacterName(actorMind, actorMindComp);
            if (_jobs.MindTryGetJob(actorMind, out var job))
                actorJob = job.LocalizedName;
        }

        var who = console
            ? $"ID card console, used by {actor?.Name ?? "nobody"}"
            : $"{actor?.Name ?? "nobody"} ({actorName}, {actorJob})";

        AdminLog(LogImpact.Medium,
            $"{who} moved {whom} from {from} to {to} in the service record (move {moves} of this person this round)");

        if (moves == PersonMovesAlert && account is { } moved)
            Alert("moved", moved, default, $"{whom} has been moved between departments {moves} times this round.");

        var watch = _cfg.GetCVar(MeritCVars.WatchRoundMoves);
        if (actor != null && watch > 0 && movesByActor >= watch)
        {
            Alert("moves", actor.UserId, default,
                $"{actor.Name} has moved people between departments {movesByActor} times this round.");
        }

        // The person. A stolen ID must not unmask whoever used it, so the console path names nobody.
        // Only a player who is this character now is told: someone who has since come back as another
        // character, taken a ghost role or left for the lobby has no assignment there, and "you" would be
        // wrong. Their window is still refreshed below.
        if (account is { } told
            && _player.TryGetSessionById(told, out var session)
            && session.GetMind() == mindId)
        {
            Tell(session,
                console
                    ? Loc.GetString("merits-assign-notice-console", ("department", DepartmentName(to)))
                    : Loc.GetString("merits-assign-notice-app",
                        ("job", actorJob),
                        ("name", actorName),
                        ("department", DepartmentName(to))));
        }

        // The heads of the department they left and of the one they joined.
        if (TryGetRules(out var rules))
        {
            var notice = Loc.GetString("merits-assign-notice-head",
                ("name", CharacterName(mindId, mind)),
                ("old", DepartmentName(from)),
                ("new", DepartmentName(to)),
                ("by", console ? string.Empty : Loc.GetString("merits-assign-by", ("job", actorJob), ("name", actorName))));

            foreach (var head in _player.Sessions)
            {
                // The assigner has the answer in the window. Whoever used the console gets no answer there,
                // so a head who made the transfer at the console is told like any other head.
                if (!console && head == actor
                    || head.GetMind() is not { } headMind
                    || headMind == mindId
                    || !IsFitGiver(headMind, out _, out _)
                    || !TryGetAuthority(headMind, out _, out _)
                    || !_jobs.MindTryGetJobId(headMind, out var headJob)
                    || headJob is not { } headJobId
                    || !rules.Heads.TryGetValue(headJobId, out var headed)
                    || !headed.Contains(from) && !headed.Contains(to))
                    continue;

                Tell(head, notice);
            }
        }

        if (account is { } owner && _player.TryGetSessionById(owner, out var ownerSession))
            SendState(ownerSession);

        RefreshAuthorities();
        return true;
    }
}
