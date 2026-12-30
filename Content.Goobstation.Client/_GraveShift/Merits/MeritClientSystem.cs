// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Client._GraveShift.Lobby;
using Content.Client.Players.PlayTimeTracking;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Shared.GameTicking;
using Content.Shared.Roles;
using Content.Shared.StatusIcon;
using Robust.Client;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Goobstation.Client._GraveShift.Merits;

/// <summary>
/// Holds the player's own service record as the server last sent it, sends the player's requests, and
/// answers the job list's question whether a job is locked by standing points. For a rank holder it also
/// holds the one crew record they have open.
/// </summary>
public sealed partial class MeritClientSystem : EntitySystem
{
    [Dependency] private JobRequirementsManager _jobRequirements = default!;
    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    public static readonly ProtoId<JobIconPrototype> CentralCommandIcon = "JobIconNanotrasen";
    public static readonly ProtoId<JobIconPrototype> AdminIcon = "JobIconAdmin";
    public static readonly ProtoId<JobIconPrototype> UnknownIcon = "JobIconUnknown";

    private MeritRecordWindow? _window;

    /// <summary>
    /// The record as the server last sent it. Null until the first state arrives.
    /// </summary>
    public MeritStateEvent? State { get; private set; }

    /// <summary>
    /// Raised when <see cref="State"/> changed.
    /// </summary>
    public event Action? StateUpdated;

    /// <summary>
    /// Raised with the server's answer to a request to change someone's points.
    /// </summary>
    public event Action<bool, string>? ChangeResult;

    /// <summary>
    /// Raised with the server's answer to a request to overturn a decision.
    /// </summary>
    public event Action<bool, string>? OverturnResult;

    /// <summary>
    /// Raised with the id of an exam and the questions of the player's open attempt at it.
    /// </summary>
    public event Action<string, List<MeritExamQuestion>>? ExamQuestions;

    /// <summary>
    /// Raised with the outcome of a hand-in, or with the reason an exam request was refused.
    /// </summary>
    public event Action<MeritExamResultEvent>? ExamResult;

    /// <summary>
    /// The real time at which each failed exam may be tried again. An exam without a wait is not in it.
    /// </summary>
    private readonly Dictionary<string, TimeSpan> _examRetryAt = new();

    /// <summary>
    /// How long the client waits before it asks again after the server answered that it is busy. A little
    /// longer than the server's own interval between two requests.
    /// </summary>
    public static readonly TimeSpan ViewRetryDelay = TimeSpan.FromSeconds(0.6);

    /// <summary>
    /// Roster token of the crew member whose record is open or being fetched. Null when none is.
    /// </summary>
    public int? ViewToken { get; private set; }

    /// <summary>
    /// The record behind <see cref="ViewToken"/> as the server last sent it. Null while it is being fetched
    /// and when the server did not hand it out.
    /// </summary>
    public MeritViewData? Viewed { get; private set; }

    /// <summary>
    /// The server's last answer for <see cref="ViewToken"/>. Null while the first answer is awaited.
    /// </summary>
    public MeritViewStatus? ViewStatus { get; private set; }

    /// <summary>
    /// Raised when <see cref="ViewToken"/>, <see cref="Viewed"/> or <see cref="ViewStatus"/> changed.
    /// </summary>
    public event Action? ViewUpdated;

    /// <summary>
    /// Raised with the token and status of every answer to a record request as it arrives, also one that is
    /// then dropped or asked again. Nothing in the window listens; it is there to be watched.
    /// </summary>
    public event Action<int, MeritViewStatus>? ViewAnswered;

    /// <summary>
    /// Raised with the server's answer to a request to move a crew member to another job.
    /// </summary>
    public event Action<bool, string>? JobChangeResult;

    /// <summary>
    /// The PDA the player's requests as a rank holder name: the one the server says was issued to them.
    /// The server answers only while the player has that PDA open. Null for a rank without a PDA.
    /// </summary>
    public NetEntity? Ledger => State?.Authority?.Pda;

    /// <summary>
    /// The real time at which the open record is asked for again after a busy answer.
    /// </summary>
    private TimeSpan? _viewRetryAt;

    public override void Initialize()
    {
        base.Initialize();

        // The retry after a busy answer must not depend on prediction being switched on.
        UpdatesOutsidePrediction = true;

        SubscribeNetworkEvent<MeritStateEvent>(OnState);
        SubscribeNetworkEvent<MeritChangeResultEvent>(ev => ChangeResult?.Invoke(ev.Success, ev.Message));
        SubscribeNetworkEvent<MeritOverturnResultEvent>(ev => OverturnResult?.Invoke(ev.Success, ev.Message));
        SubscribeNetworkEvent<MeritOpenWindowEvent>(_ => ToggleWindow());
        SubscribeNetworkEvent<MeritViewStaleEvent>(OnViewStale);
        SubscribeNetworkEvent<MeritExamQuestionsEvent>(OnExamQuestions);
        SubscribeNetworkEvent<MeritExamResultEvent>(OnExamResult);
        SubscribeNetworkEvent<MeritViewResultEvent>(OnViewResult);
        SubscribeNetworkEvent<MeritJobChangeResultEvent>(ev => JobChangeResult?.Invoke(ev.Success, ev.Message));
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(_ => ClearView());
        SubscribeLocalEvent<MeritJobLockQueryEvent>(OnJobLockQuery);
        SubscribeLocalEvent<JobTabCountersEvent>(OnJobTabCounters);
        SubscribeLocalEvent<JobPointNoteEvent>(OnJobPointNote);

        Subs.CVar(_cfg, MeritCVars.Gate, _ => _jobRequirements.NotifyUpdated());
        Subs.CVar(_cfg, MeritCVars.Enabled, _ => _jobRequirements.NotifyUpdated());

        _client.RunLevelChanged += OnRunLevelChanged;

        if (_client.RunLevel == ClientRunLevel.InGame)
            RequestState();
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _client.RunLevelChanged -= OnRunLevelChanged;

        _window?.Close();
        _window = null;
        State = null;
        _examRetryAt.Clear();
        ViewToken = null;
        Viewed = null;
        ViewStatus = null;
        _viewRetryAt = null;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_viewRetryAt is not { } at || _timing.RealTime < at)
            return;

        _viewRetryAt = null;

        if (ViewToken is { } token && Connected)
            RaiseNetworkEvent(new MeritViewRequestEvent(token, Ledger));
    }

    private void OnRunLevelChanged(object? sender, RunLevelChangedEventArgs args)
    {
        if (args.NewLevel == ClientRunLevel.InGame)
        {
            RequestState();
            return;
        }

        ClearView();
    }

    private bool Connected => _client.RunLevel is ClientRunLevel.InGame or ClientRunLevel.Connected;

    /// <summary>
    /// Asks the server for the player's record.
    /// </summary>
    public void RequestState()
    {
        if (Connected)
            RaiseNetworkEvent(new MeritStateRequestEvent());
    }

    /// <summary>
    /// Asks the server to change the points of the crew member behind a roster token in one department by
    /// a signed amount. The answer arrives as <see cref="ChangeResult"/>.
    /// </summary>
    public void Change(int token, string department, int amount, string reason)
    {
        if (Connected)
            RaiseNetworkEvent(new MeritChangeRequestEvent(token, department, amount, reason, Ledger));
    }

    /// <summary>
    /// Asks the server to overturn the decision behind a handle. The answer arrives as
    /// <see cref="OverturnResult"/>.
    /// </summary>
    public void Overturn(int handle, string reason, bool investigated)
    {
        if (Connected)
            RaiseNetworkEvent(new MeritOverturnRequestEvent(handle, reason, investigated, Ledger));
    }

    /// <summary>
    /// Asks the server for the record of the crew member behind a roster token and makes it the open one.
    /// The answer arrives as <see cref="ViewUpdated"/>. Asking for the record that is already open fetches it
    /// again and leaves what is shown in place until the answer is there.
    /// </summary>
    public void ViewRecord(int token)
    {
        if (!Connected)
            return;

        var changed = ViewToken != token;
        if (changed)
        {
            ViewToken = token;
            Viewed = null;
            ViewStatus = null;
        }

        _viewRetryAt = null;
        RaiseNetworkEvent(new MeritViewRequestEvent(token, Ledger));

        if (changed)
            ViewUpdated?.Invoke();
    }

    /// <summary>
    /// Closes the open crew record and forgets it.
    /// </summary>
    public void ClearView()
    {
        _viewRetryAt = null;

        if (ViewToken == null && Viewed == null && ViewStatus == null)
            return;

        ViewToken = null;
        Viewed = null;
        ViewStatus = null;
        ViewUpdated?.Invoke();
    }

    /// <summary>
    /// Asks the server to move the crew member behind a roster token to another job in the service record
    /// for the rest of the round. The answer arrives as <see cref="JobChangeResult"/>.
    /// </summary>
    public void ChangeJob(int token, string job, string reason)
    {
        if (Connected)
            RaiseNetworkEvent(new MeritJobChangeRequestEvent(token, job, reason, Ledger));
    }

    /// <summary>
    /// The departments the player may pick a job from for a crew member: their own for a department head,
    /// else every department people can be moved to.
    /// </summary>
    public List<string> MoveDepartments()
    {
        var departments = new List<string>();
        if (State?.Authority is not { } authority || !ProtoMan.TryIndex(MeritMath.Rules, out var rules))
            return departments;

        foreach (var department in rules.Assignable)
        {
            if (authority.Rank != MeritRankKind.Head || authority.Department == department.Id)
                departments.Add(department.Id);
        }

        return departments;
    }

    /// <summary>
    /// The jobs of a department the player may give a crew member: every job offered there but the one
    /// the person holds already.
    /// </summary>
    public List<string> MoveJobs(MeritRosterEntry entry, string department)
    {
        var jobs = new List<string>();
        if (!ProtoMan.TryIndex(MeritMath.Rules, out var rules))
            return jobs;

        foreach (var job in MeritMath.JobsOffered(rules, ProtoMan, department))
        {
            if (job.Id != entry.JobId)
                jobs.Add(job.Id);
        }

        return jobs;
    }

    /// <summary>
    /// Whether the player may put a crew member back into the job they joined as although no department
    /// offers it: the ranks above the department heads may, and only the Captain and the station AI put
    /// anyone back into one of their own two jobs.
    /// </summary>
    public bool MayMoveBack(MeritRosterEntry entry)
    {
        return entry.MovedFrom is { } home
               && State?.Authority is { } authority
               && authority.Rank != MeritRankKind.Head
               && (authority.Rank == MeritRankKind.Top || !IsTopJob(home));
    }

    /// <summary>
    /// The roster entry behind a token in the state the server last sent, or null.
    /// </summary>
    public MeritRosterEntry? RosterEntry(int token)
    {
        if (State?.Authority is not { } authority)
            return null;

        foreach (var entry in authority.Roster)
        {
            if (entry.Token == token)
                return entry;
        }

        return null;
    }

    /// <summary>
    /// Whether a job comes with a rank of the service record (a department head, the Head of Personnel,
    /// the Captain, the station AI).
    /// </summary>
    public bool IsAuthorityJob(string jobId)
    {
        return ProtoMan.TryIndex(MeritMath.Rules, out var rules) && rules.IsRankJob(jobId);
    }

    /// <summary>
    /// Whether a job holds the highest rank (the Captain, the station AI): overturning its decision asks
    /// for the confirmation that the matter was investigated.
    /// </summary>
    public bool IsTopJob(string? jobId)
    {
        return jobId != null && ProtoMan.TryIndex(MeritMath.Rules, out var rules) && rules.Top.Contains(jobId);
    }

    /// <summary>
    /// Asks the server for the questions of an exam: a new attempt, or the open one again.
    /// </summary>
    public void StartExam(string exam)
    {
        if (Connected)
            RaiseNetworkEvent(new MeritExamStartRequestEvent(exam));
    }

    /// <summary>
    /// Hands in the open attempt at an exam. For each question the position (0 to 3) of the answer picked.
    /// </summary>
    public void SubmitExam(string exam, byte[] chosen)
    {
        if (Connected)
            RaiseNetworkEvent(new MeritExamSubmitEvent(exam, chosen));
    }

    /// <summary>
    /// The name of an exam, or its id when there is no such exam.
    /// </summary>
    public string ExamName(string exam)
    {
        return ProtoMan.TryIndex<MeritExamPrototype>(exam, out var proto) ? proto.DisplayName : exam;
    }

    /// <summary>
    /// The names of the jobs that ask for an exam.
    /// </summary>
    public List<string> ExamJobs(string exam)
    {
        return ProtoMan.TryIndex(MeritMath.Rules, out var rules)
            ? rules.Gates.Where(gate => gate.Exam?.Id == exam).Select(gate => JobName(gate.Job)).ToList()
            : new List<string>();
    }

    /// <summary>
    /// Which points the player still lacks before an exam is offered, for the closest job that needs it. Null
    /// when none are missing.
    /// </summary>
    public string? ExamPointsMissing(string exam)
    {
        if (State is not { } state
            || !ProtoMan.TryIndex(MeritMath.Rules, out var rules)
            || MeritMath.ClosestExamJob(rules.Gates, exam, state.Standing) is not { } gate)
            return null;

        var unmet = StandingMath.Unmet(gate.Points, state.Standing);
        if (unmet.Count == 0)
            return null;

        var needs = unmet.Select(entry => Loc.GetString("merits-exam-missing-need",
            ("department", DepartmentName(entry.Department)),
            ("have", entry.Have),
            ("need", entry.Need)));

        return Loc.GetString("merits-exam-missing",
            ("job", JobName(gate.Job)),
            ("needs", string.Join(", ", needs)));
    }

    /// <summary>
    /// Whole minutes left until a failed exam may be tried again, rounded up. 0 when there is no wait.
    /// </summary>
    public int ExamRetryMinutes(string exam)
    {
        if (!_examRetryAt.TryGetValue(exam, out var at))
            return 0;

        var left = at - _timing.RealTime;
        return left <= TimeSpan.Zero ? 0 : (int) Math.Ceiling(left.TotalMinutes);
    }

    /// <summary>
    /// Whether the service record window is open.
    /// </summary>
    public bool WindowOpen => _window is { IsOpen: true };

    /// <summary>
    /// Opens the service record window, or closes it when it is open.
    /// </summary>
    public void ToggleWindow()
    {
        if (_window is { IsOpen: true })
        {
            _window.Close();
            return;
        }

        // A new window each time: a closed one has let go of everything it held.
        _window = new MeritRecordWindow();
        _window.OpenCentered();
    }

    private void OnState(MeritStateEvent ev)
    {
        var locksChanged = LocksDiffer(State, ev);
        State = ev;
        _examRetryAt.Clear();
        foreach (var exam in ev.Exams)
        {
            if (exam.RetrySeconds > 0)
                _examRetryAt[exam.Exam] = _timing.RealTime + TimeSpan.FromSeconds(exam.RetrySeconds);
        }

        SyncView();
        StateUpdated?.Invoke();

        // The lobby rebuilds its whole job list on this, and the server sends a state for many reasons that
        // have nothing to do with which jobs are locked.
        if (locksChanged)
            _jobRequirements.NotifyUpdated();
    }

    /// <summary>
    /// Whether two states can lock different jobs: the points, the exams, or what the round decided.
    /// </summary>
    private static bool LocksDiffer(MeritStateEvent? before, MeritStateEvent after)
    {
        if (before == null)
            return true;

        return before.RoundDecided != after.RoundDecided
               || before.Loaded != after.Loaded
               || !before.Exams.Select(exam => (exam.Exam, exam.Required, exam.Passed))
                   .SequenceEqual(after.Exams.Select(exam => (exam.Exam, exam.Required, exam.Passed)))
               || !before.OpenJobs.SequenceEqual(after.OpenJobs)
               || before.Standing.Count != after.Standing.Count
               || before.Standing.Any(pair => !after.Standing.TryGetValue(pair.Key, out var value) || value != pair.Value);
    }

    /// <summary>
    /// Keeps the open crew record in step with a new state. The server pushes no record by itself: the
    /// client asks again, through the server's full check, when the roster says something changed.
    /// </summary>
    private void SyncView()
    {
        if (ViewToken is not { } token)
            return;

        // The person left the roster (moved out of reach, gone, round over) or the player holds no rank
        // any more: the record that was open is forgotten at once.
        if (RosterEntry(token) is not { } entry)
        {
            ClearView();
            return;
        }

        // A change of their points, the viewer's own or someone else's, or a move: fetch it again.
        if (Viewed is { } viewed && Differs(viewed, entry))
            ViewRecord(token);
    }

    private static bool Differs(MeritViewData viewed, MeritRosterEntry entry)
    {
        if (viewed.JobId != entry.JobId
            || viewed.PlusLeft != entry.PlusLeft
            || viewed.MinusLeft != entry.MinusLeft
            || viewed.MovedFrom != entry.MovedFrom
            || !viewed.Changeable.SequenceEqual(entry.Departments))
            return true;

        foreach (var (department, points) in entry.Points)
        {
            if (viewed.Standing.GetValueOrDefault(department) != points)
                return true;
        }

        return false;
    }

    private void OnViewStale(MeritViewStaleEvent ev)
    {
        if (ViewToken == ev.Token)
            ViewRecord(ev.Token);
    }

    private void OnViewResult(MeritViewResultEvent ev)
    {
        ViewAnswered?.Invoke(ev.Token, ev.Status);

        // An answer for a name that is no longer the picked one.
        if (ev.Token != ViewToken)
            return;

        if (ev.Status == MeritViewStatus.Busy)
        {
            // Asked too quickly. What is on screen stays, and the request is made again shortly.
            _viewRetryAt = _timing.RealTime + ViewRetryDelay;
            return;
        }

        if (ev is { Status: MeritViewStatus.Ok, Data: { } data })
        {
            Viewed = data;
            ViewStatus = MeritViewStatus.Ok;
        }
        else
        {
            Viewed = null;
            ViewStatus = ev.Status == MeritViewStatus.Ok ? MeritViewStatus.Unavailable : ev.Status;
        }

        ViewUpdated?.Invoke();
    }

    private void OnExamQuestions(MeritExamQuestionsEvent ev)
    {
        ExamQuestions?.Invoke(ev.Exam, ev.Questions);
    }

    private void OnExamResult(MeritExamResultEvent ev)
    {
        ExamResult?.Invoke(ev);
    }

    #region Pictures and short names

    /// <summary>
    /// The badge of a department, or null when the rules name none.
    /// </summary>
    public Texture? BadgeTexture(string department)
    {
        if (!ProtoMan.TryIndex(MeritMath.Rules, out var rules)
            || !rules.Badges.TryGetValue(department, out var state))
            return null;

        return _sprite.Frame0(new SpriteSpecifier.Rsi(rules.BadgeSprite, state));
    }

    /// <summary>
    /// The icon of a job, or the icon for an unknown job.
    /// </summary>
    public Texture JobIconTexture(string? jobId)
    {
        return jobId != null
               && ProtoMan.TryIndex<JobPrototype>(jobId, out var job)
               && ProtoMan.TryIndex(job.Icon, out var icon)
            ? _sprite.Frame0(icon.Icon)
            : IconTexture(UnknownIcon);
    }

    public Texture IconTexture(ProtoId<JobIconPrototype> id)
    {
        return _sprite.Frame0(ProtoMan.Index(id).Icon);
    }

    /// <summary>
    /// The short tag of a department, as the history and the lobby row show it.
    /// </summary>
    public string DepartmentTag(string id)
    {
        return Loc.TryGetString($"merits-tag-{id}", out var tag)
            ? tag
            : id[..Math.Min(3, id.Length)].ToUpperInvariant();
    }

    /// <summary>
    /// The colour of a department, white when it is unknown.
    /// </summary>
    public Color DepartmentColor(string id)
    {
        return ProtoMan.TryIndex<DepartmentPrototype>(id, out var department) ? department.Color : Color.White;
    }

    /// <summary>
    /// The tracked departments in the order they are shown.
    /// </summary>
    public List<string> DepartmentOrder()
    {
        return ProtoMan.TryIndex(MeritMath.Rules, out var rules)
            ? rules.Departments.Select(department => department.Id).ToList()
            : new List<string>();
    }

    #endregion

    #region Lobby

    /// <summary>
    /// Fills the row above the job list of the character editor with the player's standing points: one chip
    /// per department. The row is hidden while there is nothing to show.
    /// </summary>
    private void OnJobTabCounters(ref JobTabCountersEvent ev)
    {
        ev.Row.RemoveAllChildren();
        ev.Row.Visible = false;

        if (!_cfg.GetCVar(MeritCVars.Enabled) || State is not { Loaded: true } state)
            return;

        foreach (var department in DepartmentOrder())
        {
            ev.Row.AddChild(new StandingLobbyChip(this, department, state.Standing.GetValueOrDefault(department), state.Max));
        }

        ev.Row.Visible = ev.Row.ChildCount > 0;
    }

    /// <summary>
    /// The note under a point-gated job in the character editor: what it needs, what the player has, and
    /// what happens without that. The editor does not lock these jobs: whether one is on points is decided
    /// when a round starts, and the choice here is made for that.
    /// </summary>
    private void OnJobPointNote(ref JobPointNoteEvent ev)
    {
        if (!GateActive
            || State is not { Loaded: true } state
            || !ProtoMan.TryIndex(MeritMath.Rules, out var rules)
            || !MeritMath.TryGetGate(rules, ev.Job, out var gate))
            return;

        var needs = gate.Points.Select(pair => Loc.GetString("merits-lobby-note-need",
            ("department", DepartmentName(pair.Key)),
            ("need", pair.Value),
            ("have", state.Standing.GetValueOrDefault(pair.Key))));

        var note = Loc.GetString("merits-lobby-note", ("needs", string.Join(", ", needs)));
        if (NeedsExam(gate, state))
            note = $"{note} {Loc.GetString("merits-lobby-note-exam", ("exam", ExamName(gate.Exam!.Value)))}";

        ev.Note = note;
    }

    #endregion

    /// <summary>
    /// Whether the job lock is switched on at all.
    /// </summary>
    public bool GateActive => _cfg.GetCVar(MeritCVars.Enabled) && _cfg.GetCVar(MeritCVars.Gate);

    private void OnJobLockQuery(ref MeritJobLockQueryEvent ev)
    {
        // Nothing is locked until a round has decided which jobs are on points, and a job that too
        // few ready players qualified for is open to everyone for that round.
        // A state without the player's record carries zeroes that mean nothing: the server locks no job
        // for such a player, and neither does the lobby.
        if (!GateActive
            || State is not { RoundDecided: true, Loaded: true } state
            || !ProtoMan.TryIndex(MeritMath.Rules, out var rules)
            || !MeritMath.TryGetGate(rules, ev.Job, out var gate)
            || state.OpenJobs.Contains(ev.Job.Id))
            return;

        // One line per requirement that is not met, then the exam that is missing.
        var lines = new List<string>();

        foreach (var (department, have, need) in StandingMath.Unmet(gate.Points, state.Standing))
        {
            lines.Add(Loc.GetString("merits-lock-points",
                ("department", DepartmentName(department)),
                ("have", have),
                ("need", need)));
        }

        if (NeedsExam(gate, state))
        {
            // The lock reason is read as markup; the name is plain text.
            var name = FormattedMessage.EscapeText(ExamName(gate.Exam!.Value));
            lines.Add(Loc.GetString("merits-lock-exam", ("exam", name)));
        }

        if (lines.Count == 0)
            return;

        ev.Reason = FormattedMessage.FromMarkupPermissive(string.Join('\n', lines));
    }

    /// <summary>
    /// Whether a gate asks for an exam that the player has not passed.
    /// </summary>
    public static bool NeedsExam(MeritJobGate gate, MeritStateEvent state)
    {
        return gate.Exam is { } id
               && state.Exams.Any(exam => exam.Exam == id.Id && exam is { Required: true, Passed: false });
    }

    /// <summary>
    /// The localised name of a department, or the id when it is unknown.
    /// </summary>
    public string DepartmentName(string id)
    {
        return ProtoMan.TryIndex<DepartmentPrototype>(id, out var department)
            ? Loc.GetString(department.Name)
            : id;
    }

    /// <summary>
    /// The localised name of a job, or the id when it is unknown.
    /// </summary>
    public string JobName(string id)
    {
        return ProtoMan.TryIndex<JobPrototype>(id, out var job)
            ? job.LocalizedName
            : id;
    }
}
