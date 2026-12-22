// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Merits.Audit;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server.Administration.Logs;
using Content.Shared.Access.Components;
using Content.Shared.PDA;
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
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.Merits;

/// <summary>
/// The rules of the service record during a round: who may record an entry for whom and how many points,
/// who may open whose record, the department a crew member is assigned to, filing at round end, notices, and
/// the state sent to each player.
/// </summary>
/// <remarks>
/// "Account" always means the player who owns or first owned a mind. Authority comes from the job a mind
/// joined as, never from an ID card. The department an entry is stored under is the one the receiver is
/// assigned to (see MeritSystem.Reassignment.cs), else the department of the job they joined as.
/// Limits are per giver account, per receiver account, per round; nothing limits a pair across rounds except
/// the reciprocal rule. What replaces the removed limits is in MeritSystem.Watch.cs (admin alerts).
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
    [Dependency] private IGameTiming _timing = default!;

    public const string AdminGrantReason = "AdminGrant";
    public const int MaxNoteLength = 200;
    public const int RequiredNoteLength = 10;
    public const int HistoryLength = 50;

    /// <summary>
    /// The highest value either per-receiver limit is read as: the client builds one button per point.
    /// </summary>
    public const int MaxPerReceiverLimit = 10;
    private const int MaxNameLength = 64;

    public static readonly EntProtoId OpenRecordAction = "ActionMeritsOpenRecord";
    private static readonly EntProtoId RecordCartridge = "MeritRecordCartridge";

    // Round state, all cleared on round restart.
    // Points one giver account has recorded for one receiver account: what the two limits are checked against.
    private readonly Dictionary<(NetUserId Giver, NetUserId Receiver), (int Merits, int Demerits)> _pairRound = new();
    // Points per giver and per receiver, all receivers or givers together: statistics and alerts, never a limit.
    private readonly Dictionary<NetUserId, GivenRound> _givenThisRound = new();
    private readonly Dictionary<NetUserId, (int Merits, int Demerits)> _receivedThisRound = new();
    private readonly HashSet<NetUserId> _antagThisRound = new();
    private readonly Dictionary<NetUserId, TimeSpan> _joinedAt = new();
    private readonly Dictionary<EntityUid, TimeSpan> _mindJoinedAt = new();
    private readonly List<MeritEntry> _roundEntries = new();
    private readonly Dictionary<int, EntityUid> _tokenToMind = new();
    private readonly Dictionary<EntityUid, int> _mindToToken = new();
    // Never reset: a token of an earlier round then names nobody in a later one.
    private int _nextToken = 1;

    // Settings.
    private bool _enabled;
    private string _noteMode = "optional";
    private string _antagRule = "none";
    private int _minCrew;
    private int _minRoundMinutes;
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
        SubscribeNetworkEvent<MeritViewRequestEvent>(OnViewRequest);
        SubscribeNetworkEvent<MeritAssignRequestEvent>(OnAssignRequest);
        SubscribeLocalEvent<IdCardJobWrittenEvent>(OnIdJobWritten);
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
        // The limits are read when an entry is recorded; a change only has to reach the open windows.
        Subs.CVar(_cfg, MeritCVars.PerReceiverMerits, _ => SendStateToAll());
        Subs.CVar(_cfg, MeritCVars.PerReceiverDemerits, _ => SendStateToAll());
        Subs.CVar(_cfg, MeritCVars.ConsoleDemotes, _ => SendStateToAll());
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
    /// Most points of a kind one giver may record for one person in a round: the setting, read as 0 to
    /// <see cref="MaxPerReceiverLimit"/>.
    /// </summary>
    public int PerReceiverLimit(bool demerit)
    {
        var value = _cfg.GetCVar(demerit ? MeritCVars.PerReceiverDemerits : MeritCVars.PerReceiverMerits);
        return Math.Clamp(value, 0, MaxPerReceiverLimit);
    }

    /// <summary>
    /// Whether a mind may record entries, and for whom. Decided by the job the mind joined as, less a
    /// demotion at the ID card console.
    /// </summary>
    public bool TryGetAuthority(
        EntityUid mindId,
        out bool stationWide,
        out List<ProtoId<DepartmentPrototype>> departments)
    {
        // Question Q3 (switch: MeritCVars.ConsoleDemotes, default on): a head whose own spawn card was
        // rewritten to another job at the ID card console is no authority until it is written back.
        if (_demoted.Contains(mindId) && _cfg.GetCVar(MeritCVars.ConsoleDemotes))
        {
            stationWide = false;
            departments = new List<ProtoId<DepartmentPrototype>>();
            return false;
        }

        return TryGetJobAuthority(mindId, out stationWide, out departments);
    }

    /// <summary>
    /// Whether the job a mind joined as is an authority's job, whatever has happened since.
    /// </summary>
    private bool TryGetJobAuthority(
        EntityUid mindId,
        out bool stationWide,
        out List<ProtoId<DepartmentPrototype>> departments)
    {
        stationWide = false;
        departments = new List<ProtoId<DepartmentPrototype>>();

        if (!TryGetRules(out var rules)
            || !_jobs.MindTryGetJobId(mindId, out var jobId)
            || jobId is not { } job)
            return false;

        if (rules.StationWide.Contains(job))
        {
            stationWide = true;
            departments.AddRange(rules.Departments);
            return true;
        }

        if (rules.Heads.TryGetValue(job, out var headDepartments))
        {
            departments.AddRange(headDepartments);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Whether a mind is played, right now, by someone who may act as a giver: the player is in it, in a
    /// living body of their own, not visiting another one, not a ghost and not a cyborg. Recording, opening a
    /// record and assigning all ask this.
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
    /// Whether a mind can be given entries, and for which account and department they would be stored.
    /// The job the mind joined as must itself belong to a tracked department, so that the Captain, silicons,
    /// Central Command and the jobless cannot be assigned into receiving. The department returned is the
    /// current one: the assignment if there is one, else that of the job.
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
        department = _assigned.TryGetValue(mindId, out var assignment) ? assignment.Department : primary.ID;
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
    /// Connected players with a living body and a job, counted by the department they are in now: a crew
    /// member who was reassigned counts where they work.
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
                || !TryGetMeritDepartment(mindId, out var department, out _))
                continue;

            counts[department] = counts.GetValueOrDefault(department) + 1;
        }

        return counts;
    }

    /// <summary>
    /// The departments of every crew character an account has had this round, the one each joined in and the
    /// one each is assigned to. This is what keeps a dead engineer who becomes the inspector from auditing
    /// Engineering, or the department they were moved to.
    /// </summary>
    public HashSet<ProtoId<DepartmentPrototype>> DepartmentsOf(NetUserId account)
    {
        var departments = new HashSet<ProtoId<DepartmentPrototype>>();

        var query = EntityQueryEnumerator<MindComponent>();
        while (query.MoveNext(out var mindId, out var mind))
        {
            if (AccountOf(mind) != account || !TryGetMeritDepartment(mindId, out var department, out var home))
                continue;

            departments.Add(home);
            departments.Add(department);
        }

        return departments;
    }

    /// <summary>
    /// Who an audit verdict is recorded for: the head of the department, and nobody else (owner decision).
    /// The head is whoever joined with the job that the rules name as head of that department, long enough
    /// ago, dead or gone included, one mind per account, never the inspector. Empty when the department has
    /// no such head this round. More than one only when the head's job was held by several accounts.
    /// "Long enough ago" is measured for the head's own character, not for the account: a head who died and
    /// came back as someone else just before the verdict still receives it.
    /// </summary>
    public List<(NetUserId Account, EntityUid Mind)> AuditReceivers(
        ProtoId<DepartmentPrototype> department,
        NetUserId? inspector)
    {
        var receivers = new List<(NetUserId Account, EntityUid Mind)>();

        if (!TryGetRules(out var rules))
            return receivers;

        var seen = new HashSet<NetUserId>();
        var minAge = TimeSpan.FromMinutes(_minRoundMinutes);
        var now = _ticker.RoundDuration();

        var query = EntityQueryEnumerator<MindComponent>();
        while (query.MoveNext(out var mindId, out var mind))
        {
            if (AccountOf(mind) is not { } account
                || !_jobs.MindTryGetJobId(mindId, out var jobId)
                || jobId is not { } job
                || !rules.Heads.TryGetValue(job, out var headed)
                || !headed.Contains(department)
                || !PassesBodyRule(mindId, mind)
                || account == inspector
                || _mindJoinedAt.TryGetValue(mindId, out var joined) && now - joined < minAge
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
    /// The crew a giver may record entries for, and whose record they may open: every mind that joined with a
    /// crew job, with its true name and job. It keeps listing crew who died or left, so a name leaving the
    /// list never signals anything.
    /// </summary>
    public List<MeritRosterEntry> BuildRoster(EntityUid giverMind)
    {
        var roster = new List<MeritRosterEntry>();

        if (!TryComp<MindComponent>(giverMind, out var giver)
            || !TryGetAuthority(giverMind, out var stationWide, out var departments))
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

            var given = giverAccount is { } viewer ? _pairRound.GetValueOrDefault((viewer, account)) : default;

            roster.Add(new MeritRosterEntry(
                GetToken(mindId),
                CharacterName(mindId, mind),
                job,
                department.Id,
                MovedFromOf(mindId),
                given.Merits,
                given.Demerits));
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

        return departments.Contains(department) && !TryGetAuthority(receiverMind, out _, out _);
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

    private string CharacterName(EntityUid mindId, MindComponent mind)
    {
        if (!string.IsNullOrWhiteSpace(mind.CharacterName))
            return mind.CharacterName;

        return _jobs.MindTryGetJob(mindId, out var job) ? job.LocalizedName : Name(mindId);
    }

    #endregion

    #region Issuing

    /// <summary>
    /// Records an entry from one mind for another, if every rule allows it. The entry is one row worth
    /// <paramref name="count"/> points. It is stored in the background; <paramref name="message"/> is the
    /// localised answer for the giver either way.
    /// </summary>
    public bool TryIssue(
        EntityUid giverMind,
        EntityUid receiverMind,
        bool demerit,
        string reasonId,
        string? note,
        out string message,
        int count = 1)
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
        if (!IsFitGiver(giverMind, out var giver, out var giverAccount))
        {
            message = Loc.GetString("merits-issue-fail-giver");
            return false;
        }

        if (!TryGetAuthority(giverMind, out var stationWide, out var departments))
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

        // By the department the receiver is in now.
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

        // A department head waits before recording for someone who was just moved into their department.
        if (!stationWide && MovedInTooRecently(receiverMind, department, minAge))
        {
            message = Loc.GetString("merits-issue-fail-moved");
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

        // The limit: per giver account, per receiver account, per round. These two answers carry numbers
        // about the pair, so they come after the scope check above.
        var limit = PerReceiverLimit(demerit);
        if (count < 1 || count > limit)
        {
            message = Loc.GetString("merits-issue-fail-amount", ("limit", limit));
            return false;
        }

        var pair = _pairRound.GetValueOrDefault((giverAccount, receiverAccount));
        var given = demerit ? pair.Demerits : pair.Merits;
        if (given + count > limit)
        {
            message = Loc.GetString("merits-issue-fail-limit",
                ("given", given),
                ("limit", limit),
                ("left", Math.Max(0, limit - given)));
            return false;
        }

        // Question Q2 (switch: MeritCVars.HardFloor, default off: display only): with it on, a demerit that
        // would take the receiver's sum in this department below the floor is refused.
        if (demerit && _cfg.GetCVar(MeritCVars.HardFloor) && WouldBreakFloor(receiverAccount, department, count))
        {
            message = Loc.GetString("merits-issue-fail-floor", ("department", DepartmentName(department)));
            return false;
        }

        var now = DateTime.UtcNow;
        if (!demerit && ReceivedMeritFrom(giverAccount, receiverAccount, now))
        {
            message = Loc.GetString("merits-issue-fail-reciprocal");
            return false;
        }

        // Everything passed: reserve, then store in the background.
        _jobs.MindTryGetJobId(giverMind, out var giverJob);
        Reserve(giverAccount, receiverAccount, demerit, count, giverJob?.Id);

        var row = new MeritEntry
        {
            ReceiverUserId = receiverAccount.UserId,
            GiverUserId = giverAccount.UserId,
            Department = department.Id,
            Amount = demerit ? -count : count,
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

        _ = FinishIssue(row, giverAccount, receiverAccount, demerit, count);

        message = Loc.GetString("merits-issue-ok",
            ("given", given + count),
            ("limit", limit),
            ("kind", Loc.GetString(demerit ? "merits-word-demerits" : "merits-word-merits")));
        return true;
    }

    /// <summary>
    /// Counts the points of an accepted entry: for the pair (the limit), and for the giver and the receiver
    /// (statistics and alerts).
    /// </summary>
    private void Reserve(NetUserId giver, NetUserId receiver, bool demerit, int count, string? giverJob)
    {
        var pair = _pairRound.GetValueOrDefault((giver, receiver));
        _pairRound[(giver, receiver)] = demerit ? (pair.Merits, pair.Demerits + count) : (pair.Merits + count, pair.Demerits);

        var by = _givenThisRound.GetOrNew(giver);
        if (demerit)
            by.Demerits += count;
        else
            by.Merits += count;

        by.Receivers.Add(receiver);
        by.Job = giverJob ?? by.Job;

        var got = _receivedThisRound.GetValueOrDefault(receiver);
        _receivedThisRound[receiver] = demerit ? (got.Merits, got.Demerits + count) : (got.Merits + count, got.Demerits);
    }

    /// <summary>
    /// Whether <paramref name="count"/> more demerit points would take a connected receiver's sum in a
    /// department (filed and pending, not lapsed) below the floor. False for a receiver who is not connected:
    /// their rows are not in memory.
    /// </summary>
    private bool WouldBreakFloor(NetUserId receiver, ProtoId<DepartmentPrototype> department, int count)
    {
        if (!_manager.TryGetRows(receiver, out var rows))
            return false;

        var now = DateTime.UtcNow;
        var sum = 0;
        foreach (var row in rows)
        {
            if (row.Department != department.Id
                || !MeritMath.CountsForStanding((MeritEntryKind) row.Kind)
                || row.Status is (int) MeritEntryStatus.Voided or (int) MeritEntryStatus.Struck
                || MeritMath.HasLapsed(row.Amount, row.IssuedAt, now, _demeritLapseDays))
                continue;

            sum += row.Amount;
        }

        return sum - count < _cfg.GetCVar(MeritCVars.StandingFloor);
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
    /// Records an entry that no crew member issued (an audit verdict). It stays outside every counter: no
    /// per-receiver limit is read or written, and it never counts towards an alert. The receiver is told with
    /// <paramref name="noticeKey"/>, which is formatted with the giver's name and the department.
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

            Tell(session, notice);
            SendState(session);
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"Could not record a service record entry: {e}");
            return false;
        }
    }

    private async Task FinishIssue(MeritEntry row, NetUserId giver, NetUserId receiver, bool demerit, int count)
    {
        var roundId = row.RoundId;

        if (!await StoreEntry(row))
        {
            // Not stored (the receiver has no player row): give the points back and tell the giver.
            if (roundId == _ticker.RoundId)
                ReleaseReservation(giver, receiver, demerit, count);

            if (_player.TryGetSessionById(giver, out var giverSession))
            {
                RaiseNetworkEvent(new MeritIssueResultEvent(false, Loc.GetString("merits-issue-fail-storage")), giverSession);
                SendState(giverSession);
            }

            return;
        }

        var sameRound = roundId == _ticker.RoundId;
        var pair = sameRound ? _pairRound.GetValueOrDefault((giver, receiver)) : default;
        var windowDays = Math.Max(_cfg.GetCVar(MeritCVars.WatchWindowDays), 0);
        var kind = demerit ? "demerit" : "merit";

        AdminLog(LogImpact.Low,
            $"{PlayerName(giver)} ({row.GiverName}, {row.GiverJob}) issued {count} {kind}{(count == 1 ? string.Empty : "s")} to {PlayerName(receiver)} ({row.ReceiverName}) in {row.Department}: {row.ReasonId} / {row.Note ?? "no note"} (entry {row.Id}; pair this round: {(demerit ? pair.Demerits : pair.Merits)} of {PerReceiverLimit(demerit)}; pair in {windowDays} days: {PairWindowPoints(giver, receiver, demerit, windowDays)})");

        if (sameRound)
            CheckIssueAlerts(giver, receiver, demerit, windowDays);

        if (_player.TryGetSessionById(receiver, out var receiverSession))
        {
            Tell(receiverSession, BuildNotice(row, demerit));
            SendState(receiverSession);
        }

        if (_player.TryGetSessionById(giver, out var session))
            SendState(session);
    }

    /// <summary>
    /// Gives back the points of an entry that could not be stored. Nothing else gives points back: an entry
    /// an admin voids later still uses its points for that round.
    /// </summary>
    private void ReleaseReservation(NetUserId giver, NetUserId receiver, bool demerit, int count)
    {
        if (_pairRound.TryGetValue((giver, receiver), out var pair))
        {
            _pairRound[(giver, receiver)] = demerit
                ? (pair.Merits, Math.Max(0, pair.Demerits - count))
                : (Math.Max(0, pair.Merits - count), pair.Demerits);
        }

        if (_givenThisRound.TryGetValue(giver, out var by))
        {
            if (demerit)
                by.Demerits = Math.Max(0, by.Demerits - count);
            else
                by.Merits = Math.Max(0, by.Merits - count);

            // Nothing is left for this person: they do not count among the people this giver recorded for.
            if (_pairRound.GetValueOrDefault((giver, receiver)) is { Merits: 0, Demerits: 0 })
                by.Receivers.Remove(receiver);
        }

        if (_receivedThisRound.TryGetValue(receiver, out var got))
        {
            _receivedThisRound[receiver] = demerit
                ? (got.Merits, Math.Max(0, got.Demerits - count))
                : (Math.Max(0, got.Merits - count), got.Demerits);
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
            ("count", Math.Abs(row.Amount)),
            ("department", DepartmentName(row.Department)),
            ("reason", Loc.GetString($"merits-reason-{row.ReasonId}")));

        if (row.Note != null)
            text += " " + Loc.GetString("merits-notice-note", ("note", row.Note));

        return text;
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

    /// <summary>
    /// Whether the receiver gave the giver a merit recently (trading merits). A row counts whatever it is
    /// worth. This is the only rule left that looks past the running round.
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

        // Counted like merits_stats: ordinary entries only. Audit verdicts are filed too and named apart.
        var filed = open.Where(row => !struck.Contains(row.Id)).ToList();
        var awards = filed.Where(row => row.Kind == (int) MeritEntryKind.Award).ToList();
        AdminLog(LogImpact.Low,
            $"Service record of round {roundId} settled: {awards.Count} entries filed (+{awards.Where(row => row.Amount > 0).Sum(row => row.Amount)} merit points, -{awards.Where(row => row.Amount < 0).Sum(row => -row.Amount)} demerit points, {awards.Where(row => row.GiverUserId != null).Select(row => row.GiverUserId).Distinct().Count()} givers, {_movesThisRound} moves), {filed.Count - awards.Count} other entries filed (audit verdicts), {struck.Count} struck");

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
                ("amount", row.Amount),
                ("job", FormattedMessage.EscapeText(job))));
        }
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        // Does nothing when the round end already filed everything.
        Settle();

        _pairRound.Clear();
        _givenThisRound.Clear();
        _receivedThisRound.Clear();
        ClearWatch();
        ClearViewing();
        ClearReassignment();
        _antagThisRound.Clear();
        _joinedAt.Clear();
        _mindJoinedAt.Clear();
        _roundEntries.Clear();
        _tokenToMind.Clear();
        _mindToToken.Clear();

        // The counters and the roster of the old round are gone.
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
            success = TryIssue(giverMind, receiverMind, ev.Demerit, ev.ReasonId, ev.Note, out message, ev.Count);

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

        var authority = GetAuthorityData(session);
        string? ownDepartment = null;
        string? movedFrom = null;

        // Where the player's own entries go now.
        if (_ticker.RunLevel == GameRunLevel.InRound
            && session.GetMind() is { } ownMind
            && TryGetReceiver(ownMind, out _, out var current))
        {
            ownDepartment = current.Id;
            movedFrom = MovedFromOf(ownMind);
        }

        RaiseNetworkEvent(
            new MeritStateEvent(
                standing,
                history,
                authority,
                _gate.WaivedJobs(),
                _exam.GetExamData(user),
                _audit.GetAuditData(session),
                ownDepartment,
                movedFrom),
            session);
    }

    /// <summary>
    /// What a player may do as an authority in the running round: the part of their state that says so.
    /// Null for everyone who is not an authority, and for everyone outside a running round.
    /// </summary>
    public MeritAuthorityData? GetAuthorityData(ICommonSession session)
    {
        if (!_enabled
            || _ticker.RunLevel != GameRunLevel.InRound
            || session.GetMind() is not { } mindId
            || !TryGetAuthority(mindId, out var stationWide, out var departments))
            return null;

        return new MeritAuthorityData(
            stationWide,
            departments.Select(d => d.Id).ToList(),
            PerReceiverLimit(false),
            PerReceiverLimit(true),
            CanAssign(session, mindId),
            BuildRoster(mindId));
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

        // An audit asks when the head's own character joined, which a later spawn of the account must not move.
        if (ev.Player.GetMind() is { } spawnedMind)
        {
            _mindJoinedAt[spawnedMind] = _ticker.RoundDuration();
            RememberSpawnCard(ev.Mob, spawnedMind);
        }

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
        RefreshAuthorities(ev.Player);
    }

    /// <summary>
    /// Sends every connected authority their state again, because their roster changed.
    /// </summary>
    private void RefreshAuthorities(ICommonSession? except = null)
    {
        foreach (var session in _player.Sessions)
        {
            if (session != except
                && _manager.IsLoaded(session.UserId)
                && session.GetMind() is { } mindId
                && TryGetAuthority(mindId, out _, out _))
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

        AdminLog(LogImpact.Medium,
            $"{adminName} granted {amount} standing in {department.Id} to {PlayerName(user)}: {row.Note ?? "no note"} (entry {row.Id})");

        await RecountAndPush();

        if (_player.TryGetSessionById(user, out var session))
            SendState(session);

        return true;
    }

    /// <summary>
    /// Voids an entry, or restores a voided one. A restored entry is filed, except an entry of the running
    /// round that is not settled yet: that one is open again and is filed (or struck) with the rest at round
    /// end, so nothing counts before the round is over. False when there is no such entry.
    /// </summary>
    public async Task<bool> AdminSetVoided(int entryId, bool voided, string adminName = "An administrator")
    {
        var status = voided ? MeritEntryStatus.Voided : MeritEntryStatus.Filed;

        var entry = await _manager.GetEntry(entryId);
        if (entry == null)
            return false;

        // Only rows that crew or an audit recorded this round are in _roundEntries; an administrative grant
        // is filed at once and stays filed.
        if (!voided
            && entry.RoundId == _ticker.RoundId
            && SettledRound != entry.RoundId
            && _roundEntries.FirstOrDefault(row => row.Id == entryId) is { } open)
        {
            status = RuleStrikes(open) ? MeritEntryStatus.Flagged : MeritEntryStatus.Pending;
        }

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

        AdminLog(LogImpact.Medium,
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

    /// <summary>
    /// What one giver account has recorded this round, for statistics and alerts.
    /// </summary>
    private sealed class GivenRound
    {
        public int Merits;
        public int Demerits;
        public string? Job;
        public readonly HashSet<NetUserId> Receivers = new();
    }
}
