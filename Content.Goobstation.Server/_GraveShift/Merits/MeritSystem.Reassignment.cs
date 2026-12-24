// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server.Database;
using Content.Shared.Access.Components;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.PDA;
using Content.Shared.Players;
using Content.Shared.Roles;
using Content.Shared.StationRecords;
using Content.Shared.StationRecords.Components;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.Merits;

// Job changes: the job a mind holds in the service record for the rest of the round. It is set with the crew
// ledger, or follows a job that the ID card console writes to the card the person joined with. It decides
// which counters the person's points go to from then on and who their head is. The crew manifest follows;
// the ID card (title, icon, access), the mind's job and the playtime never do. A job change never gives
// anyone a rank: a rank comes with the job a mind joined as, is lost while the mind is moved elsewhere, and
// comes back when it is moved back.
public sealed partial class MeritSystem
{
    /// <summary>
    /// The shortest real time between two job change requests of one player.
    /// </summary>
    public static readonly TimeSpan AssignInterval = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The move of one person in a round that tells the admins.
    /// </summary>
    private const int PersonMovesAlert = 3;

    // Round state, cleared on round restart.
    private readonly Dictionary<EntityUid, MeritAssignment> _assigned = new();
    private readonly Dictionary<EntityUid, EntityUid> _cardToMind = new();
    private readonly Dictionary<EntityUid, EntityUid> _spawnCard = new();
    // The station record each character spawned with: every card linked to it is in that character's name.
    private readonly Dictionary<EntityUid, StationRecordKey> _spawnRecord = new();
    // Cards written by the console that their station record did not follow: what the card was given.
    private readonly Dictionary<EntityUid, (string? Job, string Title)> _keptCards = new();
    private readonly Dictionary<EntityUid, int> _movesOf = new();
    private readonly Dictionary<NetUserId, int> _movesBy = new();
    private readonly Dictionary<ProtoId<JobPrototype>, int> _movesBySeat = new();
    private readonly Dictionary<NetUserId, TimeSpan> _lastAssignRequest = new();
    private int _movesThisRound;

    private sealed class MeritAssignment
    {
        public ProtoId<JobPrototype> Job;
        public TimeSpan At;
    }

    private void ClearReassignment()
    {
        _assigned.Clear();
        _cardToMind.Clear();
        _spawnCard.Clear();
        _spawnRecord.Clear();
        _keptCards.Clear();
        _movesOf.Clear();
        _movesBy.Clear();
        _movesBySeat.Clear();
        _lastAssignRequest.Clear();
        _movesThisRound = 0;
    }

    /// <summary>
    /// The job a mind holds in the service record now: the one it was moved to, else the one it spawned
    /// with. Null for a mind that did not spawn as crew.
    /// </summary>
    public ProtoId<JobPrototype>? CurrentJob(EntityUid mindId)
    {
        if (!_crew.TryGetValue(mindId, out var record))
            return null;

        return _assigned.TryGetValue(mindId, out var assignment) ? assignment.Job : record.Job;
    }

    /// <summary>
    /// The tracked departments of the job a mind spawned with: every one whose role list holds the job.
    /// Empty for a mind that did not spawn as crew and for a job in no tracked department.
    /// </summary>
    public List<ProtoId<DepartmentPrototype>> HomeDepartments(EntityUid mindId)
    {
        return TryGetRules(out var rules) && _crew.TryGetValue(mindId, out var record)
            ? MeritMath.DepartmentsOf(rules, ProtoMan, record.Job)
            : new List<ProtoId<DepartmentPrototype>>();
    }

    /// <summary>
    /// The tracked departments a mind belongs to now: those of the job it holds in the service record.
    /// </summary>
    public List<ProtoId<DepartmentPrototype>> DepartmentsOf(EntityUid mindId)
    {
        return TryGetRules(out var rules) && CurrentJob(mindId) is { } job
            ? MeritMath.DepartmentsOf(rules, ProtoMan, job)
            : new List<ProtoId<DepartmentPrototype>>();
    }

    /// <summary>
    /// The one department a job is shown under: its first tracked department that is not Command, else the
    /// department the game itself files the job under.
    /// </summary>
    private string ShownDepartment(ProtoId<JobPrototype> job)
    {
        if (TryGetRules(out var rules)
            && MeritMath.HeaderDepartment(
                MeritMath.DepartmentsOf(rules, ProtoMan, job).Select(department => department.Id).ToList()) is { } tracked)
            return tracked;

        return _jobs.TryGetPrimaryDepartment(job.Id, out var primary) ? primary.ID : string.Empty;
    }

    /// <summary>
    /// The job a mind joined as when it has been moved to another one, else null.
    /// </summary>
    private string? MovedFromOf(EntityUid mindId)
    {
        return _assigned.ContainsKey(mindId) && _crew.TryGetValue(mindId, out var record) ? record.Job.Id : null;
    }

    /// <summary>
    /// Whether a mind was moved into this department too recently for its head to change the person's
    /// points. Off as shipped. Someone who was moved back to their own job has no wait.
    /// </summary>
    private bool MovedInTooRecently(EntityUid mindId, ProtoId<DepartmentPrototype> department)
    {
        var wait = _cfg.GetCVar(MeritCVars.MovedInWait);

        return wait > 0
               && _assigned.TryGetValue(mindId, out var assignment)
               && !HomeDepartments(mindId).Contains(department)
               && _ticker.RoundDuration() - assignment.At < TimeSpan.FromMinutes(wait);
    }

    /// <summary>
    /// How many job changes one seat may make in a round.
    /// </summary>
    public int MoveLimit()
    {
        return Math.Max(_cfg.GetCVar(MeritCVars.MovesPerRound), 0);
    }

    /// <summary>
    /// How many job changes a rank holder's seat may still make this round.
    /// </summary>
    public int MovesLeft(MeritRank rank)
    {
        return Math.Max(MoveLimit() - _movesBySeat.GetValueOrDefault(rank.Seat), 0);
    }

    /// <summary>
    /// Whether moving a mind takes a rank away, and so uses up one of the mover's overturns: it holds the
    /// rank of the job it joined as and has not been moved out of that job yet.
    /// </summary>
    private bool MoveCostsOverturn(EntityUid mindId)
    {
        return !_assigned.ContainsKey(mindId) && TryGetSpawnRank(mindId, out _);
    }

    /// <summary>
    /// Whether a job is its own kind of body (the station AI, a cyborg). Such a mind is never moved, and
    /// nobody is ever moved to such a job.
    /// </summary>
    private bool IsSyntheticJob(ProtoId<JobPrototype> job)
    {
        return !ProtoMan.TryIndex(job, out var proto) || proto.JobEntity != null;
    }

    /// <summary>
    /// Whether a rank holder may move a mind to another job at all: it is within their reach for points,
    /// it is not a synthetic, and a head (who has no overturn to pay with) is not asked to move someone
    /// who holds a rank.
    /// </summary>
    private bool IsMovable(MeritRank rank, EntityUid mindId)
    {
        return _crew.TryGetValue(mindId, out var record)
               && !IsSyntheticJob(record.Job)
               && InScope(rank, mindId, out _)
               && (!MoveCostsOverturn(mindId) || OverturnLimit(rank) > 0);
    }

    /// <summary>
    /// Whether a rank holder may give a mind this job. The Captain, the station AI and the Head of
    /// Personnel pick from every department people can be moved to; a department head only from their own.
    /// The job a person joined as can always be given back by the ranks above the heads, except that only
    /// the Captain and the station AI put anyone back into one of their own two jobs.
    /// </summary>
    private bool MayGive(MeritRank rank, EntityUid mindId, ProtoId<JobPrototype> job)
    {
        if (!TryGetRules(out var rules) || !_crew.TryGetValue(mindId, out var record) || IsSyntheticJob(job))
            return false;

        if (rank.Kind == MeritRankKind.Head)
        {
            return rank.Department is { } own && MeritMath.JobsOffered(rules, ProtoMan, own).Contains(job);
        }

        if (job == record.Job)
            return rank.Kind == MeritRankKind.Top || !rules.Top.Contains(job);

        foreach (var department in rules.Assignable)
        {
            if (MeritMath.JobsOffered(rules, ProtoMan, department).Contains(job))
                return true;
        }

        return false;
    }

    /// <summary>
    /// The point-gated jobs below command that a rank holder may give a person and that the person lacks the
    /// points for. They may be given all the same; the list only marks them. Jobs the viewer cannot give are
    /// left out: a department head must not learn about the points of other departments.
    /// </summary>
    private List<string> JobsShort(MeritRank rank, EntityUid mindId, NetUserId account)
    {
        var missing = new List<string>();
        if (!TryGetRules(out var rules) || !_manager.IsLoaded(account))
            return missing;

        var standing = _manager.GetStanding(account);
        foreach (var gate in rules.Gates)
        {
            if (!rules.IsRankJob(gate.Job)
                && MayGive(rank, mindId, gate.Job)
                && !StandingMath.MeetsGate(gate.Points, standing))
                missing.Add(gate.Job.Id);
        }

        return missing;
    }

    /// <summary>
    /// Remembers which ID card a character spawned with: the card in the id slot, or the one inside the PDA
    /// there. Only that card moves its owner when the ID card console writes a job to it, and the key on it
    /// finds the person's line in the crew manifest.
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

        if (card is not { } found)
            return;

        _cardToMind[found] = mindId;
        _spawnCard[mindId] = found;

        if (TryComp<StationRecordKeyStorageComponent>(found, out var storage) && storage.Key is { } key)
            _spawnRecord[mindId] = key;
    }

    /// <summary>
    /// Whether a card is in a character's own name: the card they joined with, or any card linked to their
    /// own station record, a replacement card included.
    /// </summary>
    private bool IsOwnCard(EntityUid card, EntityUid mindId)
    {
        if (_cardToMind.TryGetValue(card, out var owner) && owner == mindId)
            return true;

        return _spawnRecord.TryGetValue(mindId, out var own)
               && TryComp<StationRecordKeyStorageComponent>(card, out var storage)
               && storage.Key is { } key
               && key.Equals(own);
    }

    #region ID card console

    /// <summary>
    /// The job the ID card console's window picks for a card that has none, and so sends with every save of
    /// such a card. The same as <c>IdCardConsoleWindow._defaultJob</c> in the client; a test compares them.
    /// </summary>
    public static readonly ProtoId<JobPrototype> ConsoleDefaultJob = "Passenger";

    /// <summary>
    /// An antagonist who writes a card in their own name (see <see cref="IsOwnCard"/>) changes the card only:
    /// the crew manifest and the service record keep the job they had.
    /// </summary>
    private void OnIdJobRecording(ref IdCardJobRecordAttemptEvent ev)
    {
        if (!_enabled
            || _ticker.RunLevel != GameRunLevel.InRound
            || !_player.TryGetSessionByEntity(ev.Actor, out var actor)
            || actor.GetMind() is not { } mindId
            || !IsOwnCard(ev.Card, mindId)
            || !TryComp<MindComponent>(mindId, out var mind)
            || !HasCountedAntagRole(mindId, mind))
        {
            FollowWrite(ref ev);
            return;
        }

        ev.KeepRecordJob = true;
        RememberKeptWrite(ev, mindId, actor);
    }

    /// <summary>
    /// A write the records follow. One that names a job changes it: the card, and every other card linked to
    /// the same record, stands for the record again. One that names none (an access change, a rename) still
    /// carries the title on the card; on a card an antagonist wrote to themselves that title is not the
    /// record's, so the record keeps its own.
    /// </summary>
    private void FollowWrite(ref IdCardJobRecordAttemptEvent ev)
    {
        if (ev.NewJob == null)
        {
            ev.KeepRecordJob |= _keptCards.ContainsKey(ev.Card);
            return;
        }

        _keptCards.Remove(ev.Card);
        if (TryComp<StationRecordKeyStorageComponent>(ev.Card, out var storage) && storage.Key is { } key)
            ShowRecordJob(key);
    }

    /// <summary>
    /// The job in a station record changed: the console shows it again for every card linked to that record.
    /// Their titles stay remembered, so that a later save that only sends one along does not undo the record's.
    /// </summary>
    private void ShowRecordJob(StationRecordKey key)
    {
        foreach (var (card, kept) in _keptCards.ToList())
        {
            if (TryComp<StationRecordKeyStorageComponent>(card, out var storage)
                && storage.Key is { } linked
                && linked.Equals(key))
                _keptCards[card] = (null, kept.Title);
        }
    }

    private void OnIdJobShown(ref IdCardJobShownEvent ev)
    {
        if (_keptCards.TryGetValue(ev.Card, out var kept) && kept.Job != null)
            ev.Job = kept.Job;
    }

    /// <summary>
    /// Remembers what a card was given that the records did not follow, and writes the admin log line for it.
    /// Nothing is logged when the write changes neither the job nor the title of the card.
    /// </summary>
    private void RememberKeptWrite(IdCardJobRecordAttemptEvent ev, EntityUid mindId, ICommonSession actor)
    {
        GeneralStationRecord? record = null;
        if (TryComp<StationRecordKeyStorageComponent>(ev.Card, out var storage) && storage.Key is { } key)
            _records.TryGetRecord(key, out record);

        var recorded = record?.JobPrototype ?? CurrentJob(mindId)?.Id;
        var before = _keptCards.TryGetValue(ev.Card, out var last)
            ? last
            : (Job: recorded, Title: record?.JobTitle ?? ev.NewJobTitle);
        var now = (Job: ev.NewJob?.Id ?? before.Job, Title: ev.NewJobTitle);
        _keptCards[ev.Card] = now;

        if (now == before)
            return;

        // The title was typed by a player, so it is not written to the log.
        var written = ev.NewJob?.Id ?? "a job title";
        AdminLog(LogImpact.Medium,
            $"ID card console: {actor.Name} ({EntryName(mindId)}), an antagonist, wrote {written} to their own card; the card changed, the station record and the service record keep {recorded ?? "no job"}");
    }

    private void OnIdJobWritten(ref IdCardJobWrittenEvent ev)
    {
        if (!_enabled
            || _ticker.RunLevel != GameRunLevel.InRound
            || !_cardToMind.TryGetValue(ev.Card, out var mindId)
            || !TryComp<MindComponent>(mindId, out var mind)
            || !_crew.TryGetValue(mindId, out var record)
            || IsSyntheticJob(record.Job)
            || !TryGetRules(out var rules))
            return;

        _player.TryGetSessionByEntity(ev.Actor, out var actor);
        var who = actor?.Name ?? "nobody";
        var whom = AccountOf(mind) is { } account ? PlayerName(account) : "nobody";
        var card = $"ID card console, used by {who}: the card of {whom} ({EntryName(mindId)})";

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

        // Someone who joined in a rank job and holds its rank. Nobody picks such a person's own job, or any
        // job but the window's default, by accident.
        var authority = TryGetSpawnRank(mindId, out _);

        // Written to the job the person joined as: they are moved back, whatever the card stood for.
        // For a head that restores the rank: the station record may have gone since they were moved
        // (cryostorage, a clerical error), and then the card names no previous job at all.
        if (ev.NewJob == record.Job)
        {
            if (unclear != null && (!authority || !_assigned.ContainsKey(mindId)))
            {
                AdminLog(LogImpact.Low, $"{card} {unclear}; {ev.NewJob} was written and nobody was moved");
                return;
            }

            if (_assigned.ContainsKey(mindId) && PassesBodyRule(mindId, mind))
                Move(mindId, record.Job, actor, null, console: true, ConsoleReason());

            return;
        }

        if (unclear != null)
        {
            // The window's default job comes with every save of such a card, a rename included, so it moves
            // nobody. On the card of a head any other job was picked from the list by hand, so it does.
            if (!authority || ev.NewJob == ConsoleDefaultJob)
            {
                var missed = authority && !_assigned.ContainsKey(mindId) && _cfg.GetCVar(MeritCVars.ConsoleDemotes);
                AdminLog(missed ? LogImpact.Medium : LogImpact.Low,
                    authority
                        ? $"{card} {unclear}; {ev.NewJob} was written, which the console sends with every save of such a card, so nobody was moved and nobody lost any authority. A write to any other job takes it away"
                        : $"{card} {unclear}; {ev.NewJob} was written and nobody was moved");
                return;
            }
        }
        else if (ev.PreviousJob == ev.NewJob)
        {
            return;
        }

        // The service record has the job already: it was given with the crew ledger first and the card
        // follows now. One history line, not two.
        if (CurrentJob(mindId) == ev.NewJob || !PassesBodyRule(mindId, mind) || IsSyntheticJob(ev.NewJob))
            return;

        // A job the crew ledger could not give (a command job, a job outside the departments people are
        // moved to) moves no ordinary crew member: the card says so, the service record does not. A head's
        // record follows whatever is written, and the head loses the rank.
        if (!authority)
        {
            var given = false;
            foreach (var department in rules.Assignable)
                given |= MeritMath.JobsOffered(rules, ProtoMan, department).Contains(ev.NewJob);

            if (!given)
            {
                AdminLog(LogImpact.Low,
                    $"{card} was written to {ev.NewJob}, a job the service record does not move anyone to; nobody was moved");
                return;
            }
        }

        Move(mindId, ev.NewJob, actor, null, console: true, ConsoleReason());
    }

    private string ConsoleReason()
    {
        return Loc.GetString("merits-move-reason-console");
    }

    #endregion

    #region Crew ledger

    private void OnJobChangeRequest(MeritJobChangeRequestEvent ev, EntitySessionEventArgs args)
    {
        HandleJobChange(args.SenderSession, ev.Token, ev.Job, ev.Reason, ev.Pda);
    }

    /// <summary>
    /// Answers a player's request, as it comes from a client, to move the crew member behind a roster token
    /// to another job. The request must come from the crew ledger of the PDA issued to the player.
    /// </summary>
    /// <returns>The answer that was sent to the player.</returns>
    public MeritJobChangeResultEvent HandleJobChange(ICommonSession session, int token, string job, string reason, NetEntity? pda)
    {
        bool success;
        string message;

        if (session.GetMind() is not { } mind || !PassesPdaRule(session, mind, pda))
        {
            success = false;
            message = Loc.GetString("merits-ledger-fail-pda");
        }
        else
        {
            success = TryChangeJob(session, token, job, reason, out message);
        }

        var answer = new MeritJobChangeResultEvent(success, message);
        RaiseNetworkEvent(answer, session);
        return answer;
    }

    /// <summary>
    /// Moves the crew member behind a roster token to another job in the service record, if every rule
    /// allows it. Where the request came from (the PDA) is not asked here.
    /// </summary>
    public bool TryChangeJob(ICommonSession session, int token, string job, string reason, out string message)
    {
        var mover = session.UserId;

        var now = _timing.RealTime;
        if (_lastAssignRequest.TryGetValue(mover, out var last) && now - last < AssignInterval)
        {
            message = Loc.GetString("merits-move-fail-busy");
            return false;
        }

        _lastAssignRequest[mover] = now;

        // One answer for everything that is not named below.
        message = Loc.GetString("merits-move-fail");

        if (!_enabled
            || _ticker.RunLevel != GameRunLevel.InRound
            || !TryGetRules(out var rules)
            || session.GetMind() is not { } moverMind
            || !IsFitGiver(moverMind, out _, out var moverAccount)
            || moverAccount != mover
            || !TryGetRank(moverMind, out var rank)
            || !_tokenToMind.TryGetValue(token, out var targetMind)
            || !Exists(targetMind)
            || !TryComp<MindComponent>(targetMind, out var target)
            || !_crew.TryGetValue(targetMind, out var record)
            || !TryGetReceiver(targetMind, out var targetAccount, out _)
            || targetAccount == mover
            || !InScope(rank, targetMind, out _))
            return false;

        if (IsSyntheticJob(record.Job))
        {
            message = Loc.GetString("merits-move-fail-synthetic");
            return false;
        }

        // The job the client names is only ever compared with the ids of the jobs that may be given. It is
        // never used as a prototype id, written to a log or sent back.
        ProtoId<JobPrototype>? wanted = null;
        foreach (var known in ProtoMan.EnumeratePrototypes<JobPrototype>())
        {
            if (string.Equals(known.ID, job, StringComparison.Ordinal) && MayGive(rank, targetMind, known.ID))
                wanted = known.ID;
        }

        if (wanted is not { } to)
        {
            message = Loc.GetString("merits-move-fail-job");
            return false;
        }

        if (CurrentJob(targetMind) == to)
        {
            message = Loc.GetString("merits-move-fail-same");
            return false;
        }

        var text = CleanReason(reason);
        if (text.Length < MeritMath.MinReasonLength)
        {
            message = Loc.GetString("merits-issue-fail-reason", ("min", MeritMath.MinReasonLength));
            return false;
        }

        if (MovesLeft(rank) <= 0)
        {
            AdminLog(LogImpact.Low,
                $"A job change by {PlayerName(mover)} for {PlayerName(targetAccount)} was refused: the seat {rank.Seat} has made its {MoveLimit()} moves of this round");
            message = Loc.GetString("merits-move-fail-limit", ("limit", MoveLimit()));
            return false;
        }

        // Taking a rank away costs the mover one of the round's overturns. A department head has none.
        var costs = MoveCostsOverturn(targetMind);
        if (costs && OverturnsLeft(rank) <= 0)
        {
            AdminLog(LogImpact.Low,
                $"A job change by {PlayerName(mover)} for {PlayerName(targetAccount)} was refused: moving a rank holder needs an overturn and the seat {rank.Seat} has none left");
            message = OverturnLimit(rank) > 0
                ? Loc.GetString("merits-move-fail-overturn", ("limit", OverturnLimit(rank)))
                : Loc.GetString("merits-move-fail-head");
            return false;
        }

        if (!Move(targetMind, to, session, rank, console: false, text))
        {
            message = Loc.GetString("merits-move-fail-same");
            return false;
        }

        _movesBySeat[rank.Seat] = _movesBySeat.GetValueOrDefault(rank.Seat) + 1;
        if (costs)
            _overturnsUsed[rank.Seat] = _overturnsUsed.GetValueOrDefault(rank.Seat) + 1;

        message = Loc.GetString(costs ? "merits-move-ok-overturn" : "merits-move-ok",
            ("name", CharacterName(targetMind, target)),
            ("job", JobName(to)),
            ("left", MovesLeft(rank)),
            ("overturns", OverturnsLeft(rank)));

        // The limits in the mover's window changed after Move sent the states.
        SendState(session);
        return true;
    }

    #endregion

    private string JobName(ProtoId<JobPrototype>? job)
    {
        return job is { } id && ProtoMan.TryIndex(id, out var proto) ? proto.LocalizedName : string.Empty;
    }

    /// <summary>
    /// Writes a job to the person's line in the crew manifest, found through the key on the card they
    /// joined with. Nothing happens when there is no such line. The card itself is not touched.
    /// </summary>
    private void UpdateStationRecord(EntityUid mindId, ProtoId<JobPrototype> job)
    {
        if (!_spawnCard.TryGetValue(mindId, out var card)
            || !TryComp<StationRecordKeyStorageComponent>(card, out var storage)
            || storage.Key is not { } key
            || !ProtoMan.TryIndex(job, out var proto)
            || !_records.TryGetRecord<GeneralStationRecord>(key, out var record))
            return;

        ShowRecordJob(key);
        record.JobTitle = proto.LocalizedName;
        record.JobPrototype = proto.ID;
        record.JobIcon = proto.Icon;
        _records.Synchronize(key);
    }

    /// <summary>
    /// Moves a mind to a job in the service record: sets, replaces or (for the job it joined as) removes
    /// its assignment, writes the history line, and tells the admin log, the person, and the heads of the
    /// department they left and the one they joined. The caller has checked that the move is allowed.
    /// </summary>
    /// <param name="actor">The player who made the move, if any.</param>
    /// <param name="rank">The rank the actor used, null at the ID card console.</param>
    /// <param name="console">Whether it follows a write at the ID card console.</param>
    /// <returns>False when the mind holds that job already: nothing happens and nobody is told.</returns>
    private bool Move(
        EntityUid mindId,
        ProtoId<JobPrototype> job,
        ICommonSession? actor,
        MeritRank? rank,
        bool console,
        string reason)
    {
        if (!TryComp<MindComponent>(mindId, out var mind)
            || !_crew.TryGetValue(mindId, out var record)
            || CurrentJob(mindId) is not { } old
            || old == job)
            return false;

        var hadRank = TryGetRank(mindId, out _);
        var from = ShownDepartment(old);

        if (job == record.Job)
        {
            _assigned.Remove(mindId);
        }
        else
        {
            _assigned[mindId] = new MeritAssignment
            {
                Job = job,
                At = _ticker.RoundDuration(),
            };
        }

        var hasRank = TryGetRank(mindId, out _);
        var to = ShownDepartment(job);

        // The crew manifest follows. The console has written its own line already.
        if (!console)
            UpdateStationRecord(mindId, job);

        var moves = _movesOf[mindId] = _movesOf.GetValueOrDefault(mindId) + 1;
        _movesThisRound++;

        var movesByActor = 0;
        if (actor != null)
            movesByActor = _movesBy[actor.UserId] = _movesBy.GetValueOrDefault(actor.UserId) + 1;

        var account = AccountOf(mind);
        var whom = $"{(account is { } known ? PlayerName(known) : "nobody")} ({EntryName(mindId)})";

        // Who did it, for the admins and (on the ledger path only) for the crew.
        var actorJob = string.Empty;
        var actorJobId = (string?) null;
        var actorName = string.Empty;
        if (actor?.GetMind() is { } actorMind && TryComp<MindComponent>(actorMind, out var actorMindComp))
        {
            actorName = CharacterName(actorMind, actorMindComp);
            actorJobId = CrewJob(actorMind)?.Id;
            actorJob = JobName(CrewJob(actorMind));
        }

        var who = console
            ? $"ID card console, used by {actor?.Name ?? "nobody"}"
            : $"{actor?.Name ?? "nobody"} ({actorName}, {actorJob})";

        AdminLog(LogImpact.Medium,
            $"{who} moved {whom} from {old} to {job} in the service record (move {moves} of this person this round): {reason}");

        // Every move of a rank holder tells the admins, in either direction.
        if (hadRank != hasRank)
        {
            AlertAlways(hasRank
                ? $"{who} moved {whom} back to {job}; their rank in the service record is restored."
                : $"{who} moved {whom} from {old} to {job}; they lost the rank that lets them change points, open records and change jobs until they are moved back.");
        }

        if (moves == PersonMovesAlert && account is { } moved)
            Alert("moved", moved, default, $"{whom} has been moved to another job {moves} times this round.");

        var watch = _cfg.GetCVar(MeritCVars.WatchRoundMoves);
        if (actor != null && watch > 0 && movesByActor >= watch)
        {
            Alert("moves", actor.UserId, default,
                $"{actor.Name} has changed people's jobs {movesByActor} times this round.");
        }

        // The history line, in the person's own record. A stolen ID must not unmask whoever used it, so a
        // line of the console path names the console; the account behind it is stored for the admins only.
        if (account is { } receiver)
        {
            var row = new StandingChange
            {
                ReceiverUserId = receiver.UserId,
                AuthorUserId = actor?.UserId.UserId,
                Department = to,
                Amount = 0,
                Kind = (int) StandingChangeKind.JobChange,
                Status = (int) StandingChangeStatus.Applied,
                JobFrom = old.Id,
                JobTo = job.Id,
                Reason = reason,
                AuthorName = console ? Loc.GetString("merits-move-author-console") : Truncate(actorName, MaxNameLength),
                AuthorJob = console ? null : actorJobId,
                ReceiverName = Truncate(CharacterName(mindId, mind), MaxNameLength),
                ReceiverJob = job.Id,
                RoundId = _ticker.RoundId,
                IssuedAt = DateTime.UtcNow,
            };

            _ = StoreMove(row, receiver, console ? null : actor, mindId);
        }

        // The person. Only a player who is this character now is told: someone who has since come back as
        // another character, taken a ghost role or left for the lobby has no job there, and "you" would be
        // wrong. Their window is still refreshed below.
        if (account is { } told
            && _player.TryGetSessionById(told, out var session)
            && session.GetMind() == mindId)
        {
            Tell(session,
                console
                    ? Loc.GetString("merits-move-notice-console", ("job", JobName(job)), ("department", DepartmentName(to)))
                    : Loc.GetString("merits-move-notice-app",
                        ("by", actorJob),
                        ("name", actorName),
                        ("job", JobName(job)),
                        ("department", DepartmentName(to)),
                        ("reason", reason)));

            if (hadRank != hasRank)
            {
                Tell(session,
                    Loc.GetString(hasRank ? "merits-demote-restored" : "merits-demote-notice",
                        ("job", JobName(record.Job))));
            }
        }

        // The heads of the department they left and of the one they joined.
        {
            var notice = Loc.GetString("merits-move-notice-head",
                ("name", CharacterName(mindId, mind)),
                ("old", JobName(old)),
                ("new", JobName(job)),
                ("by", console ? string.Empty : Loc.GetString("merits-move-by", ("job", actorJob), ("name", actorName))));

            foreach (var head in _player.Sessions)
            {
                // The mover has the answer in the window. Whoever used the console gets no answer there,
                // so a head who made the transfer at the console is told like any other head.
                if (!console && head == actor
                    || head.GetMind() is not { } headMind
                    || headMind == mindId
                    || !IsFitGiver(headMind, out _, out _)
                    || !TryGetRank(headMind, out var headRank)
                    || headRank.Department is not { } headed
                    || headed.Id != from && headed.Id != to)
                    continue;

                Tell(head, notice);
            }
        }

        if (hadRank != hasRank)
        {
            SendStateToAll();
        }
        else
        {
            if (account is { } owner && _player.TryGetSessionById(owner, out var ownerSession))
                SendState(ownerSession);

            RefreshAuthorities();
        }

        return true;
    }

    /// <summary>
    /// Stores the history line of a job change. It moves no counter. The move itself stands whatever the
    /// database says: it is round state.
    /// </summary>
    private async Task StoreMove(StandingChange row, NetUserId receiver, ICommonSession? mover, EntityUid mindId)
    {
        var result = await _manager.Apply(row);
        if (result?.Id == null)
        {
            AdminLog(LogImpact.Medium,
                $"The history line of a job change of {PlayerName(receiver)} ({row.JobFrom} to {row.JobTo}) could not be stored");
            return;
        }

        if (_player.TryGetSessionById(receiver, out var session))
            SendState(session);

        // The mover's ledger may have fetched the profile again before the line was stored.
        if (mover != null && mover.Status != SessionStatus.Disconnected)
            RaiseNetworkEvent(new MeritViewStaleEvent(GetToken(mindId)), mover);
    }
}
