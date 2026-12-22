// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Merits.Audit;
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
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Players;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.Roles.Jobs;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.Merits;

/// <summary>
/// The rules of the service record during a round: who may record an entry for whom, the budgets and limits,
/// filing at round end, notices, and the state sent to each player.
/// </summary>
/// <remarks>
/// "Account" always means the player who owns or first owned a mind. Authority and department come from the
/// job a mind joined as, never from an ID card.
/// </remarks>
public sealed partial class MeritSystem : EntitySystem
{
    [Dependency] private MeritManager _manager = default!;
    [Dependency] private MeritGateSystem _gate = default!;
    [Dependency] private MeritExamSystem _exam = default!;
    [Dependency] private MeritAuditRuleSystem _audit = default!;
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

    public const string AdminGrantReason = "AdminGrant";
    public const int MaxNoteLength = 200;
    public const int RequiredNoteLength = 10;
    public const int HistoryLength = 50;
    private const int MaxNameLength = 64;

    public static readonly EntProtoId OpenRecordAction = "ActionMeritsOpenRecord";
    private static readonly EntProtoId RecordCartridge = "MeritRecordCartridge";

    // Round state, all cleared on round restart.
    private readonly Dictionary<NetUserId, GiverRound> _givers = new();
    private readonly Dictionary<NetUserId, (int Merits, int Demerits)> _receivedThisRound = new();
    private readonly HashSet<NetUserId> _antagThisRound = new();
    private readonly Dictionary<NetUserId, TimeSpan> _joinedAt = new();
    private readonly List<MeritEntry> _roundEntries = new();
    private readonly Dictionary<int, EntityUid> _tokenToMind = new();
    private readonly Dictionary<EntityUid, int> _mindToToken = new();
    private int _nextToken = 1;

    // Settings.
    private bool _enabled;
    private string _noteMode = "optional";
    private string _antagRule = "none";
    private int _minCrew;
    private int _minRoundMinutes;
    private int _receiverRoundCap;
    private int _pairWindowDays;
    private int _pairWindowMerits;
    private int _pairWindowDemerits;
    private int _reciprocalHours;
    private int _demeritLapseDays;
    private bool _roundEndSummary;

    /// <summary>
    /// The id of the round whose entries have been settled, 0 when none.
    /// </summary>
    public int SettledRound { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<MeritStateRequestEvent>(OnStateRequest);
        SubscribeNetworkEvent<MeritIssueRequestEvent>(OnIssueRequest);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawnComplete);
        SubscribeLocalEvent<RoleAddedEvent>(OnRoleAdded);
        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting);
        SubscribeLocalEvent<RoundEndTextAppendEvent>(OnRoundEndText);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
        SubscribeLocalEvent<MeritOpenRecordActionEvent>(OnOpenRecordAction);

        Subs.CVar(_cfg, MeritCVars.Enabled, OnEnabledChanged, true);
        Subs.CVar(_cfg, MeritCVars.Gate, _ => SendStateToAll());
        Subs.CVar(_cfg, MeritCVars.GateMinQualified, _ => SendStateToAll());
        Subs.CVar(_cfg, MeritCVars.NoteMode, value => _noteMode = value, true);
        Subs.CVar(_cfg, MeritCVars.AntagRule, value => _antagRule = value, true);
        Subs.CVar(_cfg, MeritCVars.MinCrew, value => _minCrew = value, true);
        Subs.CVar(_cfg, MeritCVars.MinRoundMinutes, value => _minRoundMinutes = value, true);
        Subs.CVar(_cfg, MeritCVars.ReceiverRoundCap, value => _receiverRoundCap = value, true);
        Subs.CVar(_cfg, MeritCVars.PairWindowDays, value => _pairWindowDays = value, true);
        Subs.CVar(_cfg, MeritCVars.PairWindowMerits, value => _pairWindowMerits = value, true);
        Subs.CVar(_cfg, MeritCVars.PairWindowDemerits, value => _pairWindowDemerits = value, true);
        Subs.CVar(_cfg, MeritCVars.ReciprocalHours, value => _reciprocalHours = value, true);
        Subs.CVar(_cfg, MeritCVars.DemeritLapseDays, OnStandingSettingChanged, true);
        Subs.CVar(_cfg, MeritCVars.StandingFloor, _ => SendStateToAll());
        Subs.CVar(_cfg, MeritCVars.RoundEndSummary, value => _roundEndSummary = value, true);
        Subs.CVar(_cfg, MeritCVars.ExamRequired, _ => OnExamRequiredChanged());
        Subs.CVar(_cfg, MeritCVars.ExamRetryMinutes, _ => SendStateToAll());

        _manager.PlayerLoaded += OnPlayerLoaded;
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _manager.PlayerLoaded -= OnPlayerLoaded;
    }

    private void OnEnabledChanged(bool value)
    {
        if (_enabled == value)
            return;

        _enabled = value;
        SendStateToAll();
    }

    /// <summary>
    /// The command exam became, or stopped being, part of qualifying: who qualifies has to be counted anew,
    /// and every player's record says whether the exam is needed.
    /// </summary>
    private void OnExamRequiredChanged()
    {
        _ = RecountAndPush();
        SendStateToAll();
    }

    private void OnStandingSettingChanged(int value)
    {
        if (_demeritLapseDays == value)
            return;

        _demeritLapseDays = value;
        SendStateToAll();
    }

    #region Rules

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
    /// Whether the job of a mind may record entries, and for whom and how many.
    /// </summary>
    public bool TryGetAuthority(
        EntityUid mindId,
        out bool stationWide,
        out List<ProtoId<DepartmentPrototype>> departments,
        [NotNullWhen(true)] out MeritBudget? budget)
    {
        stationWide = false;
        departments = new List<ProtoId<DepartmentPrototype>>();
        budget = null;

        if (!TryGetRules(out var rules)
            || !_jobs.MindTryGetJobId(mindId, out var jobId)
            || jobId is not { } job)
            return false;

        if (rules.StationWide.Contains(job))
        {
            stationWide = true;
            departments.AddRange(rules.Departments);
            budget = rules.StationWideBudget;
        }
        else if (rules.Heads.TryGetValue(job, out var headDepartments))
        {
            departments.AddRange(headDepartments);
            budget = rules.HeadBudget;
        }
        else
        {
            return false;
        }

        if (rules.BudgetOverrides.TryGetValue(job, out var custom))
            budget = custom;

        return true;
    }

    /// <summary>
    /// Whether a mind can be given entries, and for which account and department they would be stored.
    /// </summary>
    public bool TryGetReceiver(EntityUid mindId, out NetUserId account, out ProtoId<DepartmentPrototype> department)
    {
        account = default;
        department = default;

        if (!TryGetRules(out var rules)
            || !TryComp<MindComponent>(mindId, out var mind)
            || AccountOf(mind) is not { } user
            || !_jobs.MindTryGetJobId(mindId, out var jobId)
            || jobId is not { } job
            || !_jobs.TryGetPrimaryDepartment(job.Id, out var primary)
            || !rules.Departments.Contains(primary.ID)
            || !PassesBodyRule(mindId, mind))
            return false;

        account = user;
        department = primary.ID;
        return true;
    }

    /// <summary>
    /// Silicons have no part in the service record. Nothing removes the job from a crew member who was turned
    /// into a cyborg, so the body is checked: an ordinary crew job in a cyborg chassis or a borg brain fails.
    /// Jobs that spawn as their own entity (station AI, cyborg) are exempt.
    /// </summary>
    public bool PassesBodyRule(EntityUid mindId, MindComponent mind)
    {
        if (_jobs.MindTryGetJob(mindId, out var job) && job.JobEntity != null)
            return true;

        if (mind.OwnedEntity is not { } body)
            return true;

        return !HasComp<BorgChassisComponent>(body) && !HasComp<BorgBrainComponent>(body);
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
    /// Whether the antagonist rule strikes a row, judged from who held an antagonist role this round.
    /// With the shipped setting ("none") nothing is ever struck.
    /// </summary>
    public bool RuleStrikes(MeritEntry row)
    {
        switch (_antagRule)
        {
            case "receiver":
                return _antagThisRound.Contains(new NetUserId(row.ReceiverUserId));
            case "both":
                return _antagThisRound.Contains(new NetUserId(row.ReceiverUserId))
                       || row.GiverUserId is { } giver && _antagThisRound.Contains(new NetUserId(giver));
            default:
                return false;
        }
    }

    /// <summary>
    /// Marks the pending entries of this round that the antagonist rule now strikes. The mark is hidden from
    /// players; it exists so that the rule survives a crash.
    /// </summary>
    private void FlagEntriesOf(NetUserId account)
    {
        foreach (var row in _roundEntries)
        {
            if (row.Status != (int) MeritEntryStatus.Pending
                || row.ReceiverUserId != account.UserId && row.GiverUserId != account.UserId
                || !RuleStrikes(row))
                continue;

            row.Status = (int) MeritEntryStatus.Flagged;
            _ = _manager.SetStatus(row.Id, MeritEntryStatus.Flagged);
        }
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
    /// Connected players with a living body and a job, counted by the primary department of the job.
    /// </summary>
    public Dictionary<ProtoId<DepartmentPrototype>, int> CountLivingCrewByDepartment()
    {
        var counts = new Dictionary<ProtoId<DepartmentPrototype>, int>();
        foreach (var session in _player.Sessions)
        {
            if (session.AttachedEntity is not { } entity
                || HasComp<GhostComponent>(entity)
                || _mobState.IsDead(entity)
                || session.GetMind() is not { } mindId
                || !_jobs.MindTryGetJobId(mindId, out var job)
                || job == null
                || !_jobs.TryGetPrimaryDepartment(job.Value.Id, out var primary))
                continue;

            counts[primary.ID] = counts.GetValueOrDefault(primary.ID) + 1;
        }

        return counts;
    }

    /// <summary>
    /// The primary departments of every crew character an account has had this round. This is what keeps a
    /// dead engineer who becomes the inspector from auditing Engineering.
    /// </summary>
    public HashSet<ProtoId<DepartmentPrototype>> DepartmentsOf(NetUserId account)
    {
        var departments = new HashSet<ProtoId<DepartmentPrototype>>();

        var query = EntityQueryEnumerator<MindComponent>();
        while (query.MoveNext(out var mindId, out var mind))
        {
            if (AccountOf(mind) != account
                || !_jobs.MindTryGetJobId(mindId, out var job)
                || job == null
                || !_jobs.TryGetPrimaryDepartment(job.Value.Id, out var primary))
                continue;

            departments.Add(primary.ID);
        }

        return departments;
    }

    /// <summary>
    /// The crew of a department that an audit verdict is recorded for: everyone who joined with a job of that
    /// department long enough ago, dead or gone included, one mind per account, never the inspector.
    /// </summary>
    public List<(NetUserId Account, EntityUid Mind)> AuditReceivers(
        ProtoId<DepartmentPrototype> department,
        NetUserId? inspector)
    {
        var receivers = new List<(NetUserId Account, EntityUid Mind)>();
        var seen = new HashSet<NetUserId>();
        var minAge = TimeSpan.FromMinutes(_minRoundMinutes);
        var now = _ticker.RoundDuration();

        var query = EntityQueryEnumerator<MindComponent>();
        while (query.MoveNext(out var mindId, out _))
        {
            if (!TryGetReceiver(mindId, out var account, out var theirs)
                || theirs != department
                || account == inspector
                || _joinedAt.TryGetValue(account, out var joined) && now - joined < minAge
                || !seen.Add(account))
                continue;

            receivers.Add((account, mindId));
        }

        return receivers;
    }

    /// <summary>
    /// The name of the character of a mind, as it is stored on an entry.
    /// </summary>
    public string EntryName(EntityUid mindId)
    {
        return TryComp<MindComponent>(mindId, out var mind)
            ? Truncate(CharacterName(mindId, mind), MaxNameLength)
            : string.Empty;
    }

    /// <summary>
    /// The crew a giver may record entries for: every mind that joined with a crew job, with its true name
    /// and job. It keeps listing crew who died or left, so a name leaving the list never signals anything.
    /// </summary>
    public List<MeritRosterEntry> BuildRoster(EntityUid giverMind)
    {
        var roster = new List<MeritRosterEntry>();

        if (!TryComp<MindComponent>(giverMind, out var giver)
            || !TryGetAuthority(giverMind, out var stationWide, out var departments, out _))
            return roster;

        var giverAccount = AccountOf(giver);

        var query = EntityQueryEnumerator<MindComponent>();
        while (query.MoveNext(out var mindId, out var mind))
        {
            if (mindId == giverMind
                || !TryGetReceiver(mindId, out var account, out var department)
                || account == giverAccount
                || !InScope(mindId, department, stationWide, departments))
                continue;

            _jobs.MindTryGetJobId(mindId, out var jobId);
            var job = jobId?.Id ?? string.Empty;

            roster.Add(new MeritRosterEntry(GetToken(mindId), CharacterName(mindId, mind), job, department.Id));
        }

        roster.Sort((a, b) =>
        {
            var byDepartment = string.CompareOrdinal(a.Department, b.Department);
            return byDepartment != 0 ? byDepartment : string.Compare(a.Name, b.Name, StringComparison.CurrentCulture);
        });

        return roster;
    }

    /// <summary>
    /// A giver reaches a receiver when the receiver's department is one of theirs. Heads and station-wide
    /// authorities can receive only from a station-wide giver.
    /// </summary>
    private bool InScope(
        EntityUid receiverMind,
        ProtoId<DepartmentPrototype> department,
        bool stationWide,
        List<ProtoId<DepartmentPrototype>> departments)
    {
        if (stationWide)
            return true;

        return departments.Contains(department) && !TryGetAuthority(receiverMind, out _, out _, out _);
    }

    private int GetToken(EntityUid mindId)
    {
        if (_mindToToken.TryGetValue(mindId, out var token))
            return token;

        token = _nextToken++;
        _mindToToken[mindId] = token;
        _tokenToMind[token] = mindId;
        return token;
    }

    private string CharacterName(EntityUid mindId, MindComponent mind)
    {
        if (!string.IsNullOrWhiteSpace(mind.CharacterName))
            return mind.CharacterName;

        return _jobs.MindTryGetJob(mindId, out var job) ? job.LocalizedName : Name(mindId);
    }

    #endregion

    #region Issuing

    /// <summary>
    /// Records an entry from one mind for another, if every rule allows it. The entry is stored in the
    /// background; <paramref name="message"/> is the localised answer for the giver either way.
    /// </summary>
    public bool TryIssue(
        EntityUid giverMind,
        EntityUid receiverMind,
        bool demerit,
        string reasonId,
        string? note,
        out string message)
    {
        if (!_enabled || !TryGetRules(out var rules))
        {
            message = Loc.GetString("merits-issue-fail-disabled");
            return false;
        }

        if (_ticker.RunLevel != GameRunLevel.InRound
            || _ticker.RoundDuration() < TimeSpan.FromMinutes(_minRoundMinutes))
        {
            message = Loc.GetString("merits-issue-fail-round", ("minutes", _minRoundMinutes));
            return false;
        }

        // The giver must be the player who is in that mind now, alive and in their own body.
        if (!TryComp<MindComponent>(giverMind, out var giver)
            || giver.UserId is not { } giverAccount
            || giver.OwnedEntity is not { } giverBody
            || !Exists(giverBody)
            || giver.IsVisitingEntity
            || HasComp<GhostComponent>(giverBody)
            || _mobState.IsDead(giverBody)
            || !PassesBodyRule(giverMind, giver))
        {
            message = Loc.GetString("merits-issue-fail-giver");
            return false;
        }

        if (!TryGetAuthority(giverMind, out var stationWide, out var departments, out var budget))
        {
            message = Loc.GetString("merits-issue-fail-authority");
            return false;
        }

        if (!TryComp<MindComponent>(receiverMind, out var receiver)
            || !TryGetReceiver(receiverMind, out var receiverAccount, out var department)
            || receiverAccount == giverAccount
            || receiverMind == giverMind)
        {
            message = Loc.GetString("merits-issue-fail-target");
            return false;
        }

        if (!InScope(receiverMind, department, stationWide, departments))
        {
            message = Loc.GetString("merits-issue-fail-scope");
            return false;
        }

        var minAge = TimeSpan.FromMinutes(_minRoundMinutes);
        if (_joinedAt.TryGetValue(receiverAccount, out var joined) && _ticker.RoundDuration() - joined < minAge)
        {
            message = Loc.GetString("merits-issue-fail-new");
            return false;
        }

        if (CountLivingCrew() < _minCrew)
        {
            message = Loc.GetString("merits-issue-fail-crew");
            return false;
        }

        if (!(demerit ? rules.DemeritReasons : rules.MeritReasons).Contains(reasonId))
        {
            message = Loc.GetString("merits-issue-fail-reason");
            return false;
        }

        note = CleanNote(note);
        if (_noteMode == "required" && (note == null || note.Length < RequiredNoteLength))
        {
            message = Loc.GetString("merits-issue-fail-note");
            return false;
        }

        var round = _givers.GetOrNew(giverAccount);
        if ((demerit ? round.DemeritsUsed : round.MeritsUsed) >= (demerit ? budget.Demerits : budget.Merits))
        {
            message = Loc.GetString("merits-issue-fail-budget");
            return false;
        }

        if (round.Targets.Contains(receiverAccount))
        {
            message = Loc.GetString("merits-issue-fail-repeat");
            return false;
        }

        var got = _receivedThisRound.GetValueOrDefault(receiverAccount);
        if ((demerit ? got.Demerits : got.Merits) >= _receiverRoundCap)
        {
            message = Loc.GetString("merits-issue-fail-cap");
            return false;
        }

        var now = DateTime.UtcNow;
        if (PairLimitReached(giverAccount, receiverAccount, demerit, now))
        {
            message = Loc.GetString(demerit ? "merits-issue-fail-pair-demerit" : "merits-issue-fail-pair");
            return false;
        }

        if (!demerit && ReceivedMeritFrom(giverAccount, receiverAccount, now))
        {
            message = Loc.GetString("merits-issue-fail-reciprocal");
            return false;
        }

        // Everything passed: reserve, then store in the background.
        if (demerit)
            round.DemeritsUsed++;
        else
            round.MeritsUsed++;

        round.Targets.Add(receiverAccount);
        _receivedThisRound[receiverAccount] = demerit ? (got.Merits, got.Demerits + 1) : (got.Merits + 1, got.Demerits);

        _jobs.MindTryGetJobId(giverMind, out var giverJob);

        var row = new MeritEntry
        {
            ReceiverUserId = receiverAccount.UserId,
            GiverUserId = giverAccount.UserId,
            Department = department.Id,
            Amount = demerit ? -1 : 1,
            Kind = (int) MeritEntryKind.Award,
            Status = (int) MeritEntryStatus.Pending,
            ReasonId = reasonId,
            Note = note,
            GiverName = Truncate(CharacterName(giverMind, giver), MaxNameLength),
            GiverJob = giverJob?.Id,
            ReceiverName = Truncate(CharacterName(receiverMind, receiver), MaxNameLength),
            RoundId = _ticker.RoundId,
            IssuedAt = now,
        };

        if (RuleStrikes(row))
            row.Status = (int) MeritEntryStatus.Flagged;

        _ = FinishIssue(row, giverAccount, receiverAccount, demerit);

        message = Loc.GetString("merits-issue-ok",
            ("merits", budget.Merits - round.MeritsUsed),
            ("demerits", budget.Demerits - round.DemeritsUsed));
        return true;
    }

    /// <summary>
    /// Stores an entry and puts it with the entries of its round, or settles it at once when that round is
    /// already settled. False when it could not be stored (the receiver has no player row).
    /// </summary>
    private async Task<bool> StoreEntry(MeritEntry row)
    {
        var roundId = row.RoundId;
        if (await _manager.AddEntry(row) == null)
            return false;

        if (roundId == _ticker.RoundId && SettledRound != roundId)
        {
            _roundEntries.Add(row);
            return true;
        }

        // The insert finished after its round was settled: settle this one entry now, so that no entry
        // of a properly ended round is left open.
        var status = RuleStrikes(row) ? MeritEntryStatus.Struck : MeritEntryStatus.Filed;
        if (await _manager.SetStatus(row.Id, status))
            row.Status = (int) status;

        // A newly filed entry can change who qualifies for the gated jobs.
        await RecountAndPush();
        return true;
    }

    /// <summary>
    /// Records an entry that no crew member issued (an audit verdict). No budget, receiver counter or pair
    /// limit is read or written. The receiver is told with <paramref name="noticeKey"/>, which is formatted
    /// with the giver's name and the department.
    /// </summary>
    /// <returns>Whether the entry was stored, once the database has answered. Never faults.</returns>
    public Task<bool> RecordSystemEntry(MeritEntry row, string noticeKey)
    {
        return FinishSystemEntry(row, noticeKey);
    }

    private async Task<bool> FinishSystemEntry(MeritEntry row, string noticeKey)
    {
        try
        {
            // An account without a player row is skipped silently.
            if (!await StoreEntry(row))
                return false;

            if (!_player.TryGetSessionById(new NetUserId(row.ReceiverUserId), out var session))
                return true;

            var notice = Loc.GetString(noticeKey,
                ("name", row.GiverName ?? string.Empty),
                ("department", DepartmentName(row.Department)));

            _chat.DispatchServerMessage(session, notice, true);
            SendState(session);
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"Could not record a service record entry: {e}");
            return false;
        }
    }

    private async Task FinishIssue(MeritEntry row, NetUserId giver, NetUserId receiver, bool demerit)
    {
        var roundId = row.RoundId;

        if (!await StoreEntry(row))
        {
            // Not stored (the receiver has no player row): give the reservations back and tell the giver.
            if (roundId == _ticker.RoundId)
                ReleaseReservation(giver, receiver, demerit);

            if (_player.TryGetSessionById(giver, out var giverSession))
            {
                RaiseNetworkEvent(new MeritIssueResultEvent(false, Loc.GetString("merits-issue-fail-storage")), giverSession);
                SendState(giverSession);
            }

            return;
        }

        _adminLog.Add(LogType.GraveShiftMerits,
            LogImpact.Low,
            $"{PlayerName(giver)} ({row.GiverName}, {row.GiverJob}) issued a {(demerit ? "demerit" : "merit")} to {PlayerName(receiver)} ({row.ReceiverName}) in {row.Department}: {row.ReasonId} / {row.Note ?? "no note"} (entry {row.Id})");

        if (_player.TryGetSessionById(receiver, out var receiverSession))
        {
            _chat.DispatchServerMessage(receiverSession, BuildNotice(row, demerit), true);
            SendState(receiverSession);
        }

        if (_player.TryGetSessionById(giver, out var session))
            SendState(session);
    }

    private void ReleaseReservation(NetUserId giver, NetUserId receiver, bool demerit)
    {
        if (_givers.TryGetValue(giver, out var round))
        {
            if (demerit)
                round.DemeritsUsed = Math.Max(0, round.DemeritsUsed - 1);
            else
                round.MeritsUsed = Math.Max(0, round.MeritsUsed - 1);

            round.Targets.Remove(receiver);
        }

        if (_receivedThisRound.TryGetValue(receiver, out var got))
        {
            _receivedThisRound[receiver] = demerit
                ? (got.Merits, Math.Max(0, got.Demerits - 1))
                : (Math.Max(0, got.Merits - 1), got.Demerits);
        }
    }

    private string BuildNotice(MeritEntry row, bool demerit)
    {
        var job = row.GiverJob != null && ProtoMan.TryIndex<JobPrototype>(row.GiverJob, out var jobProto)
            ? jobProto.LocalizedName
            : string.Empty;

        var text = Loc.GetString(demerit ? "merits-notice-demerit" : "merits-notice-merit",
            ("job", job),
            ("name", row.GiverName ?? string.Empty),
            ("department", DepartmentName(row.Department)),
            ("reason", Loc.GetString($"merits-reason-{row.ReasonId}")));

        if (row.Note != null)
            text += " " + Loc.GetString("merits-notice-note", ("note", row.Note));

        return text;
    }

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

    /// <summary>
    /// Whether the giver has already recorded as many entries of this kind for this account as the pair
    /// window allows. Only ordinary awards count, not audit verdicts.
    /// </summary>
    private bool PairLimitReached(NetUserId giver, NetUserId receiver, bool demerit, DateTime now)
    {
        var limit = demerit ? _pairWindowDemerits : _pairWindowMerits;
        if (limit <= 0)
            return false;

        var since = now - TimeSpan.FromDays(_pairWindowDays);
        var count = 0;
        foreach (var row in _manager.GetGivenRecent(giver))
        {
            if (row.ReceiverUserId != receiver.UserId
                || row.Kind != (int) MeritEntryKind.Award
                || row.Status == (int) MeritEntryStatus.Voided
                || row.IssuedAt < since
                || (demerit ? row.Amount >= 0 : row.Amount <= 0))
                continue;

            count++;
        }

        return count >= limit;
    }

    /// <summary>
    /// Whether the receiver gave the giver a merit recently (trading merits).
    /// </summary>
    private bool ReceivedMeritFrom(NetUserId giver, NetUserId receiver, DateTime now)
    {
        if (_reciprocalHours <= 0 || !_manager.TryGetRows(giver, out var received))
            return false;

        var since = now - TimeSpan.FromHours(_reciprocalHours);
        foreach (var row in received)
        {
            if (row.GiverUserId == receiver.UserId
                && row.Kind == (int) MeritEntryKind.Award
                && row.Amount > 0
                && row.Status != (int) MeritEntryStatus.Voided
                && row.IssuedAt >= since)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Trims a note, drops control characters and cuts it to the allowed length. Null when notes are off or
    /// nothing is left.
    /// </summary>
    private string? CleanNote(string? note)
    {
        if (note == null || _noteMode == "off")
            return null;

        var builder = new StringBuilder(Math.Min(note.Length, MaxNoteLength));
        foreach (var character in note)
        {
            if (!char.IsControl(character))
                builder.Append(character);
        }

        var clean = Truncate(builder.ToString().Trim(), MaxNoteLength).Trim();
        return clean.Length == 0 ? null : clean;
    }

    private static string Truncate(string text, int length)
    {
        return text.Length <= length ? text : text[..length];
    }

    #endregion

    #region Filing

    /// <summary>
    /// Files (or, under the antagonist rule, strikes) every entry of this round that is still open. Works per
    /// entry, so it may be called any number of times.
    /// </summary>
    /// <returns>Whether anything was settled, in which case every player has been sent their record.</returns>
    public bool Settle()
    {
        var roundId = _ticker.RoundId;
        var open = _roundEntries
            .Where(row => row.Status is (int) MeritEntryStatus.Pending or (int) MeritEntryStatus.Flagged)
            .ToList();

        SettledRound = roundId;

        if (open.Count == 0)
            return false;

        // Judged now from who was an antagonist this round; the Flagged mark is only for crashes.
        var struck = open.Where(RuleStrikes).Select(row => row.Id).ToHashSet();

        foreach (var row in open)
        {
            row.Status = (int) (struck.Contains(row.Id) ? MeritEntryStatus.Struck : MeritEntryStatus.Filed);
        }

        // The manager changes the cached rows before it awaits, so the state sent below is the new one.
        var filing = new List<Task>();
        foreach (var group in open.GroupBy(row => row.RoundId))
        {
            filing.Add(_manager.Settle(group.Key, struck));
        }

        // The filed entries count towards the gated jobs from now on, so the count is ready long before the
        // next round assigns jobs.
        _ = RecountAfter(filing);

        _adminLog.Add(LogType.GraveShiftMerits,
            LogImpact.Low,
            $"Service record of round {roundId} settled: {open.Count - struck.Count} entries filed, {struck.Count} struck");

        SendStateToAll();
        return true;
    }

    /// <summary>
    /// Recounts who qualifies for the gated jobs once the database has filed a round's entries.
    /// </summary>
    private async Task RecountAfter(List<Task> filing)
    {
        try
        {
            await Task.WhenAll(filing);
            await RecountAndPush();
        }
        catch (Exception e)
        {
            Log.Error($"Could not recount the merit requirements after filing: {e}");
        }
    }

    private void OnRoundEndText(ref RoundEndTextAppendEvent ev)
    {
        // An admin can show the scoreboard mid-round; only the real round end files anything.
        if (_ticker.RunLevel != GameRunLevel.PostRound)
            return;

        // The round is over, so nobody is an authority any more: every client is told, also when nothing
        // was recorded this round.
        if (!Settle())
            SendStateToAll();

        if (!_roundEndSummary)
            return;

        var heading = false;
        foreach (var row in _roundEntries)
        {
            if (row.Status != (int) MeritEntryStatus.Filed
                || row.Amount <= 0
                || row.Kind != (int) MeritEntryKind.Award)
                continue;

            if (!heading)
            {
                ev.AddLine(Loc.GetString("merits-roundend-heading"));
                heading = true;
            }

            var job = row.GiverJob != null && ProtoMan.TryIndex<JobPrototype>(row.GiverJob, out var jobProto)
                ? jobProto.LocalizedName
                : string.Empty;

            ev.AddLine(Loc.GetString("merits-roundend-line",
                ("receiver", FormattedMessage.EscapeText(row.ReceiverName ?? string.Empty)),
                ("department", DepartmentName(row.Department)),
                ("reason", Loc.GetString($"merits-reason-{row.ReasonId}")),
                ("job", FormattedMessage.EscapeText(job))));
        }
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        // Does nothing when the round end already filed everything.
        Settle();

        _givers.Clear();
        _receivedThisRound.Clear();
        _antagThisRound.Clear();
        _joinedAt.Clear();
        _roundEntries.Clear();
        _tokenToMind.Clear();
        _mindToToken.Clear();
        _nextToken = 1;

        // The budgets and the roster of the old round are gone.
        SendStateToAll();
    }

    private void OnRoundStarting(RoundStartingEvent ev)
    {
        // A new round has nothing settled yet. The id only ever grows, so SettledRound of an earlier round
        // never matches a later one.
        _ = RoundStartHousekeeping(ev.Id);
    }

    /// <summary>
    /// Resolves what a crashed earlier round left open and recounts who qualifies for the gated jobs.
    /// </summary>
    private async Task RoundStartHousekeeping(int roundId)
    {
        var resolved = await _manager.FileStale(roundId);
        var waivedChanged = await _gate.Recount();

        if (resolved > 0 || waivedChanged)
            SendStateToAll();
    }

    #endregion

    #region State

    private void OnStateRequest(MeritStateRequestEvent ev, EntitySessionEventArgs args)
    {
        SendState(args.SenderSession);
    }

    private void OnIssueRequest(MeritIssueRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        string message;
        var success = false;

        if (session.GetMind() is not { } giverMind)
            message = Loc.GetString("merits-issue-fail-giver");
        else if (!_tokenToMind.TryGetValue(ev.Token, out var receiverMind) || !Exists(receiverMind))
            message = Loc.GetString("merits-issue-fail-target");
        else
            success = TryIssue(giverMind, receiverMind, ev.Demerit, ev.ReasonId, ev.Note, out message);

        RaiseNetworkEvent(new MeritIssueResultEvent(success, message), session);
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
    /// Sends a player their own record.
    /// </summary>
    public void SendState(ICommonSession session)
    {
        var user = session.UserId;
        var standing = _manager.GetStanding(user);

        var history = new List<MeritEntryData>();
        if (_manager.TryGetRows(user, out var rows))
        {
            var now = DateTime.UtcNow;
            foreach (var row in rows)
            {
                if (history.Count >= HistoryLength)
                    break;

                // The Flagged mark never leaves the server.
                var status = (MeritEntryStatus) row.Status;
                if (status == MeritEntryStatus.Flagged)
                    status = MeritEntryStatus.Pending;

                history.Add(new MeritEntryData(
                    row.Id,
                    row.Department,
                    row.Amount,
                    (MeritEntryKind) row.Kind,
                    status,
                    MeritMath.HasLapsed(row.Amount, row.IssuedAt, now, _demeritLapseDays),
                    row.ReasonId,
                    row.Note,
                    row.GiverName,
                    row.GiverJob,
                    row.RoundId,
                    row.IssuedAt));
            }
        }

        MeritAuthorityData? authority = null;
        if (_enabled
            && _ticker.RunLevel == GameRunLevel.InRound
            && session.GetMind() is { } mindId
            && TryGetAuthority(mindId, out var stationWide, out var departments, out var budget))
        {
            var used = _givers.GetValueOrDefault(user);
            authority = new MeritAuthorityData(
                stationWide,
                departments.Select(d => d.Id).ToList(),
                Math.Max(0, budget.Merits - (used?.MeritsUsed ?? 0)),
                Math.Max(0, budget.Demerits - (used?.DemeritsUsed ?? 0)),
                BuildRoster(mindId));
        }

        RaiseNetworkEvent(
            new MeritStateEvent(
                standing,
                history,
                authority,
                _gate.WaivedJobs(),
                _exam.GetExamData(user),
                _audit.GetAuditData(session)),
            session);
    }

    /// <summary>
    /// Sends every player whose rows are loaded their record.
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
        _joinedAt[ev.Player.UserId] = _ticker.RoundDuration();

        if (_enabled)
        {
            InstallRecordProgram(ev.Mob);

            if (ev.JobId != null && TryGetRules(out var rules) && rules.ActionJobs.Contains(ev.JobId))
                _actions.AddAction(ev.Mob, OpenRecordAction);
        }

        SendState(ev.Player);

        if (!_enabled || _ticker.RunLevel != GameRunLevel.InRound)
            return;

        // The roster is part of an authority's state, so a late joiner would otherwise be missing from an
        // open window until it is reopened.
        foreach (var session in _player.Sessions)
        {
            if (session != ev.Player
                && _manager.IsLoaded(session.UserId)
                && session.GetMind() is { } mindId
                && TryGetAuthority(mindId, out _, out _, out _))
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

        _cartridgeLoader.InstallProgram((pda.Value, loader), RecordCartridge, deinstallable: false);
    }

    private void OnOpenRecordAction(MeritOpenRecordActionEvent args)
    {
        if (args.Handled || !_player.TryGetSessionByEntity(args.Performer, out var session))
            return;

        RaiseNetworkEvent(new MeritOpenWindowEvent(), session);
        args.Handled = true;
    }

    private void OnRoleAdded(RoleAddedEvent ev)
    {
        if (!HasCountedAntagRole(ev.MindId, ev.Mind) || AccountOf(ev.Mind) is not { } account)
            return;

        // Latched, because a removed antagonist role is forgotten.
        if (_antagThisRound.Add(account))
            FlagEntriesOf(account);
    }

    #endregion

    #region Administration

    /// <summary>
    /// Adds an administrative entry, filed at once. False when it could not be stored (no player row).
    /// </summary>
    public async Task<bool> AdminGrant(
        NetUserId user,
        ProtoId<DepartmentPrototype> department,
        int amount,
        string adminName,
        string? note)
    {
        var row = new MeritEntry
        {
            ReceiverUserId = user.UserId,
            GiverUserId = null,
            Department = department.Id,
            Amount = amount,
            Kind = (int) MeritEntryKind.AdminGrant,
            Status = (int) MeritEntryStatus.Filed,
            ReasonId = AdminGrantReason,
            Note = note == null ? null : Truncate(note.Trim(), MaxNoteLength),
            GiverName = Truncate(adminName, MaxNameLength),
            GiverJob = null,
            ReceiverName = _player.TryGetSessionById(user, out var named) ? Truncate(named.Name, MaxNameLength) : null,
            RoundId = _ticker.RoundId,
            IssuedAt = DateTime.UtcNow,
        };

        if (await _manager.AddEntry(row) == null)
            return false;

        _adminLog.Add(LogType.GraveShiftMerits,
            LogImpact.Medium,
            $"{adminName} granted {amount} standing in {department.Id} to {PlayerName(user)}: {row.Note ?? "no note"} (entry {row.Id})");

        await RecountAndPush();

        if (_player.TryGetSessionById(user, out var session))
            SendState(session);

        return true;
    }

    /// <summary>
    /// Voids an entry, or restores a voided one as filed. False when there is no such entry.
    /// </summary>
    public async Task<bool> AdminSetVoided(int entryId, bool voided, string adminName = "An administrator")
    {
        var status = voided ? MeritEntryStatus.Voided : MeritEntryStatus.Filed;

        var entry = await _manager.GetEntry(entryId);
        if (entry == null)
            return false;

        // The database first: the manager puts its cached rows back when the update fails, and the rows of
        // this round are only touched once it succeeded.
        if (!await _manager.SetStatus(entryId, status))
            return false;

        foreach (var row in _roundEntries)
        {
            if (row.Id == entryId)
                row.Status = (int) status;
        }

        var receiver = new NetUserId(entry.ReceiverUserId);

        _adminLog.Add(LogType.GraveShiftMerits,
            LogImpact.Medium,
            $"{adminName} {(voided ? "voided" : "restored")} service record entry {entryId} of {PlayerName(receiver)} ({entry.Amount} in {entry.Department}, {entry.ReasonId})");

        await RecountAndPush();

        if (_player.TryGetSessionById(receiver, out var session))
            SendState(session);

        if (entry.GiverUserId is { } giver && _player.TryGetSessionById(new NetUserId(giver), out var giverSession))
            SendState(giverSession);

        return true;
    }

    /// <summary>
    /// Recounts who qualifies for the gated jobs and tells everyone if a job opened or locked.
    /// </summary>
    public async Task RecountAndPush()
    {
        if (await _gate.Recount())
            SendStateToAll();
    }

    #endregion

    private sealed class GiverRound
    {
        public int MeritsUsed;
        public int DemeritsUsed;
        public readonly HashSet<NetUserId> Targets = new();
    }
}
