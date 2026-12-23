// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Client.PDA;
using Content.Goobstation.Shared._GraveShift.Merits;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Client._GraveShift.Merits;

/// <summary>
/// The crew ledger, the program of the rank holders. Its first screen lists the crew under department
/// headings; the "profile" link of a row opens that person's profile, with the header block, a "change" link
/// for each counter the viewer may change, and their history; over the profile the forms that change points,
/// overturn a decision and change a job are drawn. The viewer's own row opens their own service record.
/// </summary>
/// <remarks>
/// A rank holder's crew ledger answers on the PDA that was issued to them and nowhere else: on any other PDA
/// this control shows one line. A rank without a PDA (the station AI) has it in the service record window.
/// The right-click option on a person opens it in a small window, on that person's profile alone.
/// </remarks>
public sealed class StandingLedgerControl : BoxContainer
{
    /// <summary>
    /// What the "back to the job they joined as" entry of the department button carries in place of a
    /// department id.
    /// </summary>
    public const string MoveBack = "";

    public enum Screen : byte
    {
        List,
        Profile,
        Own,
    }

    public enum Dialog : byte
    {
        None,
        Change,
        Overturn,
        Job,
    }

    /// <summary>
    /// The PDA this control is the crew ledger of. Null in a window.
    /// </summary>
    private readonly NetEntity? _ledger;

    /// <summary>
    /// The roster token of the one person a small window of the right-click option is about. Null otherwise.
    /// </summary>
    private readonly int? _field;

    private readonly IEntitySystemManager _systems;
    private readonly IEntityManager _entities;
    private readonly IPrototypeManager _prototypes;

    private MeritClientSystem? _merits;

    /// <summary>
    /// The PDA window whose frame was recoloured, and the colour it had.
    /// </summary>
    private PdaWindow? _frame;
    private string? _frameBefore;

    private int? _selectedToken;
    private string? _changeDepartment;
    private int _amount;
    private int? _overturn;

    /// <summary>
    /// Whether the change form of a small window has been opened by itself once.
    /// </summary>
    private bool _fieldOpened;

    /// <summary>
    /// What the entries of the job form were built for, so that a choice survives a new state.
    /// </summary>
    private (int Token, string JobId, string? MovedFrom, string Short)? _moveBuiltFor;

    public Screen Current { get; private set; } = Screen.List;
    public Dialog Open { get; private set; } = Dialog.None;

    // A crew ledger that does not answer to whoever is looking.
    public readonly Label LockedLabel;
    public readonly BoxContainer Body;

    // The list.
    public readonly BoxContainer ListScreen;
    public readonly BoxContainer ListContainer;
    public readonly Label RosterEmptyLabel;
    public readonly RichTextLabel LimitLabel;
    public readonly Label OverturnsLabel;
    public readonly Label MovesLabel;
    public readonly List<StandingLedgerRow> Rows = new();

    /// <summary>
    /// The departments that have a heading on the list, in their order.
    /// </summary>
    public readonly List<string> Headings = new();

    // The profile.
    public readonly Control ProfileScreen;
    public readonly Button BackButton;
    public readonly Button JobButton;
    public readonly Label ViewStatusLabel;
    public readonly BoxContainer ViewContent;
    public readonly StandingHeader Header;
    public readonly Label ViewExamLabel;
    public readonly RichTextLabel ViewPartialLabel;
    public readonly GridContainer ViewTiles;
    public readonly BoxContainer ViewHistoryContainer;
    public readonly RichTextLabel ResultLabel;

    // The forms, drawn over the dimmed profile.
    public readonly PanelContainer Overlay;

    public readonly BoxContainer ChangeBox;
    public readonly Label ChangeNameLabel;
    public readonly Label ChangeCurrentLabel;
    public readonly Button MinusButton;
    public readonly Label AmountLabel;
    public readonly Button PlusButton;
    public readonly RichTextLabel LeftLabel;
    public readonly LineEdit ReasonEdit;
    public readonly Button ChangeCancelButton;
    public readonly Button ApplyButton;

    public readonly BoxContainer OverturnBox;
    public readonly Label OverturnDecisionLabel;
    public readonly LineEdit OverturnReasonEdit;
    public readonly CheckBox OverturnInvestigatedBox;
    public readonly Button OverturnCancelButton;
    public readonly Button OverturnConfirmButton;

    public readonly BoxContainer MoveBox;
    public readonly Label MoveNameLabel;
    public readonly Label MoveLeftLabel;
    public readonly RichTextLabel MoveCostLabel;
    public readonly BoxContainer MoveDepartmentRow;
    public readonly OptionButton MoveDepartmentButton;
    public readonly OptionButton MoveJobButton;
    public readonly LineEdit MoveReasonEdit;
    public readonly Button MoveCancelButton;
    public readonly Button MoveConfirm;

    /// <summary>
    /// The answer to a request that was refused, inside the form it was sent from.
    /// </summary>
    public readonly RichTextLabel DialogErrorLabel;

    // The viewer's own record, inside the ledger.
    public readonly BoxContainer OwnScreen;
    public readonly Button OwnBackButton;
    public StandingRecordControl? OwnRecord { get; private set; }

    public StandingLedgerControl() : this(null)
    {
    }

    /// <param name="ledger">The PDA this is the crew ledger of, null in a window.</param>
    /// <param name="field">The roster token a small window of the right-click option is about.</param>
    public StandingLedgerControl(NetEntity? ledger, int? field = null)
    {
        _ledger = ledger;
        _field = field;

        _systems = IoCManager.Resolve<IEntitySystemManager>();
        _entities = IoCManager.Resolve<IEntityManager>();
        _prototypes = IoCManager.Resolve<IPrototypeManager>();
        _systems.TryGetEntitySystem(out _merits);

        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        VerticalExpand = true;

        LockedLabel = new Label
        {
            Text = Loc.GetString("merits-ledger-not-yours"),
            Margin = new Thickness(8),
            Visible = false,
        };
        AddChild(LockedLabel);

        Body = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            Visible = false,
        };
        AddChild(Body);

        // The ledger's own colour, also where there is no PDA frame to carry it.
        Body.AddChild(new PanelContainer
        {
            HorizontalExpand = true,
            MinHeight = 3,
            PanelOverride = StandingUi.Box(StandingUi.Ledger, StandingUi.Ledger, 0, 0),
        });

        #region List

        ListScreen = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            Margin = new Thickness(8, 4, 8, 4),
        };
        Body.AddChild(ListScreen);

        RosterEmptyLabel = new Label { Text = Loc.GetString("merits-issue-roster-empty"), Visible = false };
        ListScreen.AddChild(RosterEmptyLabel);

        var listScroll = new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true, VerticalExpand = true };
        ListScreen.AddChild(listScroll);
        ListContainer = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true };
        listScroll.AddChild(ListContainer);

        // The footer: what is left of the round's allowances.
        var footer = new PanelContainer
        {
            HorizontalExpand = true,
            Margin = new Thickness(0, 4, 0, 0),
            PanelOverride = StandingUi.Box(StandingUi.PanelBack, StandingUi.Ledger),
        };
        ListScreen.AddChild(footer);
        var footerBox = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true };
        footer.AddChild(footerBox);
        LimitLabel = new RichTextLabel { HorizontalExpand = true };
        footerBox.AddChild(LimitLabel);
        OverturnsLabel = new Label { StyleClasses = { "LabelSubText" }, Visible = false };
        footerBox.AddChild(OverturnsLabel);
        MovesLabel = new Label { StyleClasses = { "LabelSubText" } };
        footerBox.AddChild(MovesLabel);

        #endregion

        #region Profile

        ProfileScreen = new Control { HorizontalExpand = true, VerticalExpand = true, Visible = false };
        Body.AddChild(ProfileScreen);

        var profile = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            Margin = new Thickness(8, 4, 8, 4),
        };
        ProfileScreen.AddChild(profile);

        var top = new BoxContainer { Orientation = LayoutOrientation.Horizontal, HorizontalExpand = true, Margin = new Thickness(0, 0, 0, 4) };
        profile.AddChild(top);
        BackButton = new Button { Text = Loc.GetString("merits-ledger-back") };
        BackButton.OnPressed += _ => Back();
        top.AddChild(BackButton);
        top.AddChild(new Control { HorizontalExpand = true });
        JobButton = new Button { Text = Loc.GetString("merits-move-heading"), Visible = false };
        JobButton.OnPressed += _ => OpenJob();
        top.AddChild(JobButton);

        ViewStatusLabel = new Label { Visible = false };
        profile.AddChild(ViewStatusLabel);

        ResultLabel = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(0, 0, 0, 4), Visible = false };
        profile.AddChild(ResultLabel);

        var viewScroll = new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true, VerticalExpand = true };
        profile.AddChild(viewScroll);
        ViewContent = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true, Visible = false };
        viewScroll.AddChild(ViewContent);

        Header = new StandingHeader(_merits);
        Header.ChangePressed += OpenChange;
        ViewContent.AddChild(Header);

        ViewExamLabel = new Label
        {
            Text = Loc.GetString("merits-view-exam-passed"),
            StyleClasses = { "LabelSubText" },
            Margin = new Thickness(0, 4, 0, 0),
            Visible = false,
        };
        ViewContent.AddChild(ViewExamLabel);

        ViewPartialLabel = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(0, 4, 0, 0), Visible = false };
        ViewContent.AddChild(ViewPartialLabel);

        ViewTiles = new GridContainer { Columns = 4, HorizontalExpand = true, Margin = new Thickness(0, 6, 0, 0), Visible = false };
        ViewContent.AddChild(ViewTiles);

        ViewContent.AddChild(StandingUi.Heading(Loc.GetString("merits-history-heading")));
        ViewHistoryContainer = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true };
        ViewContent.AddChild(ViewHistoryContainer);

        #endregion

        #region Forms

        Overlay = new PanelContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            // Dims the profile and keeps clicks off it.
            PanelOverride = StandingUi.Box(Color.Black.WithAlpha(0.7f), Color.Transparent, 0, 0),
            MouseFilter = MouseFilterMode.Stop,
            Visible = false,
        };
        ProfileScreen.AddChild(Overlay);

        var dialog = new PanelContainer
        {
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            MinWidth = 300,
            Margin = new Thickness(12),
            PanelOverride = StandingUi.Box(StandingUi.PanelBack, StandingUi.Ledger, 2, 10),
        };
        Overlay.AddChild(dialog);
        var forms = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true };
        dialog.AddChild(forms);

        // Changing points: the name, the counter, minus one / amount / plus one, a reason, cancel and apply.
        ChangeBox = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true, Visible = false };
        forms.AddChild(ChangeBox);
        ChangeNameLabel = new Label { StyleClasses = { "LabelHeading" }, ClipText = true, HorizontalExpand = true };
        ChangeBox.AddChild(ChangeNameLabel);
        ChangeCurrentLabel = new Label();
        ChangeBox.AddChild(ChangeCurrentLabel);

        var amount = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalAlignment = HAlignment.Center,
            Margin = new Thickness(0, 6, 0, 0),
        };
        ChangeBox.AddChild(amount);
        MinusButton = new Button { Text = "-1", MinWidth = 48 };
        MinusButton.OnPressed += _ => Step(-1);
        amount.AddChild(MinusButton);
        AmountLabel = new Label { Text = "0", MinWidth = 64, Align = Label.AlignMode.Center, StyleClasses = { "LabelHeading" } };
        amount.AddChild(AmountLabel);
        PlusButton = new Button { Text = "+1", MinWidth = 48 };
        PlusButton.OnPressed += _ => Step(1);
        amount.AddChild(PlusButton);

        LeftLabel = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(0, 2, 0, 0) };
        ChangeBox.AddChild(LeftLabel);

        ReasonEdit = new LineEdit
        {
            PlaceHolder = Loc.GetString("merits-issue-reason"),
            HorizontalExpand = true,
            Margin = new Thickness(0, 6, 0, 0),
            IsValid = text => text.Length <= MeritMath.MaxReasonLength,
        };
        ReasonEdit.OnTextChanged += _ => UpdateChange();
        ChangeBox.AddChild(ReasonEdit);

        ChangeCancelButton = new Button { Text = Loc.GetString("merits-overturn-cancel"), MinWidth = 100 };
        ChangeCancelButton.OnPressed += _ => CloseDialog();
        ApplyButton = new Button { Text = Loc.GetString("merits-issue-confirm"), MinWidth = 100, Margin = new Thickness(4, 0, 0, 0) };
        ApplyButton.OnPressed += _ => Apply();
        ChangeBox.AddChild(ButtonRow(ChangeCancelButton, ApplyButton));

        // Overturning: the decision, a reason, the confirmation of an investigation, cancel and confirm.
        OverturnBox = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true, Visible = false };
        forms.AddChild(OverturnBox);
        OverturnBox.AddChild(new Label { Text = Loc.GetString("merits-overturn-heading"), StyleClasses = { "LabelHeading" } });
        OverturnDecisionLabel = new Label { ClipText = true, HorizontalExpand = true };
        OverturnBox.AddChild(OverturnDecisionLabel);
        OverturnReasonEdit = new LineEdit
        {
            PlaceHolder = Loc.GetString("merits-issue-reason"),
            HorizontalExpand = true,
            Margin = new Thickness(0, 6, 0, 0),
            IsValid = text => text.Length <= MeritMath.MaxReasonLength,
        };
        OverturnReasonEdit.OnTextChanged += _ => UpdateOverturn();
        OverturnBox.AddChild(OverturnReasonEdit);
        OverturnInvestigatedBox = new CheckBox
        {
            Text = Loc.GetString("merits-overturn-investigated"),
            Margin = new Thickness(0, 4, 0, 0),
            Visible = false,
        };
        OverturnInvestigatedBox.OnToggled += _ => UpdateOverturn();
        OverturnBox.AddChild(OverturnInvestigatedBox);
        OverturnCancelButton = new Button { Text = Loc.GetString("merits-overturn-cancel"), MinWidth = 100 };
        OverturnCancelButton.OnPressed += _ => CloseDialog();
        OverturnConfirmButton = new Button { Text = Loc.GetString("merits-overturn-confirm"), MinWidth = 100, Margin = new Thickness(4, 0, 0, 0) };
        OverturnConfirmButton.OnPressed += _ => ConfirmOverturn();
        OverturnBox.AddChild(ButtonRow(OverturnCancelButton, OverturnConfirmButton));

        // Changing a job: a department, then a job, then a reason.
        MoveBox = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true, Visible = false };
        forms.AddChild(MoveBox);
        MoveBox.AddChild(new Label { Text = Loc.GetString("merits-move-heading"), StyleClasses = { "LabelHeading" } });
        MoveNameLabel = new Label { ClipText = true, HorizontalExpand = true };
        MoveBox.AddChild(MoveNameLabel);
        MoveLeftLabel = new Label { StyleClasses = { "LabelSubText" } };
        MoveBox.AddChild(MoveLeftLabel);
        MoveCostLabel = new RichTextLabel { HorizontalExpand = true, Visible = false };
        MoveBox.AddChild(MoveCostLabel);

        MoveDepartmentRow = new BoxContainer { Orientation = LayoutOrientation.Horizontal, HorizontalExpand = true, Margin = new Thickness(0, 6, 0, 0) };
        MoveBox.AddChild(MoveDepartmentRow);
        MoveDepartmentRow.AddChild(new Label { Text = Loc.GetString("merits-move-department"), Margin = new Thickness(0, 0, 8, 0) });
        MoveDepartmentButton = new OptionButton { HorizontalExpand = true };
        MoveDepartmentButton.OnItemSelected += args =>
        {
            MoveDepartmentButton.SelectId(args.Id);
            PopulateMoveJobs();
            UpdateMove();
        };
        MoveDepartmentRow.AddChild(MoveDepartmentButton);

        var jobRow = new BoxContainer { Orientation = LayoutOrientation.Horizontal, HorizontalExpand = true, Margin = new Thickness(0, 4, 0, 0) };
        MoveBox.AddChild(jobRow);
        jobRow.AddChild(new Label { Text = Loc.GetString("merits-move-job"), Margin = new Thickness(0, 0, 8, 0) });
        MoveJobButton = new OptionButton { HorizontalExpand = true };
        MoveJobButton.OnItemSelected += args =>
        {
            MoveJobButton.SelectId(args.Id);
            UpdateMove();
        };
        jobRow.AddChild(MoveJobButton);

        MoveReasonEdit = new LineEdit
        {
            PlaceHolder = Loc.GetString("merits-move-reason"),
            HorizontalExpand = true,
            Margin = new Thickness(0, 6, 0, 0),
            IsValid = text => text.Length <= MeritMath.MaxReasonLength,
        };
        MoveReasonEdit.OnTextChanged += _ => UpdateMove();
        MoveBox.AddChild(MoveReasonEdit);
        MoveCancelButton = new Button { Text = Loc.GetString("merits-overturn-cancel"), MinWidth = 100 };
        MoveCancelButton.OnPressed += _ => CloseDialog();
        MoveConfirm = new Button { Text = Loc.GetString("merits-move-confirm"), MinWidth = 100, Margin = new Thickness(4, 0, 0, 0) };
        MoveConfirm.OnPressed += _ => ConfirmMove();
        MoveBox.AddChild(ButtonRow(MoveCancelButton, MoveConfirm));

        DialogErrorLabel = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(0, 6, 0, 0), Visible = false };
        forms.AddChild(DialogErrorLabel);

        #endregion

        #region Own record

        OwnScreen = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            Visible = false,
        };
        Body.AddChild(OwnScreen);
        OwnBackButton = new Button
        {
            Text = Loc.GetString("merits-ledger-back"),
            HorizontalAlignment = HAlignment.Left,
            Margin = new Thickness(8, 4, 8, 0),
        };
        OwnBackButton.OnPressed += _ => Back();
        OwnScreen.AddChild(OwnBackButton);

        #endregion

        if (_field is { } about)
        {
            _selectedToken = about;
            Current = Screen.Profile;
        }

        Populate();
    }

    private static BoxContainer ButtonRow(Button cancel, Button confirm)
    {
        var row = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalAlignment = HAlignment.Right,
            Margin = new Thickness(0, 6, 0, 0),
        };
        row.AddChild(cancel);
        row.AddChild(confirm);
        return row;
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();

        // The frame of the PDA takes the ledger's colour while the ledger is the open program.
        for (var parent = Parent; parent != null && _ledger != null; parent = parent.Parent)
        {
            if (parent is not PdaWindow window)
                continue;

            _frame = window;
            _frameBefore = window.BorderColor;
            window.BorderColor = StandingUi.LedgerFrame;
            break;
        }

        if (!_systems.TryGetEntitySystem(out _merits))
            return;

        _merits.StateUpdated += Populate;
        _merits.ChangeResult += OnChangeResult;
        _merits.OverturnResult += OnOverturnResult;
        _merits.ViewUpdated += OnViewUpdated;
        _merits.JobChangeResult += OnJobChangeResult;
        _merits.RequestState();

        if (_field is { } about)
            _merits.ViewRecord(about);

        Populate();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();

        if (_frame != null)
        {
            _frame.BorderColor = _frameBefore;
            _frame = null;
        }

        if (_merits == null)
            return;

        _merits.StateUpdated -= Populate;
        _merits.ChangeResult -= OnChangeResult;
        _merits.OverturnResult -= OnOverturnResult;
        _merits.ViewUpdated -= OnViewUpdated;
        _merits.JobChangeResult -= OnJobChangeResult;

        // A closed ledger holds nobody's record open.
        if (_selectedToken is { } token && _merits.ViewToken == token)
            _merits.ClearView();

        if (_field == null)
        {
            _selectedToken = null;
            Current = Screen.List;
        }

        Open = Dialog.None;
    }

    #region Screens

    /// <summary>
    /// Whether this control shows the crew records of the player: the crew ledger of the PDA that was issued
    /// to them; for a rank that is not bound to a PDA, a window; and the small window of the right-click
    /// option, which the server answers while that PDA is carried.
    /// </summary>
    public bool Shows(MeritAuthorityData? authority)
    {
        if (authority == null)
            return false;

        if (!authority.NeedsPda || _field != null)
            return true;

        return _ledger != null && authority.Pda == _ledger;
    }

    /// <summary>
    /// Opens the profile of the crew member behind a roster token and asks the server for their record.
    /// </summary>
    public void OpenProfile(int token)
    {
        if (_selectedToken != token)
        {
            _amount = 0;
            _overturn = null;
            SetResult(string.Empty);
        }

        _selectedToken = token;
        Current = Screen.Profile;
        Open = Dialog.None;
        _merits?.ViewRecord(token);
        Refresh();
    }

    /// <summary>
    /// Opens the viewer's own service record inside the ledger.
    /// </summary>
    public void OpenOwn()
    {
        LetGo();
        Current = Screen.Own;
        Refresh();
    }

    /// <summary>
    /// Back to the list.
    /// </summary>
    public void Back()
    {
        // A small window is about one person and has no list to go back to.
        if (_field != null)
            return;

        LetGo();
        Current = Screen.List;
        Refresh();
    }

    /// <summary>
    /// Lets go of the picked crew member and of their record.
    /// </summary>
    private void LetGo()
    {
        var before = _selectedToken;
        _selectedToken = null;
        _overturn = null;
        _amount = 0;
        Open = Dialog.None;

        if (before != null && _merits?.ViewToken == before)
            _merits.ClearView();
    }

    /// <summary>
    /// Opens the form that changes the picked crew member's points in one department.
    /// </summary>
    public void OpenChange(string department)
    {
        if (Entry() is not { } entry || !entry.Departments.Contains(department))
            return;

        _changeDepartment = department;
        _amount = 0;
        ReasonEdit.Text = string.Empty;
        ShowDialog(Dialog.Change);
    }

    /// <summary>
    /// Opens the form that overturns one decision of the open record.
    /// </summary>
    public void OpenOverturn(int handle)
    {
        _overturn = handle;
        OverturnReasonEdit.Text = string.Empty;
        OverturnInvestigatedBox.Pressed = false;
        ShowDialog(Dialog.Overturn);
    }

    /// <summary>
    /// Opens the form that moves the picked crew member to another job.
    /// </summary>
    public void OpenJob()
    {
        if (Entry() is not { Movable: true })
            return;

        MoveReasonEdit.Text = string.Empty;
        ShowDialog(Dialog.Job);
    }

    public void CloseDialog()
    {
        ShowDialog(Dialog.None);
    }

    private void ShowDialog(Dialog dialog)
    {
        Open = dialog;
        SetError(string.Empty);
        Refresh();
    }

    /// <summary>
    /// The roster entry of the picked crew member, or null.
    /// </summary>
    private MeritRosterEntry? Entry()
    {
        return _selectedToken is { } token ? _merits?.RosterEntry(token) : null;
    }

    #endregion

    #region Populating

    private void Populate()
    {
        var authority = _merits?.State?.Authority;
        var shown = Shows(authority) && _merits != null;

        // A crew ledger that does not answer to whoever is looking shows one line and nothing else.
        LockedLabel.Visible = _ledger != null && !shown;
        Body.Visible = shown;

        if (!shown || authority == null || _merits == null)
        {
            // Nobody is picked and nobody's record stays on screen.
            LetGo();
            if (_field == null)
                Current = Screen.List;

            Rows.Clear();
            Headings.Clear();
            ListContainer.RemoveAllChildren();
            Refresh();
            return;
        }

        // The picked crew member left the roster: their record goes with them.
        if (_selectedToken is { } token && _merits.RosterEntry(token) == null)
        {
            LetGo();
            if (_field == null)
                Current = Screen.List;
        }

        PopulateList(authority);
        Refresh();
    }

    /// <summary>
    /// The list: a heading per department the viewer has authority in, and under it everyone the viewer
    /// may change the points of there, plus the viewer's own row where they belong themselves.
    /// </summary>
    private void PopulateList(MeritAuthorityData authority)
    {
        Rows.Clear();
        Headings.Clear();
        ListContainer.RemoveAllChildren();

        if (_merits is not { State: { } state })
            return;

        foreach (var department in _merits.DepartmentOrder())
        {
            // A department head has the one department; the ranks above have all of them.
            if (authority.Rank == MeritRankKind.Head && authority.Department != department)
                continue;

            Headings.Add(department);
            ListContainer.AddChild(new Label
            {
                Text = _merits.DepartmentName(department),
                StyleClasses = { "LabelHeading" },
                FontColorOverride = _merits.DepartmentColor(department),
                Margin = new Thickness(0, 6, 0, 2),
            });

            var any = false;

            if (state.Job is { } ownJob && state.Departments.Contains(department))
            {
                var own = new StandingLedgerRow(
                    _merits,
                    null,
                    department,
                    OwnName(),
                    ownJob,
                    state.MovedFrom,
                    state.Standing.GetValueOrDefault(department));
                own.ProfileButton.OnPressed += _ => OpenOwn();
                AddRow(own);
                any = true;
            }

            foreach (var entry in authority.Roster)
            {
                if (!entry.Departments.Contains(department))
                    continue;

                var row = new StandingLedgerRow(
                    _merits,
                    entry.Token,
                    department,
                    entry.Name,
                    entry.JobId,
                    entry.MovedFrom,
                    entry.Points.TryGetValue(department, out var points) ? points : null);
                var token = entry.Token;
                row.ProfileButton.OnPressed += _ => OpenProfile(token);
                AddRow(row);
                any = true;
            }

            if (!any)
            {
                ListContainer.AddChild(new Label
                {
                    Text = Loc.GetString("merits-ledger-nobody"),
                    StyleClasses = { "LabelSubText" },
                    Margin = new Thickness(8, 0, 0, 0),
                });
            }
        }

        RosterEmptyLabel.Visible = authority.Roster.Count == 0;

        LimitLabel.SetMessage(Loc.GetString("merits-issue-limit",
            ("plus", authority.PoolPlusLeft),
            ("minus", authority.PoolMinusLeft),
            ("x", authority.X),
            ("employeePlus", authority.EmployeePlus),
            ("employeeMinus", authority.EmployeeMinus)));

        OverturnsLabel.Visible = authority.Rank != MeritRankKind.Head;
        OverturnsLabel.Text = Loc.GetString("merits-issue-overturns", ("left", authority.OverturnsLeft));
        MovesLabel.Text = Loc.GetString("merits-move-left", ("left", authority.MovesLeft));
    }

    private void AddRow(StandingLedgerRow row)
    {
        Rows.Add(row);
        ListContainer.AddChild(row);
    }

    /// <summary>
    /// The name of the viewer's own character.
    /// </summary>
    private string OwnName()
    {
        var player = IoCManager.Resolve<Robust.Client.Player.IPlayerManager>();
        return player.LocalEntity is { } body && _entities.TryGetComponent(body, out MetaDataComponent? meta)
            ? meta.EntityName
            : player.LocalSession?.Name ?? string.Empty;
    }

    /// <summary>
    /// Everything that depends on the screen, on who is picked and on which form is open.
    /// </summary>
    private void Refresh()
    {
        ListScreen.Visible = Current == Screen.List;
        ProfileScreen.Visible = Current == Screen.Profile;
        OwnScreen.Visible = Current == Screen.Own;

        // The viewer's own record is built when it is first asked for and dropped when it is left, so
        // that nothing of it runs behind the list.
        if (Current == Screen.Own && OwnRecord == null)
        {
            OwnRecord = new StandingRecordControl();
            OwnScreen.AddChild(OwnRecord);
        }
        else if (Current != Screen.Own && OwnRecord != null)
        {
            OwnScreen.RemoveChild(OwnRecord);
            OwnRecord = null;
        }

        PopulateProfile();
        PopulateDialog();
    }

    private void OnViewUpdated()
    {
        // The record that is open is no longer the one picked here: the person left the roster, or another
        // ledger picked someone else. This one lets go of its name.
        if (_selectedToken != null && _merits?.ViewToken != _selectedToken && _field == null)
        {
            _selectedToken = null;
            _overturn = null;
            Open = Dialog.None;
            Current = Screen.List;
        }

        Refresh();
    }

    private void PopulateProfile()
    {
        BackButton.Visible = _field == null;

        var show = Current == Screen.Profile
                   && _merits != null
                   && _selectedToken is { } picked
                   && _merits.ViewToken == picked;

        if (!show || _merits == null || _selectedToken is not { } token)
        {
            // Nothing of a record that is no longer open stays on screen.
            ViewContent.Visible = false;
            JobButton.Visible = false;
            Header.Set(null);
            ViewTiles.RemoveAllChildren();
            ViewTiles.Visible = false;
            ViewHistoryContainer.RemoveAllChildren();

            // A small window whose person is out of reach says so.
            ViewStatusLabel.Visible = Current == Screen.Profile;
            ViewStatusLabel.Text = Loc.GetString("merits-view-fail");
            return;
        }

        var data = _merits.Viewed;
        var entry = _merits.RosterEntry(token);

        JobButton.Visible = entry is { Movable: true };

        if (data == null)
        {
            ViewContent.Visible = false;
            ViewStatusLabel.Visible = true;
            ViewStatusLabel.Text = Loc.GetString(_merits.ViewStatus switch
            {
                null => "merits-view-loading",
                MeritViewStatus.Refused => "merits-view-fail",
                _ => "merits-view-unavailable",
            });
            Header.Set(null);
            ViewTiles.RemoveAllChildren();
            ViewTiles.Visible = false;
            ViewHistoryContainer.RemoveAllChildren();
            return;
        }

        ViewStatusLabel.Visible = false;
        ViewContent.Visible = true;

        var max = _merits.State?.Max ?? 0;
        var order = _merits.DepartmentOrder();

        // A line for each counter the viewer may change, ending in the "change" link. A head viewed by a
        // rank above shows two: the department and Command.
        var lines = data.Changeable
            .OrderBy(department => department == MeritMath.CommandDepartment ? 1 : 0)
            .ThenBy(department => order.IndexOf(department))
            .Select(department => new StandingHeaderLine(department, data.Standing.GetValueOrDefault(department), 0, true))
            .ToList();

        Header.Set(new StandingHeaderData(
            data.Name,
            Portrait(data.Body),
            data.JobId,
            data.MovedFrom,
            data.RoundsWorked,
            lines,
            max,
            null));

        ViewExamLabel.Visible = data.ExamPassed;

        // A department head is shown their own department's part only, and is told so.
        ViewPartialLabel.Visible = !data.Full && data.Standing.Count > 0;
        if (ViewPartialLabel.Visible)
        {
            ViewPartialLabel.SetMessage(Loc.GetString("merits-view-partial",
                ("departments", string.Join(", ", order.Where(data.Standing.ContainsKey).Select(id => _merits.DepartmentName(id))))));
        }

        // The ranks above the department heads see every counter of the person.
        ViewTiles.RemoveAllChildren();
        ViewTiles.Visible = data.Full;
        if (data.Full)
        {
            foreach (var department in order.Where(data.Standing.ContainsKey))
            {
                var tile = new StandingTile(_merits, department);
                tile.Set(data.Standing[department], max);
                ViewTiles.AddChild(tile);
            }
        }

        // The small window overturns nothing: that is done from the ledger itself.
        var authority = _merits.State?.Authority;
        int? overturns = _field == null && authority != null && authority.Rank != MeritRankKind.Head
            ? authority.OverturnsLeft
            : null;

        ViewHistoryContainer.RemoveAllChildren();
        foreach (var row in data.History)
        {
            ViewHistoryContainer.AddChild(new StandingHistoryEntry(_merits, row, _merits.State?.RoundId ?? 0, overturns, OpenOverturn));
        }

        if (data.History.Count == 0)
        {
            ViewHistoryContainer.AddChild(new Label
            {
                Text = Loc.GetString("merits-history-empty"),
                StyleClasses = { "LabelSubText" },
            });
        }

        // The right-click option opens the change form by itself, once, as soon as there is someone to change.
        if (_field != null && !_fieldOpened && entry != null && Open == Dialog.None)
        {
            _fieldOpened = true;
            if (MeritMath.HeaderDepartment(entry.Departments) is { } department)
            {
                _changeDepartment = department;
                _amount = 0;
                Open = Dialog.Change;
            }
        }
    }

    /// <summary>
    /// The body to draw for someone else: the one the server named, if this client knows it right now.
    /// </summary>
    private EntityUid? Portrait(NetEntity? body)
    {
        return body is { } named
               && _entities.TryGetEntity(named, out var uid)
               && _entities.EntityExists(uid)
               && _entities.HasComponent<SpriteComponent>(uid)
            ? uid
            : null;
    }

    private void PopulateDialog()
    {
        // A form needs the profile under it and someone picked.
        if (Current != Screen.Profile || Entry() == null)
            Open = Dialog.None;

        // The decision is gone from the record (overturned by someone else, the record closed).
        if (Open == Dialog.Overturn && _merits?.Viewed != null && OverturnEntry() == null)
            Open = Dialog.None;

        Overlay.Visible = Open != Dialog.None;
        ChangeBox.Visible = Open == Dialog.Change;
        OverturnBox.Visible = Open == Dialog.Overturn;
        MoveBox.Visible = Open == Dialog.Job;

        if (Open == Dialog.None)
            _moveBuiltFor = null;

        UpdateChange();
        PopulateOverturn();
        PopulateMove();
    }

    private void SetResult(string text)
    {
        // Plain text on purpose: an answer can carry a character name, which is never read as markup.
        ResultLabel.SetMessage(text);
        ResultLabel.Visible = !string.IsNullOrEmpty(text);
    }

    private void SetError(string text)
    {
        DialogErrorLabel.SetMessage(text);
        DialogErrorLabel.Visible = !string.IsNullOrEmpty(text);
    }

    /// <summary>
    /// Shows the answer to a request: a success closes the form and is said on the profile, a refusal is
    /// said inside the form it came from.
    /// </summary>
    private void Answer(Dialog dialog, bool success, string message)
    {
        if (success || Open != dialog)
        {
            if (Open == dialog)
                Open = Dialog.None;

            SetError(string.Empty);
            SetResult(message);
        }
        else
        {
            SetError(message);
        }

        Refresh();
    }

    #endregion

    #region Changing points

    /// <summary>
    /// What this viewer may still give and take from the picked crew member. Nothing with nobody picked.
    /// </summary>
    private (int Plus, int Minus) Left()
    {
        return Entry() is { } entry
            ? (Math.Max(entry.PlusLeft, 0), Math.Max(entry.MinusLeft, 0))
            : (0, 0);
    }

    /// <summary>
    /// The signed amount the change form holds.
    /// </summary>
    public int Amount => _amount;

    /// <summary>
    /// The department the change form is about, null when it is not open.
    /// </summary>
    public string? ChangeDepartment => Open == Dialog.Change ? _changeDepartment : null;

    /// <summary>
    /// Steps the amount by one up or down. It stops at the smallest allowance that is left.
    /// </summary>
    public void Step(int by)
    {
        var (plus, minus) = Left();
        _amount = Math.Clamp(_amount + by, -minus, plus);
        UpdateChange();
    }

    private void Apply()
    {
        if (_merits == null
            || Open != Dialog.Change
            || _selectedToken is not { } token
            || _amount == 0
            || _changeDepartment is not { } department)
            return;

        _merits.Change(token, department, _amount, ReasonEdit.Text.Trim());
    }

    /// <summary>
    /// The name and the counter, the amount and its buttons, the line that says what is left, and whether
    /// the change can be sent.
    /// </summary>
    private void UpdateChange()
    {
        var entry = Entry();
        var (plus, minus) = Left();

        // An allowance can shrink while an amount is on screen.
        _amount = Math.Clamp(_amount, -minus, plus);

        AmountLabel.Text = StandingUi.Signed(_amount);
        AmountLabel.FontColorOverride = StandingUi.SignColor(_amount);
        MinusButton.Disabled = entry == null || _amount <= -minus;
        PlusButton.Disabled = entry == null || _amount >= plus;

        if (entry == null || _merits == null || _changeDepartment is not { } department)
        {
            ChangeNameLabel.Text = string.Empty;
            ChangeCurrentLabel.Text = string.Empty;
            LeftLabel.SetMessage(string.Empty);
            ApplyButton.Disabled = true;
            return;
        }

        ChangeNameLabel.Text = entry.Name;
        ChangeCurrentLabel.Text = Loc.GetString("merits-header-points",
            ("department", _merits.DepartmentName(department)),
            ("points", entry.Points.GetValueOrDefault(department)));
        LeftLabel.SetMessage(Loc.GetString("merits-issue-left", ("plus", plus), ("minus", minus)));

        ApplyButton.Disabled = _amount == 0
                               || !entry.Departments.Contains(department)
                               || ReasonEdit.Text.Trim().Length < MeritMath.MinReasonLength;
    }

    private void OnChangeResult(bool success, string message)
    {
        if (success)
        {
            ReasonEdit.Text = string.Empty;
            _amount = 0;
        }

        Answer(Dialog.Change, success, message);
    }

    #endregion

    #region Overturning

    /// <summary>
    /// The entry of the open record that is picked for overturning, or null.
    /// </summary>
    private MeritEntryData? OverturnEntry()
    {
        if (_overturn is not { } handle
            || _selectedToken is not { } token
            || _merits?.ViewToken != token
            || _merits.Viewed is not { } data)
            return null;

        return data.History.FirstOrDefault(entry => entry.Handle == handle);
    }

    private void PopulateOverturn()
    {
        if (Open != Dialog.Overturn || _merits == null || OverturnEntry() is not { } entry)
        {
            OverturnConfirmButton.Disabled = true;
            return;
        }

        OverturnDecisionLabel.Text = Loc.GetString("merits-overturn-decision",
            ("amount", StandingUi.Signed(entry.Amount)),
            ("department", _merits.DepartmentName(entry.Department)),
            ("name", entry.AuthorName ?? string.Empty),
            ("job", entry.AuthorJob == null ? string.Empty : _merits.JobName(entry.AuthorJob)));

        // A decision of the Captain or the station AI needs the confirmation of an investigation.
        OverturnInvestigatedBox.Visible = _merits.IsTopJob(entry.AuthorJob);
        UpdateOverturn();
    }

    private void UpdateOverturn()
    {
        OverturnConfirmButton.Disabled = Open != Dialog.Overturn
                                         || OverturnEntry() == null
                                         || OverturnReasonEdit.Text.Trim().Length < MeritMath.MinReasonLength
                                         || OverturnInvestigatedBox.Visible && !OverturnInvestigatedBox.Pressed;
    }

    private void ConfirmOverturn()
    {
        if (_merits == null || Open != Dialog.Overturn || OverturnEntry() is not { } entry)
            return;

        _merits.Overturn(entry.Handle, OverturnReasonEdit.Text.Trim(), OverturnInvestigatedBox.Pressed);
    }

    private void OnOverturnResult(bool success, string message)
    {
        if (success)
            _overturn = null;

        Answer(Dialog.Overturn, success, message);
    }

    #endregion

    #region Changing a job

    /// <summary>
    /// The job picked in the job form, or null.
    /// </summary>
    private string? PickedMoveJob()
    {
        return MoveJobButton.ItemCount > 0
            ? MoveJobButton.GetItemMetadata(MoveJobButton.GetIdx(MoveJobButton.SelectedId)) as string
            : null;
    }

    private void PopulateMove()
    {
        var entry = Entry();
        var authority = _merits?.State?.Authority;

        if (Open != Dialog.Job || entry is not { Movable: true } || authority == null || _merits == null)
        {
            _moveBuiltFor = null;
            MoveDepartmentButton.Clear();
            MoveJobButton.Clear();
            MoveConfirm.Disabled = true;

            // The person can no longer be moved by this viewer: the form goes.
            if (Open == Dialog.Job)
            {
                Open = Dialog.None;
                Overlay.Visible = false;
                MoveBox.Visible = false;
            }

            return;
        }

        MoveNameLabel.Text = Loc.GetString("merits-move-who",
            ("name", entry.Name),
            ("job", _merits.JobName(entry.JobId)));
        MoveLeftLabel.Text = Loc.GetString("merits-move-left", ("left", authority.MovesLeft));
        MoveCostLabel.Visible = entry.MoveCostsOverturn;
        if (entry.MoveCostsOverturn)
            MoveCostLabel.SetMessage(Loc.GetString("merits-move-costs"));

        var key = (entry.Token, entry.JobId, entry.MovedFrom, string.Join(',', entry.JobsShort));
        if (_moveBuiltFor != key)
        {
            _moveBuiltFor = key;
            MoveDepartmentButton.Clear();

            // Each entry carries the department id it stands for; MoveBack stands for "back to the job
            // they joined as". The way back comes first: it is the undo.
            if (_merits.MayMoveBack(entry))
            {
                MoveDepartmentButton.AddItem(
                    Loc.GetString("merits-move-job-back", ("job", _merits.JobName(entry.MovedFrom!))), 0);
                MoveDepartmentButton.SetItemMetadata(0, MoveBack);
            }

            foreach (var department in _merits.MoveDepartments())
            {
                if (_merits.MoveJobs(entry, department).Count == 0)
                    continue;

                var index = MoveDepartmentButton.ItemCount;
                MoveDepartmentButton.AddItem(_merits.DepartmentName(department), index);
                MoveDepartmentButton.SetItemMetadata(index, department);
            }

            if (MoveDepartmentButton.ItemCount > 0)
                MoveDepartmentButton.SelectId(0);

            // A department head picks a job and nothing else.
            MoveDepartmentRow.Visible = MoveDepartmentButton.ItemCount > 1;

            PopulateMoveJobs();
        }

        UpdateMove();
    }

    /// <summary>
    /// The entries of the job button: the jobs of the picked department that may be given.
    /// </summary>
    private void PopulateMoveJobs()
    {
        MoveJobButton.Clear();

        if (_merits == null
            || Entry() is not { } entry
            || MoveDepartmentButton.ItemCount == 0
            || MoveDepartmentButton.GetItemMetadata(MoveDepartmentButton.GetIdx(MoveDepartmentButton.SelectedId)) is not string department)
            return;

        var jobs = department == MoveBack
            ? new List<string> { entry.MovedFrom ?? string.Empty }
            : _merits.MoveJobs(entry, department);

        foreach (var job in jobs)
        {
            var index = MoveJobButton.ItemCount;
            MoveJobButton.AddItem(
                entry.JobsShort.Contains(job)
                    ? Loc.GetString("merits-move-job-short", ("job", _merits.JobName(job)))
                    : _merits.JobName(job),
                index);
            MoveJobButton.SetItemMetadata(index, job);
        }

        if (MoveJobButton.ItemCount > 0)
            MoveJobButton.SelectId(0);
    }

    private void UpdateMove()
    {
        var entry = Entry();
        var authority = _merits?.State?.Authority;

        MoveConfirm.Disabled = Open != Dialog.Job
                               || entry == null
                               || authority == null
                               || string.IsNullOrEmpty(PickedMoveJob())
                               || authority.MovesLeft <= 0
                               || entry.MoveCostsOverturn && authority.OverturnsLeft <= 0
                               || MoveReasonEdit.Text.Trim().Length < MeritMath.MinReasonLength;
    }

    private void ConfirmMove()
    {
        if (_merits == null
            || Open != Dialog.Job
            || _selectedToken is not { } token
            || PickedMoveJob() is not { Length: > 0 } job)
            return;

        _merits.ChangeJob(token, job, MoveReasonEdit.Text.Trim());
    }

    private void OnJobChangeResult(bool success, string message)
    {
        if (success)
            MoveReasonEdit.Text = string.Empty;

        Answer(Dialog.Job, success, message);
    }

    #endregion
}
