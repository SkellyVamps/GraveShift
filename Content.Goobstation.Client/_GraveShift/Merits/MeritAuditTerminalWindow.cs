// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Shared.Roles;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Goobstation.Client._GraveShift.Merits;

/// <summary>
/// The window of the audit terminal. It shows what the server last told this player, counts the waits down,
/// and for anyone but the auditor holds one line.
/// </summary>
public sealed partial class MeritAuditTerminalWindow : DefaultWindow
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    public readonly Label LockedLabel;
    public readonly BoxContainer Body;
    public readonly Label OpenLabel;
    public readonly Label WaitLabel;
    public readonly Label LeftLabel;
    public readonly Button StartButton;
    public readonly BoxContainer ReportBox;
    public readonly OptionButton OutcomeButton;
    public readonly TextEdit ReportEdit;
    public readonly Button SendButton;
    public readonly BoxContainer PendingBox;
    public readonly RichTextLabel MessageLabel;

    public event Action? StartPressed;
    public event Action<MeritAuditOutcome, string>? ReportPressed;

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(0.25);

    private MeritAuditStatusMessage? _status;
    private TimeSpan _nextRefresh;

    public MeritAuditTerminalWindow()
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("merits-audit-terminal-title");
        MinSize = new Vector2(420, 440);
        SetSize = new Vector2(460, 520);

        var root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(6) };
        Contents.AddChild(root);

        LockedLabel = new Label { Text = Loc.GetString("merits-audit-terminal-locked"), Visible = false };
        root.AddChild(LockedLabel);

        Body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            VerticalExpand = true,
            SeparationOverride = 4,
            Visible = false,
        };
        root.AddChild(Body);

        OpenLabel = new Label();
        WaitLabel = new Label();
        LeftLabel = new Label();
        StartButton = new Button { Text = Loc.GetString("merits-audit-terminal-start") };
        StartButton.OnPressed += _ => StartPressed?.Invoke();
        Body.AddChild(OpenLabel);
        Body.AddChild(LeftLabel);
        Body.AddChild(StartButton);

        ReportBox = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            VerticalExpand = true,
            SeparationOverride = 4,
        };
        Body.AddChild(ReportBox);

        OutcomeButton = new OptionButton();
        foreach (var outcome in Enum.GetValues<MeritAuditOutcome>())
        {
            OutcomeButton.AddItem(Loc.GetString($"merits-audit-outcome-{outcome.ToString().ToLowerInvariant()}"), (int) outcome);
        }

        OutcomeButton.OnItemSelected += args => OutcomeButton.SelectId(args.Id);
        ReportBox.AddChild(OutcomeButton);
        ReportBox.AddChild(new Label
        {
            Text = Loc.GetString("merits-audit-terminal-hint",
                ("min", MeritAuditText.MinLength),
                ("max", MeritAuditText.MaxLength)),
        });

        ReportEdit = new TextEdit { VerticalExpand = true, MinHeight = 120 };
        ReportEdit.OnTextChanged += _ => UpdateTimes();
        ReportBox.AddChild(ReportEdit);

        ReportBox.AddChild(WaitLabel);
        SendButton = new Button { Text = Loc.GetString("merits-audit-terminal-send") };
        SendButton.OnPressed += _ => Send();
        ReportBox.AddChild(SendButton);

        PendingBox = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        Body.AddChild(PendingBox);

        MessageLabel = new RichTextLabel { Visible = false };
        root.AddChild(MessageLabel);
    }

    private string Report => Rope.Collapse(ReportEdit.TextRope).Trim();

    private void Send()
    {
        // Disabled until the server answers, so that one press sends one report.
        SendButton.Disabled = true;
        ReportPressed?.Invoke((MeritAuditOutcome) OutcomeButton.SelectedId, Report);
    }

    public void Show(MeritAuditStatusMessage status)
    {
        var filed = _status?.Department != null && status.Department == null;
        _status = status;

        LockedLabel.Visible = !status.Authorised;
        Body.Visible = status.Authorised;
        MessageLabel.SetMessage(status.Message);
        MessageLabel.Visible = !string.IsNullOrEmpty(status.Message);

        if (filed)
            ReportEdit.TextRope = Rope.Leaf.Empty;

        OpenLabel.Text = status.Department is { } open
            ? Loc.GetString("merits-audit-terminal-open", ("department", DepartmentName(open)))
            : Loc.GetString("merits-audit-terminal-none");
        LeftLabel.Text = Loc.GetString("merits-audit-terminal-left", ("left", status.AuditsLeft));
        StartButton.Disabled = status.Department != null || status.AuditsLeft <= 0;
        ReportBox.Visible = status.Department != null;
        UpdateTimes();
    }

    protected override void FrameUpdate(Robust.Shared.Timing.FrameEventArgs args)
    {
        base.FrameUpdate(args);

        // The countdowns show whole seconds; rebuilding the report text every frame is not needed.
        if (_timing.RealTime < _nextRefresh)
            return;

        _nextRefresh = _timing.RealTime + RefreshInterval;
        UpdateTimes();
    }

    /// <summary>
    /// The countdowns, and whether the report can be sent.
    /// </summary>
    private void UpdateTimes()
    {
        if (_status is not { Authorised: true } status)
            return;

        var wait = status.ReportFrom - _timing.CurTime;
        var early = status.Department != null && wait > TimeSpan.Zero;
        WaitLabel.Visible = early;
        WaitLabel.Text = early ? Loc.GetString("merits-audit-terminal-wait", ("time", Clock(wait))) : string.Empty;
        SendButton.Disabled = early || Report.Length is < MeritAuditText.MinLength or > MeritAuditText.MaxLength;

        while (PendingBox.ChildCount > status.Pending.Count)
        {
            PendingBox.RemoveChild(PendingBox.GetChild(PendingBox.ChildCount - 1));
        }

        while (PendingBox.ChildCount < status.Pending.Count)
        {
            PendingBox.AddChild(new Label());
        }

        for (var i = 0; i < status.Pending.Count; i++)
        {
            var pending = status.Pending[i];
            ((Label) PendingBox.GetChild(i)).Text = Loc.GetString("merits-audit-terminal-pending",
                ("department", DepartmentName(pending.Department)),
                ("time", Clock(pending.VerdictAt - _timing.CurTime)));
        }
    }

    private static string Clock(TimeSpan time)
    {
        return (time > TimeSpan.Zero ? time : TimeSpan.Zero).ToString(@"m\:ss");
    }

    private string DepartmentName(string id)
    {
        return _prototypes.TryIndex<DepartmentPrototype>(id, out var department)
            ? Loc.GetString(department.Name)
            : id;
    }
}
