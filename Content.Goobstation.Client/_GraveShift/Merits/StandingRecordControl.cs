// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Client.Lobby;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Shared.Ghost.Components;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Goobstation.Client._GraveShift.Merits;

/// <summary>
/// The service record: the player's own record on one page. Top to bottom the header block (portrait, name,
/// department and points with this round's net change, job and rounds worked, the next job the points
/// unlock), the department tiles four to a row, a drop-down with the exams that jobs ask for, and the history,
/// newest first. While an exam attempt is open its questions take the place of the page.
/// Used by the PDA program, by the window of players without a PDA (the lobby, ghosts, the station AI) and
/// by the crew ledger for the viewer's own row.
/// </summary>
public sealed class StandingRecordControl : BoxContainer
{
    private readonly IEntitySystemManager _systems;
    private readonly IEntityManager _entities;
    private readonly IPlayerManager _player;
    private readonly IClientPreferencesManager _preferences;
    private readonly IUserInterfaceManager _ui;

    private MeritClientSystem? _merits;

    public readonly ScrollContainer PageScroll;
    public readonly RichTextLabel LedgerHintLabel;
    public readonly StandingHeader Header;
    public readonly GridContainer TileGrid;
    public readonly List<StandingTile> Tiles = new();
    public readonly Label HistoryEmptyLabel;
    public readonly BoxContainer HistoryContainer;

    // The exams: the entry points on the page, and the question screen that replaces the page.
    public readonly PanelContainer ExamBox;
    public readonly CollapsibleHeading ExamHeading;
    public readonly Collapsible ExamSection;
    public readonly RichTextLabel ExamGuideLabel;
    public readonly BoxContainer ExamList;
    public readonly List<ExamRow> ExamRows = new();
    public readonly RichTextLabel ExamResultLabel;
    public readonly BoxContainer ExamScreen;
    public readonly Label ExamScreenTitle;
    public readonly RichTextLabel ExamScreenResultLabel;
    public readonly BoxContainer ExamQuestionContainer;
    public readonly Button ExamSubmitButton;

    /// <summary>
    /// The questions of the exam attempt on screen. Null when none is.
    /// </summary>
    private List<MeritExamQuestion>? _examQuestions;

    /// <summary>
    /// The id of the exam whose attempt is on screen.
    /// </summary>
    private string _runningExam = string.Empty;

    /// <summary>
    /// The answer buttons of each question on screen, in the order shown.
    /// </summary>
    private readonly List<CheckBox[]> _examButtons = new();

    /// <summary>
    /// The stand-in body that shows the selected character in the lobby, and the profile it was built from.
    /// </summary>
    private EntityUid? _dummy;
    private HumanoidCharacterProfile? _dummyProfile;

    /// <summary>
    /// Whether an exam attempt is on screen in place of the page.
    /// </summary>
    public bool ExamRunning => _examQuestions != null;

    public StandingRecordControl()
    {
        _systems = IoCManager.Resolve<IEntitySystemManager>();
        _entities = IoCManager.Resolve<IEntityManager>();
        _player = IoCManager.Resolve<IPlayerManager>();
        _preferences = IoCManager.Resolve<IClientPreferencesManager>();
        _ui = IoCManager.Resolve<IUserInterfaceManager>();
        _systems.TryGetEntitySystem(out _merits);

        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        VerticalExpand = true;

        PageScroll = new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true, VerticalExpand = true };
        AddChild(PageScroll);

        var page = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            Margin = new Thickness(8),
        };
        PageScroll.AddChild(page);

        LedgerHintLabel = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(0, 0, 0, 6), Visible = false };
        page.AddChild(LedgerHintLabel);

        Header = new StandingHeader(_merits);
        page.AddChild(Header);

        TileGrid = new GridContainer { Columns = 4, HorizontalExpand = true, Margin = new Thickness(0, 6, 0, 0) };
        page.AddChild(TileGrid);

        ExamBox = new PanelContainer
        {
            HorizontalExpand = true,
            Margin = new Thickness(0, 6, 0, 0),
            PanelOverride = StandingUi.Box(StandingUi.PanelBack, StandingUi.PanelBorder),
            Visible = false,
        };
        page.AddChild(ExamBox);

        var exam = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true };

        // Closed until it is clicked: the list is long. The heading says what is inside.
        ExamHeading = new CollapsibleHeading { HorizontalExpand = true };
        ExamHeading.Label.StyleClasses.Add("LabelHeading");
        var examBody = new CollapsibleBody { HorizontalExpand = true };
        examBody.AddChild(exam);
        ExamSection = new Collapsible(ExamHeading, examBody) { HorizontalExpand = true };
        var examPanel = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true };
        examPanel.AddChild(ExamSection);
        ExamBox.AddChild(examPanel);
        ExamGuideLabel = new RichTextLabel { HorizontalExpand = true };
        ExamGuideLabel.SetMessage(Loc.GetString("merits-exam-guidebook"));
        exam.AddChild(ExamGuideLabel);
        ExamList = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true };
        exam.AddChild(ExamList);
        ExamResultLabel = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(0, 4, 0, 0), Visible = false };
        examPanel.AddChild(ExamResultLabel); // In sight while the list is closed.

        page.AddChild(StandingUi.Heading(Loc.GetString("merits-history-heading")));
        HistoryEmptyLabel = new Label { Text = Loc.GetString("merits-history-empty"), StyleClasses = { "LabelSubText" } };
        page.AddChild(HistoryEmptyLabel);
        HistoryContainer = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true };
        page.AddChild(HistoryContainer);

        // The question screen.
        ExamScreen = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            Margin = new Thickness(8),
            Visible = false,
        };
        AddChild(ExamScreen);
        ExamScreenTitle = new Label { StyleClasses = { "LabelHeading" } };
        ExamScreen.AddChild(ExamScreenTitle);
        var questions = new ScrollContainer { HScrollEnabled = false, HorizontalExpand = true, VerticalExpand = true };
        ExamScreen.AddChild(questions);
        ExamQuestionContainer = new BoxContainer { Orientation = LayoutOrientation.Vertical, HorizontalExpand = true };
        questions.AddChild(ExamQuestionContainer);
        ExamScreenResultLabel = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(0, 4, 0, 0), Visible = false };
        ExamScreen.AddChild(ExamScreenResultLabel);
        ExamSubmitButton = new Button
        {
            Text = Loc.GetString("merits-exam-submit"),
            HorizontalAlignment = HAlignment.Right,
            MinWidth = 160,
            Margin = new Thickness(0, 4, 0, 0),
        };
        ExamSubmitButton.OnPressed += _ => SubmitExam();
        ExamScreen.AddChild(ExamSubmitButton);

        if (_merits != null)
        {
            foreach (var department in _merits.DepartmentOrder())
            {
                var tile = new StandingTile(_merits, department);
                Tiles.Add(tile);
                TileGrid.AddChild(tile);
            }
        }

        Populate();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();

        if (!_systems.TryGetEntitySystem(out _merits))
            return;

        _merits.StateUpdated += Populate;
        _merits.ExamQuestions += OnExamQuestions;
        _merits.ExamResult += OnExamResult;
        _merits.RequestState();
        Populate();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();

        DeleteDummy();

        if (_merits == null)
            return;

        _merits.StateUpdated -= Populate;
        _merits.ExamQuestions -= OnExamQuestions;
        _merits.ExamResult -= OnExamResult;
    }

    private void Populate()
    {
        var state = _merits?.State;

        PopulateHeader(state);

        foreach (var tile in Tiles)
        {
            tile.Set(state?.Standing.GetValueOrDefault(tile.Department) ?? 0, state?.Max ?? 0);
        }

        // An officer's service record says where the crew records are.
        LedgerHintLabel.Visible = state?.Authority is { NeedsPda: true };
        if (LedgerHintLabel.Visible)
            LedgerHintLabel.SetMessage(Loc.GetString("merits-ledger-hint"));

        HistoryContainer.RemoveAllChildren();
        if (state != null && _merits != null)
        {
            foreach (var entry in state.History)
            {
                HistoryContainer.AddChild(new StandingHistoryEntry(_merits, entry, state.RoundId));
            }
        }

        HistoryEmptyLabel.Visible = HistoryContainer.ChildCount == 0;

        PopulateExam(state);
    }

    #region Header

    private void PopulateHeader(MeritStateEvent? state)
    {
        if (state == null || _merits == null)
        {
            Header.Set(null);
            return;
        }

        var (name, portrait) = Self();
        var lines = new List<StandingHeaderLine>();
        string? note = null;

        if (state.Department is { } department)
        {
            lines.Add(new StandingHeaderLine(
                department,
                state.Standing.GetValueOrDefault(department),
                state.RoundNet.GetValueOrDefault(department),
                false));
        }
        else if (state.Job is { } job)
        {
            // A job in no department that has points (a Passenger): it earns none.
            note = Loc.GetString("merits-record-job-none", ("job", _merits.JobName(job)));
        }

        Header.Set(new StandingHeaderData(
            name,
            portrait,
            state.Job,
            state.MovedFrom,
            state.RoundsWorked,
            lines,
            state.Max,
            note));
    }

    /// <summary>
    /// The name and the picture of whoever is looking: in the round their own body, in the lobby the
    /// selected character, and for a ghost the name alone.
    /// </summary>
    private (string Name, EntityUid? Portrait) Self()
    {
        if (_player.LocalEntity is { } body && _entities.EntityExists(body))
        {
            DeleteDummy();

            var name = _entities.GetComponent<MetaDataComponent>(body).EntityName;
            return _entities.HasComponent<GhostComponent>(body) || !_entities.HasComponent<SpriteComponent>(body)
                ? (name, null)
                : (name, body);
        }

        if (_preferences.Preferences?.SelectedCharacter is not HumanoidCharacterProfile profile)
        {
            DeleteDummy();
            return (_player.LocalSession?.Name ?? string.Empty, null);
        }

        // The stand-in is built only while the page is on screen, and once per profile.
        if (IsInsideTree && (_dummy == null || !ReferenceEquals(_dummyProfile, profile)))
        {
            DeleteDummy();
            _dummy = _ui.GetUIController<LobbyUIController>().LoadProfileEntity(profile, null, true);
            _dummyProfile = profile;
        }

        return (profile.Name, _dummy);
    }

    private void DeleteDummy()
    {
        if (_dummy is { } dummy)
        {
            Header.Portrait.SetEntity(null);
            _entities.DeleteEntity(dummy);
        }

        _dummy = null;
        _dummyProfile = null;
    }

    #endregion

    #region Exams

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        // Counts the wait after a failed attempt down without asking the server.
        if (_merits?.State is { } state
            && ExamRows.Any(row => row.MinutesShown > 0 && _merits.ExamRetryMinutes(row.Exam) != row.MinutesShown))
            PopulateExam(state);
    }

    /// <summary>
    /// The exams on the page: every exam a job asks for, whether or not the player may sit it yet, and any
    /// other they have passed. Each says where the player stands and what is still missing.
    /// </summary>
    private void PopulateExam(MeritStateEvent? state)
    {
        var running = _examQuestions != null;

        PageScroll.Visible = !running;
        ExamScreen.Visible = running;

        if (state == null || _merits == null)
        {
            ExamBox.Visible = false;
            ExamRows.Clear();
            ExamList.RemoveAllChildren();
            return;
        }

        var exams = state.Exams;

        // The rows are kept while the same exams are listed, so that a button is not replaced under a click.
        if (!exams.Select(exam => exam.Exam).SequenceEqual(ExamRows.Select(row => row.Exam)))
        {
            ExamRows.Clear();
            ExamList.RemoveAllChildren();

            foreach (var exam in exams)
            {
                var row = new ExamRow(exam.Exam);
                row.StartButton.OnPressed += _ => _merits?.StartExam(row.Exam);
                ExamRows.Add(row);
                ExamList.AddChild(row);
            }
        }

        for (var i = 0; i < exams.Count; i++)
        {
            SetExamRow(ExamRows[i], exams[i], state, _merits);
        }

        ExamGuideLabel.Visible = exams.Any(exam => !exam.Passed);
        ExamHeading.Title = Loc.GetString("merits-exam-heading",
            ("passed", exams.Count(exam => exam.Passed)),
            ("total", exams.Count),
            ("ready", ExamRows.Count(row => row.StartButton is { Visible: true, Disabled: false })));

        // Hidden only where no job asks for an exam and there is no answer to an attempt to read.
        ExamBox.Visible = exams.Count > 0 || ExamResultLabel.Visible;
    }

    private static void SetExamRow(ExamRow row, MeritExamData exam, MeritStateEvent state, MeritClientSystem merits)
    {
        var name = merits.ExamName(exam.Exam);
        row.NameLabel.Text = name;

        row.IntroLabel.Visible = !exam.Passed && exam.Questions > 0;
        row.IntroLabel.SetMessage(Loc.GetString("merits-exam-intro",
            ("questions", exam.Questions),
            ("pass", exam.PassMark)));

        var minutes = exam.Passed ? 0 : merits.ExamRetryMinutes(exam.Exam);
        row.MinutesShown = minutes;

        // Why the exam cannot be started now. Null when it can, and when it is passed.
        string? reason = null;
        string? missing = null;

        if (exam.Passed)
        {
            row.StatusLabel.Text = Loc.GetString("merits-exam-status-passed");
        }
        else
        {
            // Said whatever else stands in the way: after a wait the points are still needed.
            if (state.Loaded && !exam.Offered)
                missing = merits.ExamPointsMissing(exam.Exam);

            if (!state.Loaded)
                reason = Loc.GetString("merits-exam-fail-loading");
            else if (minutes > 0)
            {
                reason = missing == null
                    ? Loc.GetString("merits-exam-status-wait", ("minutes", minutes))
                    : Loc.GetString("merits-exam-status-wait-points", ("minutes", minutes));
            }
            else if (exam.Questions <= 0)
                reason = Loc.GetString("merits-exam-fail-empty", ("exam", name));
            else if (!exam.Offered)
                reason = Loc.GetString("merits-exam-status-points");

            row.StatusLabel.Text = reason ?? Loc.GetString("merits-exam-status-ready");
        }

        row.MissingLabel.Visible = missing != null;
        row.MissingLabel.SetMessage(missing ?? string.Empty);

        // The button stays in sight while the exam cannot be taken, and says why.
        row.StartButton.Visible = !exam.Passed;
        row.StartButton.Disabled = reason != null;
        row.StartButton.ToolTip = missing == null ? reason : $"{reason}\n{missing}";

        row.NeedLabel.Visible = !exam.Passed;
        row.NeedLabel.SetMessage(exam.Required
            ? Loc.GetString("merits-exam-status-need", ("jobs", string.Join(", ", merits.ExamJobs(exam.Exam))))
            : Loc.GetString("merits-exam-status-optional"));
    }

    private void OnExamQuestions(string exam, List<MeritExamQuestion> questions)
    {
        _examQuestions = questions;
        _runningExam = exam;
        _examButtons.Clear();
        ExamQuestionContainer.RemoveAllChildren();
        ExamResultLabel.Visible = false;
        ExamScreenResultLabel.Visible = false;
        ExamScreenTitle.Text = _merits?.ExamName(exam) ?? exam;

        for (var i = 0; i < questions.Count; i++)
        {
            var question = questions[i];

            var box = new BoxContainer
            {
                Orientation = LayoutOrientation.Vertical,
                HorizontalExpand = true,
                Margin = new Thickness(0, 0, 0, 10),
            };

            // The texts are plain: SetMessage(string) shows markup characters as they are written.
            var title = new RichTextLabel { HorizontalExpand = true };
            title.SetMessage($"{i + 1}. {question.Question}");
            box.AddChild(title);

            // One answer per question; a pressed answer can be taken back.
            var group = new ButtonGroup();
            var buttons = new CheckBox[question.Answers.Length];

            for (var position = 0; position < question.Answers.Length; position++)
            {
                var row = new BoxContainer
                {
                    Orientation = LayoutOrientation.Horizontal,
                    HorizontalExpand = true,
                    Margin = new Thickness(8, 2, 0, 0),
                };

                var button = new CheckBox { Group = group, VerticalAlignment = VAlignment.Top };
                button.OnToggled += _ => UpdateExamSubmit();
                buttons[position] = button;
                row.AddChild(button);

                // The answer is a wrapping label beside the button: a button's own text would not wrap.
                var answer = new RichTextLabel { HorizontalExpand = true };
                answer.SetMessage(question.Answers[position]);
                row.AddChild(answer);

                box.AddChild(row);
            }

            _examButtons.Add(buttons);
            ExamQuestionContainer.AddChild(box);
        }

        PopulateExam(_merits?.State);
        UpdateExamSubmit();
    }

    /// <summary>
    /// The position picked for each question, or null while a question has none.
    /// </summary>
    private byte[]? ExamChoices()
    {
        var chosen = new byte[_examButtons.Count];
        for (var i = 0; i < _examButtons.Count; i++)
        {
            var picked = Array.FindIndex(_examButtons[i], button => button.Pressed);
            if (picked < 0)
                return null;

            chosen[i] = (byte) picked;
        }

        return chosen;
    }

    private void UpdateExamSubmit()
    {
        ExamSubmitButton.Disabled = _examQuestions == null || ExamChoices() == null;
    }

    private void SubmitExam()
    {
        if (_merits == null || _examQuestions == null || ExamChoices() is not { } chosen)
            return;

        ExamSubmitButton.Disabled = true;
        _merits.SubmitExam(_runningExam, chosen);
    }

    private void OnExamResult(MeritExamResultEvent result)
    {
        ExamResultLabel.Visible = true;
        ExamResultLabel.SetMessage(result.Message);

        // The answer to another exam than the one on screen leaves that one as it is.
        if (_examQuestions != null && result.Exam != _runningExam)
            return;

        // A refused hand-in leaves the attempt on screen, and says why there; a refused start has none to leave.
        if (!result.Finished && _examQuestions != null)
        {
            ExamScreenResultLabel.Visible = true;
            ExamScreenResultLabel.SetMessage(result.Message);
            UpdateExamSubmit();
            return;
        }

        ExamScreenResultLabel.Visible = false;

        _examQuestions = null;
        _examButtons.Clear();
        ExamQuestionContainer.RemoveAllChildren();
        PopulateExam(_merits?.State);
    }

    #endregion

    /// <summary>
    /// One exam on the page: its name, what it asks, where the player stands and the button to sit it.
    /// </summary>
    public sealed class ExamRow : BoxContainer
    {
        public readonly string Exam;
        public readonly Label NameLabel;
        public readonly RichTextLabel IntroLabel;
        public readonly Label StatusLabel;
        /// <summary>
        /// The points still missing for the closest job that needs the exam.
        /// </summary>
        public readonly RichTextLabel MissingLabel;
        public readonly Button StartButton;
        public readonly RichTextLabel NeedLabel;

        /// <summary>
        /// The minutes of waiting the row last showed, so that it is only rewritten when they change.
        /// </summary>
        public int MinutesShown;

        public ExamRow(string exam)
        {
            Exam = exam;
            Orientation = LayoutOrientation.Vertical;
            HorizontalExpand = true;
            Margin = new Thickness(0, 8, 0, 0);

            NameLabel = new Label { StyleClasses = { "LabelKeyText" } };
            AddChild(NameLabel);
            IntroLabel = new RichTextLabel { HorizontalExpand = true };
            AddChild(IntroLabel);
            StatusLabel = new Label { Margin = new Thickness(0, 4, 0, 0) };
            AddChild(StatusLabel);
            MissingLabel = new RichTextLabel { HorizontalExpand = true, Visible = false };
            AddChild(MissingLabel);
            StartButton = new Button
            {
                Text = Loc.GetString("merits-exam-start"),
                HorizontalAlignment = HAlignment.Left,
                MinWidth = 160,
                Margin = new Thickness(0, 4, 0, 0),
            };
            AddChild(StartButton);
            NeedLabel = new RichTextLabel { HorizontalExpand = true, Margin = new Thickness(0, 4, 0, 0) };
            AddChild(NeedLabel);
        }
    }
}
