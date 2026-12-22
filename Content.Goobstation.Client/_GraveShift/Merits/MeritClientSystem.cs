// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Players.PlayTimeTracking;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Shared.Roles;
using Robust.Client;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Goobstation.Client._GraveShift.Merits;

/// <summary>
/// Holds the player's own service record as the server last sent it, sends the player's requests, and
/// answers the job list's question whether a job is locked by standing.
/// </summary>
public sealed partial class MeritClientSystem : EntitySystem
{
    [Dependency] private JobRequirementsManager _jobRequirements = default!;
    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;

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
    /// Raised with the server's answer to a request to record an entry.
    /// </summary>
    public event Action<bool, string>? IssueResult;

    /// <summary>
    /// Raised with the questions of the player's open command exam attempt.
    /// </summary>
    public event Action<List<MeritExamQuestion>>? ExamQuestions;

    /// <summary>
    /// Raised with the outcome of a hand-in, or with the reason an exam request was refused.
    /// </summary>
    public event Action<MeritExamResultEvent>? ExamResult;

    /// <summary>
    /// The real time at which a failed exam may be tried again. Null when there is no wait.
    /// </summary>
    public TimeSpan? ExamRetryAt { get; private set; }

    /// <summary>
    /// The real time from which an inspector may commend or reprimand. Null when the player conducts no
    /// audit or there is no wait.
    /// </summary>
    public TimeSpan? AuditVerdictAt { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<MeritStateEvent>(OnState);
        SubscribeNetworkEvent<MeritIssueResultEvent>(OnIssueResult);
        SubscribeNetworkEvent<MeritOpenWindowEvent>(OnOpenWindow);
        SubscribeNetworkEvent<MeritExamQuestionsEvent>(OnExamQuestions);
        SubscribeNetworkEvent<MeritExamResultEvent>(OnExamResult);
        SubscribeLocalEvent<MeritJobLockQueryEvent>(OnJobLockQuery);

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
        ExamRetryAt = null;
        AuditVerdictAt = null;
    }

    private void OnRunLevelChanged(object? sender, RunLevelChangedEventArgs args)
    {
        if (args.NewLevel == ClientRunLevel.InGame)
            RequestState();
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
    /// Asks the server to record an entry for the crew member behind a roster token.
    /// </summary>
    public void Issue(int token, bool demerit, string reasonId, string? note)
    {
        if (Connected)
            RaiseNetworkEvent(new MeritIssueRequestEvent(token, demerit, reasonId, note));
    }

    /// <summary>
    /// Asks the server for the questions of the command exam: a new attempt, or the open one again.
    /// </summary>
    public void StartExam()
    {
        if (Connected)
            RaiseNetworkEvent(new MeritExamStartRequestEvent());
    }

    /// <summary>
    /// Hands in the open attempt. For each question the position (0 to 3) of the answer picked.
    /// </summary>
    public void SubmitExam(byte[] chosen)
    {
        if (Connected)
            RaiseNetworkEvent(new MeritExamSubmitEvent(chosen));
    }

    /// <summary>
    /// Sends the verdict of the audit the player is conducting. The answer arrives as <see cref="IssueResult"/>.
    /// </summary>
    public void AuditVerdict(MeritAuditVerdict verdict)
    {
        if (Connected)
            RaiseNetworkEvent(new MeritAuditVerdictRequestEvent(verdict));
    }

    /// <summary>
    /// Whole minutes left until an inspector may commend or reprimand, rounded up. 0 when there is no wait.
    /// </summary>
    public int AuditWaitMinutes()
    {
        if (AuditVerdictAt is not { } at)
            return 0;

        var left = at - _timing.RealTime;
        return left <= TimeSpan.Zero ? 0 : (int) Math.Ceiling(left.TotalMinutes);
    }

    /// <summary>
    /// Whole minutes left until a failed exam may be tried again, rounded up. 0 when there is no wait.
    /// </summary>
    public int ExamRetryMinutes()
    {
        if (ExamRetryAt is not { } at)
            return 0;

        var left = at - _timing.RealTime;
        return left <= TimeSpan.Zero ? 0 : (int) Math.Ceiling(left.TotalMinutes);
    }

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

        _window ??= new MeritRecordWindow();
        _window.OpenCentered();
    }

    private void OnState(MeritStateEvent ev)
    {
        State = ev;
        ExamRetryAt = ev.Exam.RetrySeconds > 0
            ? _timing.RealTime + TimeSpan.FromSeconds(ev.Exam.RetrySeconds)
            : null;
        AuditVerdictAt = ev.Audit is { SecondsUntilVerdict: > 0 } audit
            ? _timing.RealTime + TimeSpan.FromSeconds(audit.SecondsUntilVerdict)
            : null;
        StateUpdated?.Invoke();
        _jobRequirements.NotifyUpdated();
    }

    private void OnIssueResult(MeritIssueResultEvent ev)
    {
        IssueResult?.Invoke(ev.Success, ev.Message);
    }

    private void OnExamQuestions(MeritExamQuestionsEvent ev)
    {
        ExamQuestions?.Invoke(ev.Questions);
    }

    private void OnExamResult(MeritExamResultEvent ev)
    {
        ExamResult?.Invoke(ev);
    }

    private void OnOpenWindow(MeritOpenWindowEvent ev)
    {
        ToggleWindow();
    }

    /// <summary>
    /// Whether the job lock is switched on at all.
    /// </summary>
    public bool GateActive => _cfg.GetCVar(MeritCVars.Enabled) && _cfg.GetCVar(MeritCVars.Gate);

    private void OnJobLockQuery(ref MeritJobLockQueryEvent ev)
    {
        if (!GateActive
            || State is not { } state
            || !ProtoMan.TryIndex(MeritMath.Rules, out var rules)
            || !MeritMath.TryGetGate(rules, ev.Job, out var gate)
            || state.WaivedGates.Contains(ev.Job.Id))
            return;

        // Up to two lines: the standing that is missing, and the exam that is missing.
        var lines = new List<string>();

        if (!MeritMath.MeetsGate(gate, state.Standing, out var have))
        {
            lines.Add(gate.Department is { } department
                ? Loc.GetString("merits-lock-department",
                    ("need", gate.Standing),
                    ("have", have),
                    ("department", DepartmentName(department)))
                : Loc.GetString("merits-lock-total", ("need", gate.Standing), ("have", have)));
        }

        if (NeedsExam(gate, state))
            lines.Add(Loc.GetString("merits-lock-exam"));

        if (lines.Count == 0)
            return;

        ev.Reason = FormattedMessage.FromMarkupPermissive(string.Join('\n', lines));
    }

    /// <summary>
    /// Whether a gate asks for the command exam and the player has not passed it.
    /// </summary>
    public static bool NeedsExam(MeritJobGate gate, MeritStateEvent state)
    {
        return gate.Exam && state.Exam is { Required: true, Passed: false };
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
