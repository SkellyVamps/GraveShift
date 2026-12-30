// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Goobstation.Shared._GraveShift.Merits;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Client._GraveShift.Merits;

/// <summary>
/// One department line of the header block.
/// </summary>
/// <param name="Net">What the running round has moved the counter by. Shown on the right unless <paramref name="Change"/>.</param>
/// <param name="Change">Whether the line ends in a "change" link in place of the round's net change.</param>
public sealed record StandingHeaderLine(string Department, int Points, int Net, bool Change);

/// <summary>
/// What the header block shows.
/// </summary>
/// <param name="Portrait">The body to draw, null for the placeholder.</param>
/// <param name="Job">The job held, null for someone who is not on shift.</param>
/// <param name="MovedFrom">The job the person joined as when they were moved to another one.</param>
/// <param name="Note">A line under the name, for a record that has no department line. Null for none.</param>
public sealed record StandingHeaderData(
    string Name,
    EntityUid? Portrait,
    string? Job,
    string? MovedFrom,
    int RoundsWorked,
    List<StandingHeaderLine> Lines,
    int Max,
    string? Note);

/// <summary>
/// The header block of a record: the portrait on the left; to its right the name, a line per department
/// with its points, the job with the rounds worked in it, and the hint that names the next job the points
/// unlock. The service record and the profile of the crew ledger both use it.
/// </summary>
public sealed class StandingHeader : PanelContainer
{
    /// <summary>
    /// One department line as it is on screen.
    /// </summary>
    public sealed record Row(string Department, Label Points, Label? Net, Button? Change);

    private readonly MeritClientSystem? _merits;
    private readonly IPrototypeManager _prototypes;

    public readonly SpriteView Portrait;
    public readonly TextureRect Placeholder;
    public readonly Label NameLabel;
    public readonly Label NoteLabel;
    public readonly BoxContainer LineContainer;
    public readonly Label JobLabel;
    public readonly Label RoundsLabel;
    public readonly Label HintLabel;
    public readonly Label HintValueLabel;

    /// <summary>
    /// The department lines on screen, in their order.
    /// </summary>
    public readonly List<Row> Rows = new();

    /// <summary>
    /// Raised with the department of a "change" link that was pressed.
    /// </summary>
    public event Action<string>? ChangePressed;

    public StandingHeader(MeritClientSystem? merits)
    {
        _merits = merits;
        _prototypes = IoCManager.Resolve<IPrototypeManager>();

        HorizontalExpand = true;
        PanelOverride = StandingUi.Box(StandingUi.PanelBack, StandingUi.PanelBorder);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 8,
        };
        AddChild(root);

        // The portrait, or the placeholder in the same space.
        var picture = new Control
        {
            SetSize = new Vector2(64, 64),
            VerticalAlignment = VAlignment.Center,
        };
        Portrait = new SpriteView
        {
            SetSize = new Vector2(64, 64),
            Scale = new Vector2(2, 2),
            OverrideDirection = Direction.South,
            MouseFilter = MouseFilterMode.Ignore,
            Visible = false,
        };
        Placeholder = StandingUi.Picture(null, 48);
        Placeholder.HorizontalAlignment = HAlignment.Center;
        picture.AddChild(Portrait);
        picture.AddChild(Placeholder);
        root.AddChild(picture);

        var rows = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
        };
        root.AddChild(rows);

        NameLabel = new Label { StyleClasses = { "LabelHeading" }, ClipText = true, HorizontalExpand = true };
        rows.AddChild(NameLabel);

        NoteLabel = new Label { StyleClasses = { "LabelSubText" }, ClipText = true, HorizontalExpand = true, Visible = false };
        rows.AddChild(NoteLabel);

        LineContainer = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
        };
        rows.AddChild(LineContainer);

        var job = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, HorizontalExpand = true };
        JobLabel = new Label { ClipText = true, HorizontalExpand = true };
        RoundsLabel = new Label { StyleClasses = { "LabelSubText" } };
        job.AddChild(JobLabel);
        job.AddChild(RoundsLabel);
        rows.AddChild(job);

        var hint = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, HorizontalExpand = true };
        HintLabel = new Label { StyleClasses = { "LabelSubText" }, ClipText = true, HorizontalExpand = true };
        HintValueLabel = new Label { StyleClasses = { "LabelSubText" } };
        hint.AddChild(HintLabel);
        hint.AddChild(HintValueLabel);
        rows.AddChild(hint);
    }

    /// <summary>
    /// Shows a record's header. Null empties the block.
    /// </summary>
    public void Set(StandingHeaderData? data)
    {
        LineContainer.RemoveAllChildren();
        Rows.Clear();

        if (data == null || _merits == null)
        {
            Portrait.SetEntity(null);
            Portrait.Visible = false;
            Placeholder.Texture = null;
            NameLabel.Text = string.Empty;
            NoteLabel.Visible = false;
            JobLabel.Text = string.Empty;
            RoundsLabel.Text = string.Empty;
            HintLabel.Text = string.Empty;
            HintValueLabel.Text = string.Empty;
            return;
        }

        Portrait.SetEntity(data.Portrait);
        Portrait.Visible = data.Portrait != null;
        Placeholder.Visible = data.Portrait == null;
        Placeholder.Texture = _merits.JobIconTexture(data.Job);

        NameLabel.Text = data.Name;

        NoteLabel.Visible = data.Note != null;
        NoteLabel.Text = data.Note ?? string.Empty;

        foreach (var line in data.Lines)
        {
            var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, HorizontalExpand = true };

            var points = new Label
            {
                Text = Loc.GetString("merits-header-points",
                    ("department", _merits.DepartmentName(line.Department)),
                    ("points", line.Points)),
                ClipText = true,
                HorizontalExpand = true,
            };
            if (data.Max > 0 && line.Points >= data.Max)
                points.FontColorOverride = StandingUi.Good;
            row.AddChild(points);

            Label? net = null;
            Button? change = null;

            if (line.Change)
            {
                var department = line.Department;
                change = new Button { Text = Loc.GetString("merits-header-change") };
                change.OnPressed += _ => ChangePressed?.Invoke(department);
                row.AddChild(change);
            }
            else
            {
                // Blank when the round has moved nothing.
                net = new Label
                {
                    Text = line.Net == 0 ? string.Empty : StandingUi.Signed(line.Net),
                    FontColorOverride = StandingUi.SignColor(line.Net),
                };
                row.AddChild(net);
            }

            LineContainer.AddChild(row);
            Rows.Add(new Row(line.Department, points, net, change));
        }

        if (data.Job is { } job)
        {
            JobLabel.Text = data.MovedFrom is { } home
                ? Loc.GetString("merits-header-job-moved", ("job", _merits.JobName(job)), ("home", _merits.JobName(home)))
                : _merits.JobName(job);
            RoundsLabel.Text = Loc.GetString("merits-header-rounds", ("rounds", data.RoundsWorked));
        }
        else
        {
            JobLabel.Text = Loc.GetString("merits-header-no-job");
            RoundsLabel.Text = string.Empty;
        }

        SetHint(data);
    }

    /// <summary>
    /// The two-part hint: the next job the first department line's points unlock on the left and
    /// "current / needed" on the right, or one of the three sentences that say there is none.
    /// </summary>
    private void SetHint(StandingHeaderData data)
    {
        HintLabel.Text = string.Empty;
        HintValueLabel.Text = string.Empty;

        if (_merits == null || data.Lines.Count == 0 || !_prototypes.TryIndex(MeritMath.Rules, out var rules))
            return;

        var line = data.Lines[0];
        var hint = StandingMath.NextUnlock(MeritMath.GateList(rules), line.Department, line.Points, data.Max);

        switch (hint.Kind)
        {
            case StandingHintKind.NextJob:
                HintLabel.Text = Loc.GetString("merits-header-hint-next", ("job", _merits.JobName(hint.Job ?? string.Empty)));
                HintValueLabel.Text = Loc.GetString("merits-header-hint-progress", ("have", line.Points), ("need", hint.Needed));
                break;
            case StandingHintKind.MaximumReached:
                HintLabel.Text = Loc.GetString("merits-hint-max");
                break;
            case StandingHintKind.NothingFurther:
                HintLabel.Text = Loc.GetString("merits-hint-nothing");
                break;
            default:
                HintLabel.Text = Loc.GetString("merits-hint-none");
                break;
        }
    }
}
