// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Goobstation.Client._GraveShift.Merits;

/// <summary>
/// One department of the tile grid: the badge on top, the department name, the points. A counter at the
/// maximum is drawn in green. The border is the department's own colour.
/// </summary>
public sealed class StandingTile : PanelContainer
{
    public readonly string Department;
    public readonly TextureRect Badge;
    public readonly Label NameLabel;
    public readonly Label PointsLabel;

    /// <summary>
    /// Whether the counter is at the maximum.
    /// </summary>
    public bool AtMax { get; private set; }

    public StandingTile(MeritClientSystem merits, string department)
    {
        Department = department;
        HorizontalExpand = true;
        PanelOverride = StandingUi.Box(StandingUi.PanelBack, merits.DepartmentColor(department), margin: 4);
        ToolTip = merits.DepartmentName(department);

        var box = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
        };
        AddChild(box);

        Badge = StandingUi.Picture(merits.BadgeTexture(department), 32);
        Badge.HorizontalAlignment = HAlignment.Center;
        box.AddChild(Badge);

        NameLabel = new Label
        {
            Text = merits.DepartmentName(department),
            StyleClasses = { "LabelSubText" },
            ClipText = true,
            Align = Label.AlignMode.Center,
            HorizontalExpand = true,
        };
        box.AddChild(NameLabel);

        PointsLabel = new Label
        {
            Text = "0",
            Align = Label.AlignMode.Center,
            HorizontalExpand = true,
        };
        box.AddChild(PointsLabel);
    }

    public void Set(int points, int max)
    {
        AtMax = max > 0 && points >= max;
        PointsLabel.Text = points.ToString();
        PointsLabel.FontColorOverride = AtMax ? StandingUi.Good : null;
    }
}

/// <summary>
/// One department of the row above the job list in the character editor: the badge, the short name and the
/// points. A counter at the maximum is green and marked.
/// </summary>
public sealed class StandingLobbyChip : PanelContainer
{
    public readonly string Department;
    public readonly Label TagLabel;
    public readonly Label PointsLabel;
    public readonly Label MaxLabel;
    public readonly bool AtMax;

    public StandingLobbyChip(MeritClientSystem merits, string department, int points, int max)
    {
        Department = department;
        AtMax = max > 0 && points >= max;
        HorizontalExpand = true;
        PanelOverride = StandingUi.Box(StandingUi.PanelBack, merits.DepartmentColor(department), margin: 3);
        ToolTip = Loc.GetString("merits-lobby-chip-tooltip",
            ("department", merits.DepartmentName(department)),
            ("points", points),
            ("max", max));

        var box = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            HorizontalAlignment = HAlignment.Center,
            SeparationOverride = 4,
        };
        AddChild(box);

        box.AddChild(StandingUi.Picture(merits.BadgeTexture(department), 20));

        TagLabel = new Label { Text = merits.DepartmentTag(department), StyleClasses = { "LabelSubText" } };
        box.AddChild(TagLabel);

        PointsLabel = new Label { Text = points.ToString() };
        box.AddChild(PointsLabel);

        MaxLabel = new Label { Text = Loc.GetString("merits-lobby-chip-max"), Visible = AtMax };
        box.AddChild(MaxLabel);

        if (!AtMax)
            return;

        PointsLabel.FontColorOverride = StandingUi.Good;
        MaxLabel.FontColorOverride = StandingUi.Good;
    }
}

/// <summary>
/// One row of the crew ledger's list: the points in the department it is listed under, the job in brackets,
/// the job icon, the name, and the "profile" link on the right.
/// </summary>
public sealed class StandingLedgerRow : BoxContainer
{
    /// <summary>
    /// The roster token of the crew member, null for the viewer's own row.
    /// </summary>
    public readonly int? Token;

    public readonly string Department;
    public readonly Label PointsLabel;
    public readonly Label JobLabel;
    public readonly Label NameLabel;
    public readonly Button ProfileButton;

    public bool Own => Token == null;

    public StandingLedgerRow(
        MeritClientSystem merits,
        int? token,
        string department,
        string name,
        string job,
        string? movedFrom,
        int? points)
    {
        Token = token;
        Department = department;
        Orientation = LayoutOrientation.Horizontal;
        HorizontalExpand = true;
        SeparationOverride = 4;

        PointsLabel = new Label
        {
            Text = points?.ToString() ?? Loc.GetString("merits-ledger-points-unknown"),
            MinWidth = 30,
            Align = Label.AlignMode.Right,
        };
        AddChild(PointsLabel);

        JobLabel = new Label
        {
            Text = Loc.GetString("merits-ledger-row-job", ("job", merits.JobName(job))),
            // Never clipped: a clipped label asks for no width and would get none beside the name.
            StyleClasses = { "LabelSubText" },
        };
        if (movedFrom != null)
            JobLabel.ToolTip = Loc.GetString("merits-issue-roster-moved", ("home", merits.JobName(movedFrom)));
        AddChild(JobLabel);

        AddChild(StandingUi.Picture(merits.JobIconTexture(job), 16));

        NameLabel = new Label
        {
            Text = Own ? Loc.GetString("merits-ledger-row-own", ("name", name)) : name,
            ClipText = true,
            HorizontalExpand = true,
        };
        if (Own)
            NameLabel.FontColorOverride = StandingUi.Ledger;
        AddChild(NameLabel);

        ProfileButton = new Button
        {
            Text = Loc.GetString(Own ? "merits-ledger-row-own-link" : "merits-ledger-row-link"),
        };
        AddChild(ProfileButton);
    }
}
