// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.Actions;
using Content.Shared.CartridgeLoader;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Events;
using Content.Shared.Ghost.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Players;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.Roles.Jobs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StationRecords.Systems;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.Merits;

/// <summary>
/// A rank that may change standing points, as one mind holds it.
/// </summary>
/// <param name="Seat">The job the rank comes with. A round's allowances belong to the seat, not the account.</param>
/// <param name="Department">The department of a department head, else null.</param>
public readonly record struct MeritRank(
    MeritRankKind Kind,
    ProtoId<JobPrototype> Seat,
    ProtoId<DepartmentPrototype>? Department)
{
    /// <summary>
    /// Whether the rank reaches beyond one department.
    /// </summary>
    public bool StationWide => Kind != MeritRankKind.Head;
}

/// <summary>
/// What became of a change once the database has answered.
/// </summary>
/// <param name="Stored">Whether it was stored and moved the counter.</param>
/// <param name="Message">The localised answer for the author.</param>
/// <param name="Applied">What it moved the counter by.</param>
/// <param name="Points">The counter afterwards.</param>
/// <param name="Id">The id of the history row, 0 when nothing was stored.</param>
public readonly record struct MeritChangeResult(bool Stored, string Message, int Applied, int Points, int Id);

/// <summary>
/// The answer to a request to change points or to overturn a decision.
/// </summary>
/// <param name="Accepted">Whether every rule allowed it. It is then stored in the background.</param>
/// <param name="Message">The localised reason when it was refused.</param>
/// <param name="Done">What became of it. Finished already when it was refused. Never faults.</param>
public sealed record MeritChangeAttempt(bool Accepted, string Message, Task<MeritChangeResult> Done);

/// <summary>
/// The rules of the service record during a round: who holds a rank, whose standing points they may change
/// and by how much, overturning, the undo for antagonists at round end, notices, and the state sent to each
/// player.
/// </summary>
/// <remarks>
/// "Account" always means the player who owns or first owned a mind. A rank comes from the job a mind spawned
/// with (the spawn record), never from the job the mind holds now and never from an ID card. A change counts
/// from the moment it is made: there is no filing step.
/// </remarks>
public sealed partial class MeritSystem : EntitySystem
{
    [Dependency] private MeritManager _manager = default!;
    [Dependency] private MeritGateSystem _gate = default!;
    [Dependency] private MeritExamSystem _exam = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private CartridgeLoaderSystem _cartridgeLoader = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private StationRecordsSystem _records = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    public const int HistoryLength = 50;
    private const int MaxNameLength = 64;

    /// <summary>
    /// The largest amount one request may ask for, whatever the settings say.
    /// </summary>
    public const int MaxRequestAmount = 1000;

    public static readonly EntProtoId OpenRecordAction = "ActionMeritsOpenRecord";
    public static readonly EntProtoId RecordCartridge = "MeritRecordCartridge";
    public static readonly EntProtoId LedgerCartridge = "MeritLedgerCartridge";
    private static readonly ProtoId<JobPrototype> StationAiJob = "StationAi";

    // Round state, all cleared on round restart.
    private readonly Dictionary<EntityUid, CrewRecord> _crew = new();
    // Who holds the rank of a rank job, and which rank jobs anyone has spawned in at all.
    private readonly Dictionary<ProtoId<JobPrototype>, HashSet<EntityUid>> _seatHolders = new();
    private readonly HashSet<ProtoId<JobPrototype>> _seatsTaken = new();
    // What each seat has used of its allowances. Awards and deductions are counted apart.
    private readonly Dictionary<(ProtoId<JobPrototype> Seat, NetUserId Receiver), StandingAllowance> _employeeUsed = new();
    private readonly Dictionary<ProtoId<JobPrototype>, StandingAllowance> _poolUsed = new();
    private readonly Dictionary<ProtoId<JobPrototype>, int> _overturnsUsed = new();
    // Changes on their way to the database: they count against every allowance in full until it answers.
    private readonly List<Reservation> _reserved = new();
    private readonly Dictionary<NetUserId, int> _gainedThisRound = new();
    private readonly Dictionary<NetUserId, GivenRound> _givenThisRound = new();
    private readonly HashSet<NetUserId> _antagAccounts = new();
    private readonly Dictionary<int, StandingChange> _roundRows = new();
    private readonly Dictionary<int, EntityUid> _tokenToMind = new();
    private readonly Dictionary<EntityUid, int> _mindToToken = new();
    private readonly Dictionary<int, int> _handleToRow = new();
    private readonly Dictionary<int, int> _rowToHandle = new();
    // Never reset: a token or handle of an earlier round then names nothing in a later one.
    private int _nextToken = 1;
    private int _nextHandle = 1;

    // Counts the rounds this system has cleaned up. A change that was asked for before a clean-up and
    // stored after it belongs to no round's allowances and to no round's summary.
    private int _generation;

    // X, fixed when the round's first jobs have been handed out.
    private int _stationX = 1;
    private readonly Dictionary<ProtoId<DepartmentPrototype>, int> _departmentX = new();

    // Settings.
    private bool _enabled;
    private int _minCrew;
    private int _minRoundMinutes;
    private bool _roundEndSummary;

    /// <summary>
    /// The id of the round whose antagonist undo has run, 0 when none.
    /// </summary>
    public int UndoneRound { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<MeritStateRequestEvent>(OnStateRequest);
        SubscribeNetworkEvent<MeritChangeRequestEvent>(OnChangeRequest);
        SubscribeNetworkEvent<MeritOverturnRequestEvent>(OnOverturnRequest);
        SubscribeNetworkEvent<MeritViewRequestEvent>(OnViewRequest);
        SubscribeNetworkEvent<MeritJobChangeRequestEvent>(OnJobChangeRequest);
        SubscribeLocalEvent<IdCardJobRecordAttemptEvent>(OnIdJobRecording);
        SubscribeLocalEvent<IdCardJobShownEvent>(OnIdJobShown);
        SubscribeLocalEvent<IdCardJobWrittenEvent>(OnIdJobWritten);
        // After the station records, so that the card in the id slot carries the key of its record already.
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawnComplete,
            after: new[] { typeof(StationRecordsSystem) });
        SubscribeLocalEvent<RoleAddedEvent>(OnRoleAdded);
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting);
        SubscribeLocalEvent<RulePlayerJobsAssignedEvent>(OnJobsAssigned);
        SubscribeLocalEvent<RoundEndTextAppendEvent>(OnRoundEndText);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
        SubscribeLocalEvent<MeritOpenRecordActionEvent>(OnOpenRecordAction);

        Subs.CVar(_cfg, MeritCVars.Enabled, OnEnabledChanged, true);
        Subs.CVar(_cfg, MeritCVars.Gate, _ => SendStateToAll());
        Subs.CVar(_cfg, MeritCVars.PointsMax, _ => SendStateToAll());
        Subs.CVar(_cfg, MeritCVars.MinCrew, value => _minCrew = value, true);
        Subs.CVar(_cfg, MeritCVars.MinRoundMinutes, value => _minRoundMinutes = value, true);
        Subs.CVar(_cfg, MeritCVars.ConsoleDemotes, _ => SendStateToAll());
        Subs.CVar(_cfg, MeritCVars.AiRank, _ => SendStateToAll());
        Subs.CVar(_cfg, MeritCVars.RoundEndSummary, value => _roundEndSummary = value, true);
        Subs.CVar(_cfg, MeritCVars.ExamRequired, _ => SendStateToAll());
        Subs.CVar(_cfg, MeritCVars.ExamRetryMinutes, _ => SendStateToAll());
        Subs.CVar(_cfg, MeritCVars.OwnPda, _ => SendStateToAll());
        Subs.CVar(_cfg, MeritCVars.MovesPerRound, _ => SendStateToAll());

        _manager.PlayerLoaded += OnPlayerLoaded;
        _manager.RowsReplayed += OnRowsReplayed;
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _manager.PlayerLoaded -= OnPlayerLoaded;
        _manager.RowsReplayed -= OnRowsReplayed;
    }

    /// <summary>
    /// A replay rewrote what the rows of one receiver moved: the round's own copies follow, so that the
    /// round-end summary and the overturn checks read what the database holds.
    /// </summary>
    private void OnRowsReplayed(NetUserId receiver, IReadOnlyList<StandingChange> rows)
    {
        foreach (var fresh in rows)
        {
            if (!_roundRows.TryGetValue(fresh.Id, out var row))
                continue;

            row.Applied = fresh.Applied;
            row.Status = fresh.Status;
        }
    }

    private void OnEnabledChanged(bool value)
    {
        if (_enabled == value)
            return;

        _enabled = value;
        SendStateToAll();
    }

    #region Crew, ranks and scope

    private bool TryGetRules([NotNullWhen(true)] out MeritRulesPrototype? rules)
    {
        return ProtoMan.TryIndex(MeritMath.Rules, out rules);
    }

    /// <summary>
    /// The player who owns or first owned a mind.
    /// </summary>
    public static NetUserId? AccountOf(MindComponent mind)
    {
        return mind.UserId ?? mind.OriginalOwnerUserId;
    }

    /// <summary>
    /// Stores, once per mind, the job a player spawned with. Ranks, scope and department membership all read
    /// this record and nothing else: the job a mind holds can be overwritten later (a brain built into an AI
    /// core, a ghost role, an admin command), and none of that may hand out a rank.
    /// </summary>
    /// <param name="lateJoin">False for a player who was in the round when it started.</param>
    public void RecordSpawn(EntityUid mindId, ProtoId<JobPrototype> job, bool lateJoin)
    {
        if (_crew.ContainsKey(mindId))
            return;

        _crew[mindId] = new CrewRecord
        {
            Job = job,
            LateJoin = lateJoin,
            JoinedAt = _ticker.RoundDuration(),
        };

        if (!TryGetRules(out var rules) || !rules.IsRankJob(job))
            return;

        // Whoever held the job when the round started holds the rank. Of the late joiners only the first to
        // take a seat that was empty until then (owner answer 2), and that only if the setting allows it.
        var first = _seatsTaken.Add(job);
        if (!lateJoin || first && _cfg.GetCVar(MeritCVars.RankLateJoin) == "first_holder")
            _seatHolders.GetOrNew(job).Add(mindId);
    }

    /// <summary>
    /// Test hook: gives a mind a spawn record, replacing the one it has, as if its player had spawned with
    /// this job.
    /// </summary>
    public void SetSpawnForTest(EntityUid mindId, ProtoId<JobPrototype> job, bool lateJoin = false)
    {
        if (_crew.Remove(mindId, out var old))
        {
            if (_seatHolders.TryGetValue(old.Job, out var holders))
                holders.Remove(mindId);

            // The seat is free again when nobody else is left in it.
            if (!_crew.Values.Any(other => other.Job == old.Job))
                _seatsTaken.Remove(old.Job);
        }

        RecordSpawn(mindId, job, lateJoin);

        // As at a real spawn: a rank holder gets the crew ledger on the PDA that was issued to them.
        if (_enabled && _issuedPda.ContainsKey(mindId))
            InstallPrograms(mindId);
    }

    /// <summary>
    /// The job a mind spawned with. Ranks are read from this and from nothing else. Null for a mind that did
    /// not spawn as crew (a ghost role, a visitor from an event).
    /// </summary>
    public ProtoId<JobPrototype>? CrewJob(EntityUid mindId)
    {
        if (_crew.TryGetValue(mindId, out var record))
            return record.Job;

        return null;
    }

    /// <summary>
    /// Whether a mind holds a rank now: the rank of the job it spawned with, unless it has been moved to
    /// another job since.
    /// </summary>
    public bool TryGetRank(EntityUid mindId, out MeritRank rank)
    {
        // A rank holder who was moved to another job, with the crew ledger or at the ID card console, holds
        // no rank until they are moved back (switch: MeritCVars.ConsoleDemotes, default on).
        if (_assigned.ContainsKey(mindId) && _cfg.GetCVar(MeritCVars.ConsoleDemotes))
        {
            rank = default;
            return false;
        }

        return TryGetSpawnRank(mindId, out rank);
    }

    /// <summary>
    /// Whether a mind holds the rank of the job it spawned with, whatever job it has been moved to since.
    /// </summary>
    private bool TryGetSpawnRank(EntityUid mindId, out MeritRank rank)
    {
        rank = default;

        if (!TryGetRules(out var rules)
            || !_crew.TryGetValue(mindId, out var record)
            || !_seatHolders.TryGetValue(record.Job, out var holders)
            || !holders.Contains(mindId))
            return false;

        var job = record.Job;

        if (rules.Top.Contains(job))
        {
            if (job == StationAiJob && !_cfg.GetCVar(MeritCVars.AiRank))
                return false;

            rank = new MeritRank(MeritRankKind.Top, job, null);
            return true;
        }

        if (rules.Personnel.Contains(job))
        {
            rank = new MeritRank(MeritRankKind.Personnel, job, null);
            return true;
        }

        if (rules.Heads.TryGetValue(job, out var department))
        {
            rank = new MeritRank(MeritRankKind.Head, job, department);
            return true;
        }

        return false;
    }

    /// <summary>
    /// The rank a job comes with, whoever holds it. Used to judge a decision by the job its author had.
    /// </summary>
    private bool TryGetJobRank(string? job, out MeritRankKind kind)
    {
        kind = default;

        if (job == null || !TryGetRules(out var rules))
            return false;

        if (rules.Top.Contains(job))
            kind = MeritRankKind.Top;
        else if (rules.Personnel.Contains(job))
            kind = MeritRankKind.Personnel;
        else if (rules.Heads.ContainsKey(job))
            kind = MeritRankKind.Head;
        else
            return false;

        return true;
    }

    /// <summary>
    /// Whether a mind is played, right now, by someone who may act as a rank holder: the player is in it, in
    /// a living body of their own, not visiting another one, not a ghost and not a cyborg. Changing points,
    /// opening a record, overturning and assigning all ask this.
    /// </summary>
    private bool IsFitGiver(EntityUid mindId, [NotNullWhen(true)] out MindComponent? mind, out NetUserId account)
    {
        account = default;

        if (!TryComp(mindId, out mind)
            || mind.UserId is not { } user
            || mind.OwnedEntity is not { } body
            || !Exists(body)
            || mind.IsVisitingEntity
            || HasComp<GhostComponent>(body)
            || _mobState.IsDead(body)
            || !PassesBodyRule(mindId, mind))
        {
            mind = null;
            return false;
        }

        account = user;
        return true;
    }

    /// <summary>
    /// Whether a mind can have its points changed, for which account, and in which departments.
    /// It must have spawned as crew with a job that belongs to at least one tracked department; ghost roles,
    /// Central Command and jobs outside every tracked department (Passenger, Visitor) receive nothing.
    /// </summary>
    public bool TryGetReceiver(
        EntityUid mindId,
        out NetUserId account,
        out List<ProtoId<DepartmentPrototype>> departments)
    {
        account = default;
        departments = new List<ProtoId<DepartmentPrototype>>();

        if (!_crew.ContainsKey(mindId)
            || !TryComp<MindComponent>(mindId, out var mind)
            || AccountOf(mind) is not { } user
            || !PassesBodyRule(mindId, mind))
            return false;

        departments = DepartmentsOf(mindId);
        if (departments.Count == 0)
            return false;

        account = user;
        return true;
    }

    /// <summary>
    /// Nothing removes the job from a crew member who was turned into a cyborg or whose brain was built into
    /// an AI core, so the body is checked: an ordinary crew job in a cyborg chassis, a borg brain or an AI
    /// core fails. Jobs that spawn as their own entity (station AI, cyborg) are exempt.
    /// </summary>
    public bool PassesBodyRule(EntityUid mindId, MindComponent mind)
    {
        JobPrototype? job;
        if (_crew.TryGetValue(mindId, out var record))
            ProtoMan.TryIndex(record.Job, out job);
        else
            _jobs.MindTryGetJob(mindId, out job);

        if (job is { JobEntity: not null })
            return true;

        if (mind.OwnedEntity is not { } body)
            return true;

        return !HasComp<BorgChassisComponent>(body)
               && !HasComp<BorgBrainComponent>(body)
               && !HasComp<StationAiHeldComponent>(body);
    }

    /// <summary>
    /// Whether a mind holds an antagonist role that the rules do not skip.
    /// </summary>
    public bool HasCountedAntagRole(EntityUid mindId, MindComponent mind)
    {
        if (!TryGetRules(out var rules))
            return false;

        foreach (var role in mind.MindRoleContainer.ContainedEntities)
        {
            if (!TryComp<MindRoleComponent>(role, out var roleComp) || !roleComp.Antag && !roleComp.ExclusiveAntag)
                continue;

            if (MetaData(role).EntityPrototype is { } proto && rules.IgnoredAntagRoles.Contains(proto.ID))
                continue;

            return true;
        }

        return false;
    }

    /// <summary>
    /// Whether a rank reaches a crew member, and which of that person's counters it may change.
    /// The Captain and the station AI reach everyone, each other included. The Head of Personnel reaches
    /// everyone except those two. A department head reaches the members of the own department who hold no
    /// rank job, and only that department's counter.
    /// </summary>
    public bool InScope(MeritRank rank, EntityUid targetMind, out List<ProtoId<DepartmentPrototype>> changeable)
    {
        changeable = new List<ProtoId<DepartmentPrototype>>();

        // Judged by the job the person holds in the service record now: a head who was moved to an
        // ordinary job is an ordinary member of that department.
        if (!TryGetRules(out var rules) || CurrentJob(targetMind) is not { } targetJob)
            return false;

        var departments = DepartmentsOf(targetMind);

        switch (rank.Kind)
        {
            case MeritRankKind.Top:
                changeable = departments;
                break;
            case MeritRankKind.Personnel:
                if (rules.Top.Contains(targetJob))
                    return false;

                changeable = departments;
                break;
            default:
                if (rank.Department is not { } own || rules.IsRankJob(targetJob) || !departments.Contains(own))
                    return false;

                changeable.Add(own);
                break;
        }

        return changeable.Count > 0;
    }

    /// <summary>
    /// Connected players with a living body and a job.
    /// </summary>
    public int CountLivingCrew()
    {
        var count = 0;
        foreach (var session in _player.Sessions)
        {
            if (session.AttachedEntity is not { } entity
                || HasComp<GhostComponent>(entity)
                || _mobState.IsDead(entity)
                || session.GetMind() is not { } mindId
                || !_jobs.MindTryGetJobId(mindId, out var job)
                || job == null)
                continue;

            count++;
        }

        return count;
    }

    /// <summary>
    /// Connected crew with a living body, counted by every department they are in now: a crew member who
    /// was reassigned counts where they work.
    /// </summary>
    public Dictionary<ProtoId<DepartmentPrototype>, int> CountLivingCrewByDepartment()
    {
        var counts = new Dictionary<ProtoId<DepartmentPrototype>, int>();
        foreach (var session in _player.Sessions)
        {
            if (session.AttachedEntity is not { } entity
                || HasComp<GhostComponent>(entity)
                || _mobState.IsDead(entity)
                || session.GetMind() is not { } mindId)
                continue;

            foreach (var department in DepartmentsOf(mindId))
            {
                counts[department] = counts.GetValueOrDefault(department) + 1;
            }
        }

        return counts;
    }

    /// <summary>
    /// The departments of every crew character an account has had this round, those each joined in and the
    /// one each is assigned to. This is what keeps a dead engineer who becomes the auditor from auditing
    /// Engineering, or the department they were moved to.
    /// </summary>
    public HashSet<ProtoId<DepartmentPrototype>> DepartmentsOfAccount(NetUserId account)
    {
        var departments = new HashSet<ProtoId<DepartmentPrototype>>();

        foreach (var mindId in _crew.Keys)
        {
            if (!TryComp<MindComponent>(mindId, out var mind) || AccountOf(mind) != account)
                continue;

            departments.UnionWith(HomeDepartments(mindId));
            departments.UnionWith(DepartmentsOf(mindId));
        }

        return departments;
    }

    /// <summary>
    /// The name of the character of a mind, as it is stored on a history row.
    /// </summary>
    public string EntryName(EntityUid mindId)
    {
        return TryComp<MindComponent>(mindId, out var mind)
            ? Truncate(CharacterName(mindId, mind), MaxNameLength)
            : string.Empty;
    }

    /// <summary>
    /// The crew a rank holder may change the points of, and whose record they may open: every mind that
    /// spawned as crew and is in scope, with its true name and job. It keeps listing crew who died or left.
    /// An account with several characters is listed once, as its newest character that can receive points,
    /// the one whose record can be opened: two lines with the same points would show that they are one player.
    /// </summary>
    public List<MeritRosterEntry> BuildRoster(EntityUid authorMind)
    {
        var roster = new List<MeritRosterEntry>();

        if (!TryComp<MindComponent>(authorMind, out var author)
            || AccountOf(author) is not { } authorAccount
            || !TryGetRank(authorMind, out var rank))
            return roster;

        foreach (var mindId in _crew.Keys)
        {
            if (mindId == authorMind
                || !TryComp<MindComponent>(mindId, out var mind)
                || !TryGetReceiver(mindId, out var account, out _)
                || account == authorAccount
                || !InScope(rank, mindId, out var changeable)
                || !IsNewestReceivingMind(mindId, account))
                continue;

            var points = new Dictionary<string, int>();
            if (_manager.TryGetKnownStanding(account, out var known))
            {
                foreach (var department in changeable)
                {
                    points[department.Id] = known.GetValueOrDefault(department.Id);
                }
            }

            var left = RemainingFor(rank, authorAccount, account);

            roster.Add(new MeritRosterEntry(
                GetToken(mindId),
                CharacterName(mindId, mind),
                CurrentJob(mindId)?.Id ?? string.Empty,
                changeable.Select(department => department.Id).ToList(),
                MovedFromOf(mindId),
                points,
                left.Plus,
                left.Minus,
                IsMovable(rank, mindId),
                MoveCostsOverturn(mindId),
                JobsShort(rank, mindId, account)));
        }

        roster.Sort((a, b) =>
        {
            var byDepartment = string.CompareOrdinal(a.Departments.FirstOrDefault(), b.Departments.FirstOrDefault());
            return byDepartment != 0 ? byDepartment : string.Compare(a.Name, b.Name, StringComparison.CurrentCulture);
        });

        return roster;
    }

    /// <summary>
    /// The roster token of a mind: an opaque number of this round that stands for it in every request a
    /// client sends. Made on first use.
    /// </summary>
    public int GetToken(EntityUid mindId)
    {
        if (_mindToToken.TryGetValue(mindId, out var token))
            return token;

        token = _nextToken++;
        _mindToToken[mindId] = token;
        _tokenToMind[token] = mindId;
        return token;
    }

    /// <summary>
    /// The handle of a history row: an opaque number of this round that stands for it in an overturn
    /// request, so that row ids never reach anyone but the row's owner.
    /// </summary>
    public int GetHandle(int rowId)
    {
        if (_rowToHandle.TryGetValue(rowId, out var handle))
            return handle;

        handle = _nextHandle++;
        _rowToHandle[rowId] = handle;
        _handleToRow[handle] = rowId;
        return handle;
    }

    private string CharacterName(EntityUid mindId, MindComponent mind)
    {
        if (!string.IsNullOrWhiteSpace(mind.CharacterName))
            return mind.CharacterName;

        return _jobs.MindTryGetJob(mindId, out var job) ? job.LocalizedName : Name(mindId);
    }

    #endregion

    #region Limits

    /// <summary>
    /// The number of players a rank's pool is multiplied by this round.
    /// </summary>
    public int XOf(MeritRank rank)
    {
        var floor = _cfg.GetCVar(MeritCVars.XFloor);

        if (rank.StationWide)
            return StandingMath.EffectiveX(_stationX, floor);

        return StandingMath.EffectiveX(rank.Department is { } own ? _departmentX.GetValueOrDefault(own) : 0, floor);
    }

    /// <summary>
    /// Fixes X for the round from the players who were in it when it started. Station: everyone who spawned
    /// with a job. Department: those whose job is in the department, its head not counted.
    /// </summary>
    public void FixX()
    {
        _departmentX.Clear();
        _stationX = 0;

        if (!TryGetRules(out var rules))
            return;

        foreach (var record in _crew.Values)
        {
            if (record.LateJoin)
                continue;

            _stationX++;

            foreach (var department in rules.Heads.Values.Distinct())
            {
                if (rules.Heads.TryGetValue(record.Job, out var headed) && headed == department
                    || !ProtoMan.TryIndex(department, out var proto)
                    || !proto.Roles.Contains(record.Job))
                    continue;

                _departmentX[department] = _departmentX.GetValueOrDefault(department) + 1;
            }
        }
    }

    public StandingAllowance EmployeeLimit(MeritRank rank)
    {
        return rank.StationWide
            ? Allowance(MeritCVars.StationEmployeePlus, MeritCVars.StationEmployeeMinus)
            : Allowance(MeritCVars.HeadEmployeePlus, MeritCVars.HeadEmployeeMinus);
    }

    public StandingAllowance PoolLimit(MeritRank rank)
    {
        var perX = rank.StationWide
            ? Allowance(MeritCVars.StationPoolPlusPerX, MeritCVars.StationPoolMinusPerX)
            : Allowance(MeritCVars.HeadPoolPlusPerX, MeritCVars.HeadPoolMinusPerX);

        return StandingMath.Pool(perX.Plus, perX.Minus, XOf(rank));
    }

    public StandingAllowance PairLimit()
    {
        return Allowance(MeritCVars.PairPlus, MeritCVars.PairMinus);
    }

    private StandingAllowance Allowance(CVarDef<int> plus, CVarDef<int> minus)
    {
        return new StandingAllowance(Math.Max(_cfg.GetCVar(plus), 0), Math.Max(_cfg.GetCVar(minus), 0));
    }

    /// <summary>
    /// What a seat has used for one employee this round, changes on their way included.
    /// </summary>
    public StandingAllowance EmployeeUsed(ProtoId<JobPrototype> seat, NetUserId receiver)
    {
        var used = _employeeUsed.GetValueOrDefault((seat, receiver));
        foreach (var reservation in _reserved)
        {
            if (reservation.Seat == seat && reservation.Receiver == receiver)
                used = StandingMath.Use(used, reservation.Amount);
        }

        return used;
    }

    /// <summary>
    /// How many changes of the running round the system holds, for the round-end summary and the overturns.
    /// </summary>
    public int RoundRowCount => _roundRows.Count;

    /// <summary>
    /// What a seat has used of its pool this round, changes on their way included.
    /// </summary>
    public StandingAllowance PoolUsed(ProtoId<JobPrototype> seat)
    {
        var used = _poolUsed.GetValueOrDefault(seat);
        foreach (var reservation in _reserved)
        {
            if (reservation.Seat == seat)
                used = StandingMath.Use(used, reservation.Amount);
        }

        return used;
    }

    /// <summary>
    /// What one author account has given one receiver account inside the window of the pair limit, from what
    /// the rows asked for, changes on their way included. Overturned, undone and voided rows count too.
    /// </summary>
    public StandingAllowance PairUsed(NetUserId author, NetUserId receiver)
    {
        var since = DateTime.UtcNow - TimeSpan.FromHours(Math.Max(_cfg.GetCVar(MeritCVars.PairHours), 0));

        var used = StandingMath.PairUsed(
            _manager.GetGiven(author)
                .Where(row => row.ReceiverUserId == receiver.UserId)
                .Select(row => ((StandingChangeKind) row.Kind, row.Amount, row.IssuedAt)),
            since);

        foreach (var reservation in _reserved)
        {
            if (reservation.Author == author && reservation.Receiver == receiver)
                used = StandingMath.Use(used, reservation.Amount);
        }

        return used;
    }

    /// <summary>
    /// The most a rank holder may give and take from one person right now: the smallest of what is left for
    /// that employee, in the pool and for the pair.
    /// </summary>
    public StandingAllowance RemainingFor(MeritRank rank, NetUserId author, NetUserId receiver)
    {
        return StandingMath.Smallest(
            StandingMath.Remaining(EmployeeLimit(rank), EmployeeUsed(rank.Seat, receiver)),
            StandingMath.Remaining(PoolLimit(rank), PoolUsed(rank.Seat)),
            StandingMath.Remaining(PairLimit(), PairUsed(author, receiver)));
    }

    /// <summary>
    /// How many decisions a seat may overturn in a round.
    /// </summary>
    public int OverturnLimit(MeritRank rank)
    {
        return rank.Kind switch
        {
            MeritRankKind.Top => Math.Max(_cfg.GetCVar(MeritCVars.OverturnsTop), 0),
            MeritRankKind.Personnel => Math.Max(_cfg.GetCVar(MeritCVars.OverturnsPersonnel), 0),
            _ => 0,
        };
    }

    public int OverturnsLeft(MeritRank rank)
    {
        return Math.Max(OverturnLimit(rank) - _overturnsUsed.GetValueOrDefault(rank.Seat), 0);
    }

    #endregion

    #region Changing points

    private static MeritChangeAttempt Refused(string message)
    {
        return new MeritChangeAttempt(false, message, Task.FromResult(new MeritChangeResult(false, message, 0, 0, 0)));
    }

    /// <summary>
    /// Changes the points of one mind's account in one department on behalf of another mind, if every rule
    /// allows it. An accepted change is stored in the background and counts from the moment the database has
    /// it; <see cref="MeritChangeAttempt.Done"/> says what became of it.
    /// </summary>
    public MeritChangeAttempt TryChange(
        EntityUid authorMind,
        EntityUid receiverMind,
        string department,
        int amount,
        string? reason)
    {
        if (!_enabled || !TryGetRules(out var rules))
            return Refused(Loc.GetString("merits-issue-fail-disabled"));

        if (_ticker.RunLevel != GameRunLevel.InRound
            || _ticker.RoundDuration() < TimeSpan.FromMinutes(_minRoundMinutes))
            return Refused(Loc.GetString("merits-issue-fail-round", ("minutes", _minRoundMinutes)));

        // The author must be the player who is in that mind now, alive and in their own body.
        if (!IsFitGiver(authorMind, out var author, out var authorAccount))
            return Refused(Loc.GetString("merits-issue-fail-giver"));

        if (!TryGetRank(authorMind, out var rank))
            return Refused(Loc.GetString("merits-issue-fail-authority"));

        if (!TryComp<MindComponent>(receiverMind, out var receiver)
            || !TryGetReceiver(receiverMind, out var receiverAccount, out _)
            || receiverAccount == authorAccount
            || receiverMind == authorMind)
            return Refused(Loc.GetString("merits-issue-fail-target"));

        if (!InScope(rank, receiverMind, out var changeable))
            return Refused(Loc.GetString("merits-issue-fail-scope"));

        // From here on the request is one a rank holder made about someone in their reach: a refusal is
        // written to the admin log with its cause. Nothing the client typed goes into the line.
        MeritChangeAttempt Refuse(string cause, string message)
        {
            AdminLog(LogImpact.Low,
                $"A change by {PlayerName(authorAccount)} for {PlayerName(receiverAccount)} ({Signed(amount)}) was refused: {cause}");
            return Refused(message);
        }

        // The department the client names is only ever compared with the departments the person is in.
        ProtoId<DepartmentPrototype>? wanted = null;
        foreach (var candidate in changeable)
        {
            if (string.Equals(candidate.Id, department, StringComparison.Ordinal))
                wanted = candidate;
        }

        if (wanted is not { } counter)
            return Refuse("no counter of that person the author may change was named", Loc.GetString("merits-issue-fail-department"));

        // The old safeguards, off as shipped (owner answer 12).
        var minAge = TimeSpan.FromMinutes(_minRoundMinutes);
        if (_minRoundMinutes > 0
            && _crew.TryGetValue(receiverMind, out var receiverRecord)
            && _ticker.RoundDuration() - receiverRecord.JoinedAt < minAge)
            return Refuse("the receiver joined too recently", Loc.GetString("merits-issue-fail-new"));

        if (!rank.StationWide && MovedInTooRecently(receiverMind, counter))
            return Refuse("the receiver was moved into the department too recently", Loc.GetString("merits-issue-fail-moved"));

        if (CountLivingCrew() < _minCrew)
            return Refuse("too few crew", Loc.GetString("merits-issue-fail-crew"));

        if (amount == 0 || Math.Abs((long) amount) > MaxRequestAmount)
            return Refuse("the amount is 0 or out of range", Loc.GetString("merits-issue-fail-amount"));

        var text = CleanReason(reason);
        if (text.Length < MeritMath.MinReasonLength)
            return Refuse("the reason is too short", Loc.GetString("merits-issue-fail-reason", ("min", MeritMath.MinReasonLength)));

        // The whole asked amount must fit inside every allowance; only the limits of the counter may cut it.
        // These answers carry numbers about the pair, so they come after the scope check above.
        var employeeLeft = StandingMath.Remaining(EmployeeLimit(rank), EmployeeUsed(rank.Seat, receiverAccount));
        if (!StandingMath.Fits(amount, employeeLeft))
        {
            return Refuse($"over the limit per employee in {counter}", Loc.GetString("merits-issue-fail-employee",
                ("left", amount > 0 ? employeeLeft.Plus : employeeLeft.Minus),
                ("sign", amount > 0 ? "plus" : "minus")));
        }

        var poolLeft = StandingMath.Remaining(PoolLimit(rank), PoolUsed(rank.Seat));
        if (!StandingMath.Fits(amount, poolLeft))
        {
            return Refuse($"over what is left of the round's pool in {counter}", Loc.GetString("merits-issue-fail-pool",
                ("left", amount > 0 ? poolLeft.Plus : poolLeft.Minus),
                ("sign", amount > 0 ? "plus" : "minus")));
        }

        // Without the author's record the limit per pair cannot be checked.
        if (!_manager.IsLoaded(authorAccount))
            return Refuse("the author's record is not loaded", Loc.GetString("merits-issue-fail-storage"));

        var pairLeft = StandingMath.Remaining(PairLimit(), PairUsed(authorAccount, receiverAccount));
        if (!StandingMath.Fits(amount, pairLeft))
        {
            return Refuse($"over the limit for one author and one player in {counter}", Loc.GetString("merits-issue-fail-pair",
                ("left", amount > 0 ? pairLeft.Plus : pairLeft.Minus),
                ("sign", amount > 0 ? "plus" : "minus"),
                ("hours", _cfg.GetCVar(MeritCVars.PairHours))));
        }

        // A change that would move nothing is refused and uses no allowance. For a receiver whose points
        // are not in memory the database decides the same.
        if (_manager.TryGetKnownStanding(receiverAccount, out var known)
            && StandingMath.Applied(known.GetValueOrDefault(counter.Id), amount, _manager.Max) == 0)
            return Refuse($"it would move nothing in {counter}", NoEffectMessage(amount, counter));

        // Everything passed: reserve, then store in the background.
        var authorJob = CrewJob(authorMind)?.Id;
        var reservation = new Reservation(rank.Seat, authorAccount, receiverAccount, amount, _generation);
        _reserved.Add(reservation);

        var row = new StandingChange
        {
            ReceiverUserId = receiverAccount.UserId,
            AuthorUserId = authorAccount.UserId,
            Department = counter.Id,
            Amount = amount,
            Kind = (int) StandingMath.KindOf(amount),
            Status = (int) StandingChangeStatus.Applied,
            // Decided now, written with the row, never sent to a client.
            Antag = AntagMark(receiverMind, receiverAccount),
            AuthorAntag = HasCountedAntagRole(authorMind, author),
            Reason = text,
            AuthorName = Truncate(CharacterName(authorMind, author), MaxNameLength),
            AuthorJob = authorJob,
            ReceiverName = Truncate(CharacterName(receiverMind, receiver), MaxNameLength),
            ReceiverJob = CurrentJob(receiverMind)?.Id,
            RoundId = _ticker.RoundId,
            IssuedAt = DateTime.UtcNow,
        };

        return new MeritChangeAttempt(true, string.Empty, FinishChange(row, reservation, rank));
    }

    private string NoEffectMessage(int amount, ProtoId<DepartmentPrototype> department)
    {
        return Loc.GetString(amount > 0 ? "merits-issue-fail-at-max" : "merits-issue-fail-at-zero",
            ("department", DepartmentName(department)),
            ("max", _manager.Max));
    }

    private async Task<MeritChangeResult> FinishChange(StandingChange row, Reservation reservation, MeritRank rank)
    {
        try
        {
            var author = reservation.Author;
            var receiver = reservation.Receiver;

            StandingApplyResult? result;
            try
            {
                result = await _manager.Apply(row, refuseNoEffect: true);
            }
            finally
            {
                _reserved.Remove(reservation);
            }

            if (result is not { } stored)
            {
                // Not stored (the receiver has no player row, or the database failed): nothing was used.
                var failed = Loc.GetString("merits-issue-fail-storage");
                AdminLog(LogImpact.Low,
                    $"A change by {PlayerName(author)} for {PlayerName(receiver)} ({row.Amount} in {row.Department}) could not be stored");
                RefreshAfterChange(author, receiver);
                return new MeritChangeResult(false, failed, 0, 0, 0);
            }

            if (!stored.Stored)
            {
                var nothing = NoEffectMessage(row.Amount, row.Department);
                AdminLog(LogImpact.Low,
                    $"A change by {PlayerName(author)} for {PlayerName(receiver)} ({row.Amount} in {row.Department}) was refused: it would move nothing");
                RefreshAfterChange(author, receiver);
                return new MeritChangeResult(false, nothing, 0, stored.Points, 0);
            }

            // The round id only moves on when the next round starts, so the lobby after a clean-up still
            // carries the old one: the clean-up count tells the two apart.
            var sameRound = row.RoundId == _ticker.RoundId && reservation.Generation == _generation;
            if (sameRound)
            {
                // Only what the change really moved uses the round's allowances. The 48 hour limit is counted
                // from the asked amounts (StandingMath.PairUsed).
                Use(rank.Seat, author, receiver, stored.Applied, row.AuthorJob);
                _roundRows[row.Id] = row;
            }

            AdminLog(LogImpact.Low,
                $"{PlayerName(author)} ({row.AuthorName}, {row.AuthorJob}) changed the standing points of {PlayerName(receiver)} ({row.ReceiverName}) in {row.Department}: asked {Signed(row.Amount)}, applied {Signed(stored.Applied)}, now {stored.Points}: {row.Reason} (entry {row.Id})");

            // The round's undo has run already: a change that finished after it is judged at once.
            if (UndoneRound == row.RoundId && ShouldUndo(row))
            {
                row.Status = (int) StandingChangeStatus.Undone;
                await UndoRows(receiver, new[] { row.Id }, row.RoundId);
            }
            else if (sameRound)
            {
                CheckChangeAlerts(rank, author, receiver);
            }

            if (_player.TryGetSessionById(receiver, out var receiverSession))
                Tell(receiverSession, BuildNotice(row, stored.Applied, stored.Points));

            RefreshAfterChange(author, receiver);

            var message = Loc.GetString(stored.Applied == row.Amount ? "merits-issue-ok" : "merits-issue-ok-cut",
                ("name", row.ReceiverName ?? string.Empty),
                ("department", DepartmentName(row.Department)),
                ("asked", Signed(row.Amount)),
                ("applied", Signed(stored.Applied)),
                ("points", stored.Points));

            return new MeritChangeResult(true, message, stored.Applied, stored.Points, row.Id);
        }
        catch (Exception e)
        {
            Log.Error($"Could not finish a standing change: {e}");
            return new MeritChangeResult(false, Loc.GetString("merits-issue-fail-storage"), 0, 0, 0);
        }
    }

    /// <summary>
    /// Counts what a stored change moved: for the seat's allowances, and for the statistics and alerts.
    /// </summary>
    private void Use(ProtoId<JobPrototype> seat, NetUserId author, NetUserId receiver, int applied, string? authorJob)
    {
        _employeeUsed[(seat, receiver)] = StandingMath.Use(_employeeUsed.GetValueOrDefault((seat, receiver)), applied);
        _poolUsed[seat] = StandingMath.Use(_poolUsed.GetValueOrDefault(seat), applied);

        var by = _givenThisRound.GetOrNew(author);
        by.Used = StandingMath.Use(by.Used, applied);
        by.Receivers.Add(receiver);
        by.Job = authorJob ?? by.Job;

        Gain(receiver, applied);
    }

    private void Gain(NetUserId receiver, int applied)
    {
        if (applied > 0)
            _gainedThisRound[receiver] = _gainedThisRound.GetValueOrDefault(receiver) + applied;
    }

    /// <summary>
    /// Sends the receiver, the author and every rank holder their state again: a counter moved, and with it
    /// a roster line and what is left of an allowance.
    /// </summary>
    private void RefreshAfterChange(NetUserId author, NetUserId receiver)
    {
        if (_player.TryGetSessionById(receiver, out var receiverSession))
            SendState(receiverSession);

        if (_player.TryGetSessionById(author, out var authorSession))
            SendState(authorSession);

        RefreshAuthorities(authorSession, receiverSession);
    }

    private string BuildNotice(StandingChange row, int applied, int points)
    {
        var job = row.AuthorJob != null && ProtoMan.TryIndex<JobPrototype>(row.AuthorJob, out var jobProto)
            ? jobProto.LocalizedName
            : string.Empty;

        return Loc.GetString(row.Amount < 0 ? "merits-notice-deduction" : "merits-notice-award",
            ("job", job),
            ("name", row.AuthorName ?? string.Empty),
            ("count", Math.Abs(applied)),
            ("department", DepartmentName(row.Department)),
            ("points", points),
            ("reason", row.Reason));
    }

    /// <summary>
    /// Sends a player a service record notice in chat.
    /// </summary>
    private void Tell(ICommonSession session, string text)
    {
        _chat.DispatchServerMessage(session, text, true);
        NoticeSentForTest?.Invoke(session, text);
    }

    /// <summary>
    /// Test hook: raised with every notice this system sends a player in chat. Most players of a test have no
    /// client that could show what they were told.
    /// </summary>
    public event Action<ICommonSession, string>? NoticeSentForTest;

    private string DepartmentName(string id)
    {
        return ProtoMan.TryIndex<DepartmentPrototype>(id, out var department)
            ? Loc.GetString(department.Name)
            : id;
    }

    private string PlayerName(NetUserId user)
    {
        return _player.TryGetSessionById(user, out var session) ? session.Name : user.ToString();
    }

    private static string Signed(int amount)
    {
        return amount > 0 ? $"+{amount}" : amount.ToString();
    }

    /// <summary>
    /// Trims a reason, drops control characters and cuts it to the allowed length.
    /// </summary>
    public static string CleanReason(string? reason)
    {
        if (reason == null)
            return string.Empty;

        var builder = new StringBuilder(Math.Min(reason.Length, MeritMath.MaxReasonLength));
        foreach (var character in reason)
        {
            if (!char.IsControl(character))
                builder.Append(character);
        }

        return Truncate(builder.ToString().Trim(), MeritMath.MaxReasonLength).Trim();
    }

    private static string Truncate(string text, int length)
    {
        return MeritMath.Truncate(text, length);
    }

    #endregion

    #region Overturning

    /// <summary>
    /// Overturns a decision of the running round on behalf of a mind, if every rule allows it: the decision
    /// stops counting, the counter is replayed and a history line records who overturned it and why.
    /// The author of the decision gets nothing back: an overturned decision still counts against their
    /// allowances.
    /// </summary>
    /// <param name="investigated">
    /// The confirmation that the matter was investigated; needed when the decision was made by the Captain
    /// or the station AI.
    /// </param>
    public MeritChangeAttempt TryOverturn(EntityUid overturnerMind, int rowId, string? reason, bool investigated)
    {
        if (!_enabled)
            return Refused(Loc.GetString("merits-issue-fail-disabled"));

        if (_ticker.RunLevel != GameRunLevel.InRound)
            return Refused(Loc.GetString("merits-issue-fail-round", ("minutes", _minRoundMinutes)));

        if (!IsFitGiver(overturnerMind, out var overturner, out var account))
            return Refused(Loc.GetString("merits-issue-fail-giver"));

        if (!TryGetRank(overturnerMind, out var rank) || OverturnLimit(rank) <= 0)
            return Refused(Loc.GetString("merits-overturn-fail-rank"));

        // One answer for everything that cannot be overturned at all: an unknown row, a row of another
        // round, an audit, an admin correction, a job change, an overturn, a decision that no longer counts,
        // the overturner's own decision, any decision about the overturner's own account, and a decision
        // about someone whose record the overturner may not open (the Head of Personnel and the Captain).
        if (!_roundRows.TryGetValue(rowId, out var row)
            || row.RoundId != _ticker.RoundId
            || row.Kind is not ((int) StandingChangeKind.Award or (int) StandingChangeKind.Deduction)
            || row.Status != (int) StandingChangeStatus.Applied
            || row.AuthorUserId == account.UserId
            || row.ReceiverUserId == account.UserId
            || !TryGetJobRank(row.AuthorJob, out var authorRank)
            || !MayViewAccount(overturnerMind, new NetUserId(row.ReceiverUserId)))
            return Refused(Loc.GetString("merits-overturn-fail-row"));

        // A lower rank's decision; or, with an investigation, one of the Captain or the station AI
        // (owner answer 14: the Head of Personnel may do that too).
        if (authorRank == MeritRankKind.Top)
        {
            if (!investigated)
                return Refused(Loc.GetString("merits-overturn-fail-investigate"));
        }
        else if (authorRank >= rank.Kind)
        {
            return Refused(Loc.GetString("merits-overturn-fail-row"));
        }

        var text = CleanReason(reason);
        if (text.Length < MeritMath.MinReasonLength)
            return Refused(Loc.GetString("merits-issue-fail-reason", ("min", MeritMath.MinReasonLength)));

        if (OverturnsLeft(rank) <= 0)
            return Refused(Loc.GetString("merits-overturn-fail-quota", ("limit", OverturnLimit(rank))));

        // Reserved now, given back if the database refuses.
        _overturnsUsed[rank.Seat] = _overturnsUsed.GetValueOrDefault(rank.Seat) + 1;

        var record = new StandingChange
        {
            ReceiverUserId = row.ReceiverUserId,
            AuthorUserId = account.UserId,
            Department = row.Department,
            Amount = 0,
            Kind = (int) StandingChangeKind.Overturn,
            Status = (int) StandingChangeStatus.Applied,
            RelatedId = row.Id,
            Reason = text,
            AuthorName = Truncate(CharacterName(overturnerMind, overturner), MaxNameLength),
            AuthorJob = CrewJob(overturnerMind)?.Id,
            // Read at round end: an antagonist's overturn may be taken back then.
            AuthorAntag = HasCountedAntagRole(overturnerMind, overturner),
            ReceiverName = row.ReceiverName,
            ReceiverJob = row.ReceiverJob,
            RoundId = _ticker.RoundId,
            IssuedAt = DateTime.UtcNow,
        };

        return new MeritChangeAttempt(true, string.Empty, FinishOverturn(row, record, rank, account, investigated, _generation));
    }

    private async Task<MeritChangeResult> FinishOverturn(
        StandingChange row,
        StandingChange record,
        MeritRank rank,
        NetUserId overturner,
        bool investigated,
        int generation)
    {
        var receiver = new NetUserId(row.ReceiverUserId);

        try
        {
            var result = await _manager.SetStatus(
                receiver,
                new[] { row.Id },
                StandingChangeStatus.Overturned,
                StandingChangeStatus.Applied,
                record);

            if (result == null || result.Changed.Count == 0)
            {
                if (record.RoundId == _ticker.RoundId && generation == _generation)
                    _overturnsUsed[rank.Seat] = Math.Max(_overturnsUsed.GetValueOrDefault(rank.Seat) - 1, 0);

                return new MeritChangeResult(false, Loc.GetString("merits-overturn-fail-row"), 0, 0, 0);
            }

            row.Status = (int) StandingChangeStatus.Overturned;

            if (record.AuthorAntag && result.RecordId is { } recordId)
            {
                record.Id = recordId;
                await RememberAntagOverturn(record, row, generation);
            }

            var points = result.Counters.FirstOrDefault(counter => counter.Department == row.Department).Points;
            var who = $"{PlayerName(overturner)} ({record.AuthorName}, {record.AuthorJob})";
            var what = $"the decision of {(row.AuthorUserId is { } by ? PlayerName(new NetUserId(by)) : "nobody")} ({row.AuthorName}, {row.AuthorJob}) for {PlayerName(receiver)} ({row.ReceiverName}): {Signed(row.Amount)} in {row.Department} (entry {row.Id})";

            AdminLog(LogImpact.Medium,
                $"{who} overturned {what}{(investigated ? ", confirming an investigation" : string.Empty)}; the counter now reads {points}: {record.Reason}");

            // Every overturn tells the admins.
            AlertAlways($"{who} overturned {what}.");

            var department = DepartmentName(row.Department);

            if (_player.TryGetSessionById(receiver, out var receiverSession))
            {
                Tell(receiverSession,
                    Loc.GetString("merits-overturn-notice-receiver",
                        ("name", record.AuthorName ?? string.Empty),
                        ("amount", Signed(row.Amount)),
                        ("department", department),
                        ("points", points),
                        ("reason", record.Reason)));
            }

            if (row.AuthorUserId is { } authorId && _player.TryGetSessionById(new NetUserId(authorId), out var authorSession))
            {
                Tell(authorSession,
                    Loc.GetString("merits-overturn-notice-author",
                        ("name", record.AuthorName ?? string.Empty),
                        ("receiver", row.ReceiverName ?? string.Empty),
                        ("amount", Signed(row.Amount)),
                        ("department", department),
                        ("reason", record.Reason)));
                SendState(authorSession);
            }

            RefreshAfterChange(overturner, receiver);

            return new MeritChangeResult(true,
                Loc.GetString("merits-overturn-ok", ("left", OverturnsLeft(rank))),
                0,
                points,
                result.RecordId ?? 0);
        }
        catch (Exception e)
        {
            Log.Error($"Could not finish an overturn: {e}");
            return new MeritChangeResult(false, Loc.GetString("merits-issue-fail-storage"), 0, 0, 0);
        }
    }

    /// <summary>
    /// Whether a mind may overturn a row right now, as far as the row itself decides it. The investigation,
    /// the reason and the quota are asked when the request comes.
    /// </summary>
    private bool MayOverturn(MeritRank rank, NetUserId account, StandingChange row)
    {
        return OverturnLimit(rank) > 0
               && row.RoundId == _ticker.RoundId
               && _roundRows.ContainsKey(row.Id)
               && row.Kind is (int) StandingChangeKind.Award or (int) StandingChangeKind.Deduction
               && row.Status == (int) StandingChangeStatus.Applied
               && row.AuthorUserId != account.UserId
               && row.ReceiverUserId != account.UserId
               && TryGetJobRank(row.AuthorJob, out var authorRank)
               && (authorRank == MeritRankKind.Top || authorRank < rank.Kind);
    }

    #endregion

    #region Antagonists and round end

    /// <summary>
    /// Whether a row is undone at round end because of an antagonist: a change received by one (owner
    /// answer 5: only while that character was an antagonist, as shipped), or a deduction made by one
    /// (owner answer 6). Awards, deductions and audit verdicts only; admin corrections, job changes,
    /// overturns and the auditor's report lines are left alone.
    /// </summary>
    public bool ShouldUndo(StandingChange row)
    {
        var kind = (StandingChangeKind) row.Kind;
        if (kind is not (StandingChangeKind.Award or StandingChangeKind.Deduction or StandingChangeKind.Audit))
            return false;

        var received = _cfg.GetCVar(MeritCVars.AntagUndo) switch
        {
            "while_antag" => row.Antag,
            // The mark is only the copy that survives a crash; this round's memory knows more.
            "whole_round" => row.Antag
                             || row.RoundId == _ticker.RoundId && _antagAccounts.Contains(new NetUserId(row.ReceiverUserId)),
            _ => false,
        };

        if (received)
            return true;

        if (!row.AuthorAntag || kind == StandingChangeKind.Audit)
            return false;

        return _cfg.GetCVar(MeritCVars.AntagGiven) switch
        {
            "all" => true,
            "deductions" => row.Amount < 0,
            _ => false,
        };
    }

    /// <summary>
    /// Undoes, for the round that is ending, every change an antagonist received or took away. Works per
    /// row, so it may be called any number of times.
    /// </summary>
    /// <returns>The database work, for whoever wants to wait for it. Never faults: a failure is noted in _failedUndos.</returns>
    public Task UndoForAntagonists()
    {
        var roundId = _ticker.RoundId;
        UndoneRound = roundId;

        // Taken back first: an award that counts again is then listed like any other.
        var work = RestoreOverturned();
        foreach (var group in _roundRows.Values
                     .Where(row => row.Status == (int) StandingChangeStatus.Applied && ShouldUndo(row))
                     .GroupBy(row => row.ReceiverUserId)
                     .ToList())
        {
            var ids = group.Select(row => row.Id).ToList();

            // Marked in memory at once, so that the round-end summary built right after this shows it.
            foreach (var row in group)
            {
                row.Status = (int) StandingChangeStatus.Undone;
            }

            work.Add(UndoRows(new NetUserId(group.Key), ids, roundId));
        }

        // Marked rows that were judged just now and are left standing (an antagonist's award, a row under
        // a setting that undoes nothing) lose their marks: a mark that is still set means "the undo is
        // still owed", so no later round start reads these rows again or judges them by other settings.
        var standing = _roundRows.Values
            .Where(row => row.Status == (int) StandingChangeStatus.Applied && (row.Antag || row.AuthorAntag))
            .ToList();

        if (standing.Count > 0)
        {
            foreach (var row in standing)
            {
                row.Antag = false;
                row.AuthorAntag = false;
            }

            work.Add(_manager.ClearMarks(standing.Select(row => row.Id).ToList()));
        }

        return Task.WhenAll(work);
    }

    /// <summary>
    /// One pass for one account: the rows become undone and each of its counters is replayed once.
    /// </summary>
    private async Task UndoRows(NetUserId receiver, IReadOnlyCollection<int> ids, int roundId)
    {
        try
        {
            var result = await _manager.SetStatus(receiver, ids, StandingChangeStatus.Undone, StandingChangeStatus.Applied);
            if (result == null)
                _failedUndos.Add(roundId);

            if (result == null || result.Changed.Count == 0)
                return;

            AdminLog(LogImpact.Low,
                $"Antagonist undo of round {roundId}: {result.Changed.Count} standing changes of {PlayerName(receiver)} undone; now {string.Join(", ", result.Counters.Select(counter => $"{counter.Department} {counter.Points}"))}");

            if (_player.TryGetSessionById(receiver, out var session))
                SendState(session);
        }
        catch (Exception e)
        {
            Log.Error($"Could not undo the standing changes of an antagonist: {e}");
            _failedUndos.Add(roundId);
        }
    }

    private void OnRoundEndText(ref RoundEndTextAppendEvent ev)
    {
        // An admin can show the scoreboard mid-round; only the real round end undoes anything.
        if (_ticker.RunLevel != GameRunLevel.PostRound)
            return;

        // Audit verdicts still waiting are settled first, so that the undo below covers them too.
        RoundClosing?.Invoke(false);
        SettleRound();

        // The round is over, so nobody holds a rank any more: every client is told.
        SendStateToAll();

        if (!_roundEndSummary)
            return;

        // The round's awards, the undone ones marked. Deductions are not read out to the whole server.
        // What an undone row moved is 0 once the counter has been replayed, so the amount shown is the one
        // that was asked for then.
        var roundId = _ticker.RoundId;
        var heading = false;
        foreach (var row in _roundRows.Values.OrderBy(row => row.Id))
        {
            var undone = row.Status == (int) StandingChangeStatus.Undone;
            var moved = undone && row.Applied == 0 ? row.Amount : row.Applied;

            if (row.RoundId != roundId
                || row.Kind != (int) StandingChangeKind.Award
                || moved <= 0
                || row.Status is not ((int) StandingChangeStatus.Applied or (int) StandingChangeStatus.Undone))
                continue;

            if (!heading)
            {
                ev.AddLine(Loc.GetString("merits-roundend-heading"));
                heading = true;
            }

            var job = row.AuthorJob != null && ProtoMan.TryIndex<JobPrototype>(row.AuthorJob, out var jobProto)
                ? jobProto.LocalizedName
                : string.Empty;

            ev.AddLine(Loc.GetString(
                undone ? "merits-roundend-line-undone" : "merits-roundend-line",
                ("receiver", FormattedMessage.EscapeText(row.ReceiverName ?? string.Empty)),
                ("department", DepartmentName(row.Department)),
                ("reason", FormattedMessage.EscapeText(row.Reason)),
                ("amount", moved),
                ("job", FormattedMessage.EscapeText(job))));
        }
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        // Does nothing when the round end already undid everything.
        RoundClosing?.Invoke(true);
        SettleRound();

        // From here on a change of the old round that is still on its way counts for no round.
        _generation++;

        _crew.Clear();
        _seatHolders.Clear();
        _seatsTaken.Clear();
        _employeeUsed.Clear();
        _poolUsed.Clear();
        _overturnsUsed.Clear();
        _gainedThisRound.Clear();
        _givenThisRound.Clear();
        _antagAccounts.Clear();
        _roundRows.Clear();
        _antagOverturns.Clear();
        _tokenToMind.Clear();
        _mindToToken.Clear();
        _handleToRow.Clear();
        _rowToHandle.Clear();
        _requests.Clear();
        _auditRewarded.Clear();
        _departmentX.Clear();
        _stationX = 0;
        ClearWatch();
        ClearViewing();
        ClearReassignment();
        ClearLedger();
        _manager.ForgetOffline();

        // The allowances and the roster of the old round are gone.
        SendStateToAll();
    }

    private void OnRoundStarting(RoundStartingEvent ev)
    {
        // Until the first jobs have been handed out X is the floor; it stays there when nobody readied.
        _departmentX.Clear();
        _stationX = 0;

        _ = RoundStartHousekeeping(ev.Id);
    }

    private void OnJobsAssigned(RulePlayerJobsAssignedEvent ev)
    {
        FixX();
    }

    /// <summary>
    /// Undoes what a crashed earlier round of this server left to undo: rows that still count although they
    /// carry an antagonist mark.
    /// </summary>
    /// <returns>How many rows were undone, or null if the database failed and some may be left.</returns>
    public async Task<int?> RoundStartHousekeeping(int roundId)
    {
        try
        {
            var stale = await _manager.GetStaleMarked(roundId);
            var undone = 0;

            var (owed, worked) = await RestoreStaleOverturns(stale);
            stale.RemoveAll(row => row.Kind == (int) StandingChangeKind.Overturn && owed.Contains(row.Id));

            foreach (var group in stale.Where(ShouldUndo).GroupBy(row => row.ReceiverUserId))
            {
                var receiver = new NetUserId(group.Key);
                var result = await _manager.SetStatus(
                    receiver,
                    group.Select(row => row.Id).ToList(),
                    StandingChangeStatus.Undone,
                    StandingChangeStatus.Applied);

                if (result == null)
                    worked = false;

                if (result == null || result.Changed.Count == 0)
                    continue;

                undone += result.Changed.Count;

                AdminLog(LogImpact.Low,
                    $"Antagonist undo left over from an earlier round: {result.Changed.Count} standing changes of {PlayerName(receiver)} undone");

                if (_player.TryGetSessionById(receiver, out var session))
                    SendState(session);
            }

            // Every leftover row has been judged now. Those left standing lose their marks, so they are
            // not read again at every round start; those that could not be undone keep theirs.
            await _manager.ClearMarks(stale.Where(row => !ShouldUndo(row)).Select(row => row.Id).ToList());

            return worked ? undone : null;
        }
        catch (Exception e)
        {
            Log.Error($"Could not undo leftover standing changes: {e}");
            return null;
        }
    }

    private void OnRoleAdded(RoleAddedEvent ev)
    {
        if (!HasCountedAntagRole(ev.MindId, ev.Mind) || AccountOf(ev.Mind) is not { } account)
            return;

        // Latched, because a removed antagonist role is forgotten.
        if (!_antagAccounts.Add(account) || _cfg.GetCVar(MeritCVars.AntagUndo) != "whole_round")
            return;

        // Under "whole_round" what the account received earlier this round is marked too, so that the
        // undo survives a crash.
        var ids = new List<int>();
        foreach (var row in _roundRows.Values)
        {
            if (row.ReceiverUserId != account.UserId || row.Antag)
                continue;

            row.Antag = true;
            ids.Add(row.Id);
        }

        if (ids.Count > 0)
            _ = _manager.Mark(account, ids);
    }

    #endregion

    #region State

    /// <summary>
    /// How many requests a player may make inside <see cref="RequestWindow"/>. A person at a window stays far
    /// below this; a client that floods is refused and nothing is logged.
    /// </summary>
    public const int RequestBurst = 30;

    private static readonly TimeSpan RequestWindow = TimeSpan.FromSeconds(5);

    private readonly Dictionary<NetUserId, (TimeSpan Since, int Count)> _requests = new();

    /// <summary>
    /// Counts one state, change or overturn request of a player and says whether it may be answered.
    /// </summary>
    public bool AllowRequest(NetUserId user)
    {
        var now = _timing.RealTime;
        var (since, count) = _requests.GetValueOrDefault(user);

        if (count == 0 || now - since >= RequestWindow)
            (since, count) = (now, 0);

        _requests[user] = (since, count + 1);
        return count < RequestBurst;
    }

    private void OnStateRequest(MeritStateRequestEvent ev, EntitySessionEventArgs args)
    {
        if (AllowRequest(args.SenderSession.UserId))
            SendState(args.SenderSession);
    }

    private void OnChangeRequest(MeritChangeRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;

        MeritChangeAttempt attempt;
        if (!AllowRequest(session.UserId))
            attempt = Refused(Loc.GetString("merits-request-fail-busy"));
        else if (session.GetMind() is not { } authorMind)
            attempt = Refused(Loc.GetString("merits-issue-fail-giver"));
        else if (!PassesPdaRule(session, authorMind, ev.Pda))
            attempt = Refused(Loc.GetString("merits-ledger-fail-pda"));
        else if (!_tokenToMind.TryGetValue(ev.Token, out var receiverMind) || !Exists(receiverMind))
            attempt = Refused(Loc.GetString("merits-issue-fail-target"));
        else
            attempt = TryChange(authorMind, receiverMind, ev.Department ?? string.Empty, ev.Amount, ev.Reason);

        _ = Answer(session, attempt, result => new MeritChangeResultEvent(result.Stored, result.Message));
    }

    private void OnOverturnRequest(MeritOverturnRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;

        MeritChangeAttempt attempt;
        if (!AllowRequest(session.UserId))
            attempt = Refused(Loc.GetString("merits-request-fail-busy"));
        else if (session.GetMind() is not { } mind)
            attempt = Refused(Loc.GetString("merits-issue-fail-giver"));
        else if (!PassesPdaRule(session, mind, ev.Pda))
            attempt = Refused(Loc.GetString("merits-ledger-fail-pda"));
        else if (!_handleToRow.TryGetValue(ev.Handle, out var rowId))
            attempt = Refused(Loc.GetString("merits-overturn-fail-row"));
        else
            attempt = TryOverturn(mind, rowId, ev.Reason, ev.Investigated);

        _ = Answer(session, attempt, result => new MeritOverturnResultEvent(result.Stored, result.Message));
    }

    private async Task Answer(ICommonSession session, MeritChangeAttempt attempt, Func<MeritChangeResult, EntityEventArgs> build)
    {
        // The task never faults.
        var result = await attempt.Done;

        if (_player.TryGetSessionById(session.UserId, out var current) && current == session)
            RaiseNetworkEvent(build(result), session);
    }

    private void OnPlayerLoaded(ICommonSession session)
    {
        // This runs inside the user-data load, where an exception disconnects the player, and it can run
        // before the session has its content data.
        try
        {
            SendState(session);
        }
        catch (Exception e)
        {
            Log.Info($"Could not send the service record to {session}: {e}");
        }
    }

    /// <summary>
    /// Builds the history lines a player is sent from their own rows. The antagonist marks never leave the
    /// server.
    /// </summary>
    private static MeritEntryData EntryData(StandingChange row, int id, int handle, bool hideAuthor = false)
    {
        return new MeritEntryData(
            id,
            handle,
            row.Department,
            row.Amount,
            row.Applied,
            (StandingChangeKind) row.Kind,
            (StandingChangeStatus) row.Status,
            row.Reason,
            hideAuthor ? null : row.AuthorName,
            row.AuthorJob,
            row.JobFrom,
            row.JobTo,
            row.RoundId,
            row.IssuedAt);
    }

    /// <summary>
    /// Sends a player their own record.
    /// </summary>
    public void SendState(ICommonSession session)
    {
        var user = session.UserId;
        var standing = _manager.GetStanding(user);
        var roundId = _ticker.RunLevel == GameRunLevel.PreRoundLobby ? 0 : _ticker.RoundId;

        var history = new List<MeritEntryData>();
        var roundNet = new Dictionary<string, int>();
        if (_manager.TryGetRows(user, out var rows))
        {
            foreach (var row in rows)
            {
                if (history.Count < HistoryLength)
                    history.Add(EntryData(row, row.Id, 0, hideAuthor: row.Kind == (int) StandingChangeKind.Admin));

                if (roundId != 0
                    && row.RoundId == roundId
                    && row.Status == (int) StandingChangeStatus.Applied
                    && row.Applied != 0)
                    roundNet[row.Department] = roundNet.GetValueOrDefault(row.Department) + row.Applied;
            }
        }

        foreach (var department in roundNet.Where(pair => pair.Value == 0).Select(pair => pair.Key).ToList())
        {
            roundNet.Remove(department);
        }

        string? job = null;
        List<string>? departments = null;
        string? movedFrom = null;
        var roundsWorked = 0;

        // The player's own character in the running round, in the job the service record lists it under.
        if (_ticker.RunLevel == GameRunLevel.InRound
            && session.GetMind() is { } ownMind
            && CurrentJob(ownMind) is { } ownJob)
        {
            job = ownJob.Id;
            roundsWorked = _manager.GetJobRounds(user, job);

            if (TryGetReceiver(ownMind, out _, out var current))
            {
                departments = current.Select(department => department.Id).ToList();
                movedFrom = MovedFromOf(ownMind);
            }
        }

        RaiseNetworkEvent(
            new MeritStateEvent(
                standing,
                roundNet,
                history,
                GetAuthorityData(session),
                _gate.RoundDecided,
                _gate.OpenJobs(),
                _exam.GetExamData(user),
                _manager.Max,
                roundId,
                job,
                departments,
                roundsWorked,
                movedFrom,
                _manager.IsLoaded(user)),
            session);
    }

    /// <summary>
    /// What a player may do as a rank holder in the running round: the part of their state that says so.
    /// Null for everyone who holds no rank, and for everyone outside a running round.
    /// </summary>
    public MeritAuthorityData? GetAuthorityData(ICommonSession session)
    {
        if (!_enabled
            || _ticker.RunLevel != GameRunLevel.InRound
            || session.GetMind() is not { } mindId
            || !TryGetRank(mindId, out var rank))
            return null;

        var pool = StandingMath.Remaining(PoolLimit(rank), PoolUsed(rank.Seat));
        var employee = EmployeeLimit(rank);

        return new MeritAuthorityData(
            rank.Kind,
            rank.Department?.Id,
            XOf(rank),
            pool.Plus,
            pool.Minus,
            employee.Plus,
            employee.Minus,
            OverturnsLeft(rank),
            MovesLeft(rank),
            NeedsPda(mindId),
            // Someone who is not bound to a PDA is told of none, so their requests name none.
            NeedsPda(mindId) && _issuedPda.TryGetValue(mindId, out var pda) && Exists(pda) ? GetNetEntity(pda) : null,
            BuildRoster(mindId));
    }

    /// <summary>
    /// Sends every player whose standing is loaded their record.
    /// </summary>
    public void SendStateToAll()
    {
        foreach (var session in _player.Sessions)
        {
            if (_manager.IsLoaded(session.UserId))
                SendState(session);
        }
    }

    #endregion

    #region Spawning

    private void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        if (ev.Player.GetMind() is { } spawnedMind)
        {
            if (ev.JobId != null)
            {
                RecordSpawn(spawnedMind, ev.JobId, ev.LateJoin);

                // Rounds worked in the job, for the header of the record. Counted at spawn, so a crash
                // cannot lose it, and at most once per round and job.
                if (_enabled)
                    _ = CountJobRound(ev.Player, ev.JobId, _ticker.RoundId);
            }

            RememberSpawnCard(ev.Mob, spawnedMind);
            IssuePda(ev.Mob, spawnedMind);
            _spawnBody.TryAdd(spawnedMind, GetNetEntity(ev.Mob));
        }

        if (_enabled)
        {
            // A rank holder gets the crew ledger and the service record on the PDA issued to them, with
            // room made for both. Everyone else gets the service record where it fits.
            if (ev.Player.GetMind() is not { } mindId || !InstallPrograms(mindId))
                InstallRecordProgram(ev.Mob);

            if (ev.JobId != null && TryGetRules(out var rules) && rules.ActionJobs.Contains(ev.JobId))
                _actions.AddAction(ev.Mob, OpenRecordAction);
        }

        SendState(ev.Player);

        if (!_enabled || _ticker.RunLevel != GameRunLevel.InRound)
            return;

        // The roster is part of a rank holder's state, so a late joiner would otherwise be missing from an
        // open window until it is reopened.
        RefreshAuthorities(ev.Player);
    }

    private async Task CountJobRound(ICommonSession session, string job, int roundId)
    {
        try
        {
            if (await _manager.AddJobRound(session.UserId, job, roundId) != null
                && _player.TryGetSessionById(session.UserId, out var current))
                SendState(current);
        }
        catch (Exception e)
        {
            Log.Info($"Could not count a round worked: {e}");
        }
    }

    /// <summary>
    /// Sends every connected rank holder their state again, because their roster changed.
    /// </summary>
    private void RefreshAuthorities(params ICommonSession?[] except)
    {
        foreach (var session in _player.Sessions)
        {
            if (!except.Contains(session)
                && _manager.IsLoaded(session.UserId)
                && session.GetMind() is { } mindId
                && TryGetRank(mindId, out _))
                SendState(session);
        }
    }

    /// <summary>
    /// Puts the service record program on the PDA a crew member spawned with. A PDA whose disk is full simply
    /// goes without; the console command remains.
    /// </summary>
    private void InstallRecordProgram(EntityUid mob)
    {
        if (!_inventory.TryGetSlotEntity(mob, "id", out var pda)
            || !TryComp<CartridgeLoaderComponent>(pda, out var loader))
            return;

        if (!HasProgram(pda.Value, RecordCartridge))
            _cartridgeLoader.InstallProgram((pda.Value, loader), RecordCartridge, deinstallable: false);
    }

    private void OnOpenRecordAction(MeritOpenRecordActionEvent args)
    {
        if (args.Handled || !_player.TryGetSessionByEntity(args.Performer, out var session))
            return;

        RaiseNetworkEvent(new MeritOpenWindowEvent(), session);
        args.Handled = true;
    }

    #endregion

    #region Administration

    /// <summary>
    /// An administrator's correction: adds a signed amount to a counter, or with <paramref name="setValue"/>
    /// sets it exactly. Limited only by 0 and the maximum; it uses nobody's allowance.
    /// </summary>
    /// <returns>What it did. Null when it could not be stored (no player row).</returns>
    public async Task<StandingApplyResult?> AdminGrant(
        NetUserId user,
        ProtoId<DepartmentPrototype> department,
        int amount,
        string adminName,
        string? reason,
        int? setValue = null)
    {
        var row = new StandingChange
        {
            ReceiverUserId = user.UserId,
            AuthorUserId = null,
            Department = department.Id,
            Amount = setValue == null ? amount : 0,
            SetValue = setValue,
            Kind = (int) StandingChangeKind.Admin,
            Status = (int) StandingChangeStatus.Applied,
            Reason = CleanReason(reason) is { Length: > 0 } text ? text : "-",
            AuthorName = Truncate(adminName, MaxNameLength),
            AuthorJob = null,
            ReceiverName = _player.TryGetSessionById(user, out var named) ? Truncate(named.Name, MaxNameLength) : null,
            RoundId = _ticker.RoundId,
            IssuedAt = DateTime.UtcNow,
        };

        var result = await _manager.Apply(row);
        if (result is not { Stored: true } stored)
            return null;

        AdminLog(LogImpact.Medium,
            setValue == null
                ? $"{adminName} changed the standing points of {PlayerName(user)} in {department.Id} by {Signed(amount)} (applied {Signed(stored.Applied)}, now {stored.Points}): {row.Reason} (entry {row.Id})"
                : $"{adminName} set the standing points of {PlayerName(user)} in {department.Id} to {setValue} (moved {Signed(stored.Applied)}, now {stored.Points}): {row.Reason} (entry {row.Id})");

        AfterAdminChange(user);
        return result;
    }

    /// <summary>
    /// Voids an entry that counts, or restores a voided one; the counter is replayed either way. An entry
    /// that was overturned or undone at round end can be neither.
    /// </summary>
    /// <returns>Null when there is no such entry or it has another status; else whether it is voided now.</returns>
    public async Task<bool?> AdminToggleVoided(int entryId, string adminName = "An administrator")
    {
        var entry = await _manager.GetEntry(entryId);
        if (entry == null)
            return null;

        var voided = entry.Status == (int) StandingChangeStatus.Applied;
        if (!voided && entry.Status != (int) StandingChangeStatus.Voided)
            return null;

        var receiver = new NetUserId(entry.ReceiverUserId);
        var result = await _manager.SetStatus(
            receiver,
            new[] { entryId },
            voided ? StandingChangeStatus.Voided : StandingChangeStatus.Applied,
            voided ? StandingChangeStatus.Applied : StandingChangeStatus.Voided);

        if (result == null || result.Changed.Count == 0)
            return null;

        if (_roundRows.TryGetValue(entryId, out var row))
            row.Status = (int) (voided ? StandingChangeStatus.Voided : StandingChangeStatus.Applied);

        AdminLog(LogImpact.Medium,
            $"{adminName} {(voided ? "voided" : "restored")} standing change {entryId} of {PlayerName(receiver)} ({Signed(entry.Amount)} in {entry.Department}); now {string.Join(", ", result.Counters.Select(counter => $"{counter.Department} {counter.Points}"))}");

        AfterAdminChange(receiver);

        if (entry.AuthorUserId is { } author && _player.TryGetSessionById(new NetUserId(author), out var authorSession))
            SendState(authorSession);

        return voided;
    }

    /// <summary>
    /// Voids every award and deduction an account gave in one round that still counts.
    /// </summary>
    /// <returns>How many entries were voided.</returns>
    public async Task<int> AdminVoidGiven(NetUserId author, int roundId, string adminName = "An administrator")
    {
        var given = await _manager.GetGivenOffline(author, DateTime.UnixEpoch);
        var voided = 0;

        foreach (var group in given
                     .Where(row => row.RoundId == roundId
                                   && row.Status == (int) StandingChangeStatus.Applied
                                   && row.Kind is (int) StandingChangeKind.Award or (int) StandingChangeKind.Deduction)
                     .GroupBy(row => row.ReceiverUserId))
        {
            var receiver = new NetUserId(group.Key);
            var result = await _manager.SetStatus(
                receiver,
                group.Select(row => row.Id).ToList(),
                StandingChangeStatus.Voided,
                StandingChangeStatus.Applied);

            if (result == null)
                continue;

            voided += result.Changed.Count;

            foreach (var id in result.Changed)
            {
                if (_roundRows.TryGetValue(id, out var row))
                    row.Status = (int) StandingChangeStatus.Voided;
            }

            AfterAdminChange(receiver);
        }

        AdminLog(LogImpact.Medium,
            $"{adminName} voided the {voided} standing changes {PlayerName(author)} made in round {roundId}");

        if (_player.TryGetSessionById(author, out var authorSession))
            SendState(authorSession);

        return voided;
    }

    /// <summary>
    /// Replays an account's counters, stores the result and reports what differed.
    /// </summary>
    public async Task<List<(string Department, int Stored, int Replayed)>> AdminRecount(NetUserId user, string adminName)
    {
        var differences = await _manager.Recount(user, true);

        AdminLog(LogImpact.Medium,
            $"{adminName} recounted the standing points of {PlayerName(user)}: {(differences.Count == 0 ? "no difference" : string.Join(", ", differences.Select(d => $"{d.Department} {d.Stored} -> {d.Replayed}")))}");

        if (differences.Count > 0)
            AfterAdminChange(user);

        return differences;
    }

    /// <summary>
    /// What an administrator is told about a player's rank and allowances in the running round. Null when
    /// the player holds no rank now.
    /// </summary>
    public MeritLimitsReport? GetLimitsReport(NetUserId user)
    {
        if (!_player.TryGetSessionById(user, out var session)
            || session.GetMind() is not { } mindId
            || !TryGetRank(mindId, out var rank))
            return null;

        var people = new List<(string Name, StandingAllowance Employee, StandingAllowance Pair)>();
        foreach (var (key, used) in _employeeUsed)
        {
            if (key.Seat == rank.Seat)
                people.Add((PlayerName(key.Receiver), used, PairUsed(user, key.Receiver)));
        }

        return new MeritLimitsReport(
            rank,
            XOf(rank),
            EmployeeLimit(rank),
            PoolLimit(rank),
            PoolUsed(rank.Seat),
            PairLimit(),
            OverturnLimit(rank),
            OverturnsLeft(rank),
            MoveLimit(),
            MovesLeft(rank),
            people);
    }

    private void AfterAdminChange(NetUserId user)
    {
        if (_player.TryGetSessionById(user, out var session))
            SendState(session);

        RefreshAuthorities(session);
    }

    #endregion

    /// <summary>
    /// The job a mind spawned with, once per mind and round.
    /// </summary>
    private sealed class CrewRecord
    {
        public ProtoId<JobPrototype> Job;
        public bool LateJoin;
        public TimeSpan JoinedAt;
    }

    /// <summary>
    /// A change on its way to the database.
    /// </summary>
    private sealed record Reservation(ProtoId<JobPrototype> Seat, NetUserId Author, NetUserId Receiver, int Amount, int Generation);

    /// <summary>
    /// What one author account has given this round, for statistics and alerts.
    /// </summary>
    private sealed class GivenRound
    {
        public StandingAllowance Used;
        public string? Job;
        public readonly HashSet<NetUserId> Receivers = new();
    }
}

/// <summary>
/// A rank holder's allowances in the running round, for <c>merits_limits</c>.
/// </summary>
public sealed record MeritLimitsReport(
    MeritRank Rank,
    int X,
    StandingAllowance EmployeeLimit,
    StandingAllowance PoolLimit,
    StandingAllowance PoolUsed,
    StandingAllowance PairLimit,
    int OverturnLimit,
    int OverturnsLeft,
    int MoveLimit,
    int MovesLeft,
    List<(string Name, StandingAllowance Employee, StandingAllowance Pair)> People);
