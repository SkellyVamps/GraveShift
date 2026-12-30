// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared._GraveShift.Merits;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Goobstation.Client._GraveShift.Merits;

/// <summary>
/// One entry of a history, two lines. Line one: the signed amount in green or red, the short tag of the
/// department, the author's job icon and name, and on the right "this round" or the round number. Line two:
/// the reason in italics. A job change has no amount and reads "old job to new job". An entry that no longer
/// counts is dimmed and says why.
/// </summary>
public sealed class StandingHistoryEntry : BoxContainer
{
    public readonly MeritEntryData Entry;
    public readonly Label AmountLabel;
    public readonly Label TagLabel;
    public readonly TextureRect AuthorIcon;
    public readonly Label AuthorLabel;
    public readonly Label StateLabel;
    public readonly Label RoundLabel;
    public readonly RichTextLabel ReasonLabel;

    /// <summary>
    /// The "overturn" link. Null when the viewer may not overturn this entry.
    /// </summary>
    public readonly Button? OverturnButton;

    /// <summary>
    /// Whether the entry is drawn dimmed: it was overturned, undone or voided.
    /// </summary>
    public bool Dimmed => Entry.Status != StandingChangeStatus.Applied;

    /// <param name="roundId">The running round, 0 when none.</param>
    /// <param name="overturnsLeft">
    /// How many decisions the viewer may still overturn; null when this history offers no overturn links.
    /// </param>
    public StandingHistoryEntry(
        MeritClientSystem merits,
        MeritEntryData entry,
        int roundId,
        int? overturnsLeft = null,
        Action<int>? overturn = null)
    {
        Entry = entry;
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        Margin = new Thickness(0, 0, 0, 6);

        if (Dimmed)
            Modulate = StandingUi.Dim;

        var first = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 4,
        };
        AddChild(first);

        var moves = entry.Kind is not (StandingChangeKind.Overturn or StandingChangeKind.JobChange or StandingChangeKind.AuditReport);

        AmountLabel = new Label
        {
            Text = moves ? StandingUi.Signed(entry.Applied) : string.Empty,
            FontColorOverride = moves ? StandingUi.SignColor(entry.Applied == 0 ? entry.Amount : entry.Applied) : null,
            MinWidth = 26,
            Align = Label.AlignMode.Right,
            Visible = moves,
        };
        first.AddChild(AmountLabel);

        // What was asked for, when the limits of the counter cut it.
        if (moves && entry.Kind != StandingChangeKind.Admin && entry.Applied != entry.Amount)
            AmountLabel.ToolTip = Loc.GetString("merits-history-asked", ("asked", StandingUi.Signed(entry.Amount)));

        TagLabel = new Label
        {
            Text = merits.DepartmentTag(entry.Department),
            FontColorOverride = merits.DepartmentColor(entry.Department),
            ToolTip = merits.DepartmentName(entry.Department),
        };
        first.AddChild(TagLabel);

        var job = entry.AuthorJob == null ? string.Empty : merits.JobName(entry.AuthorJob);
        var name = entry.AuthorName ?? string.Empty;

        // Central Command for an audit and for a row without an author; the administrators' own icon for
        // a correction; the icon of the author's job otherwise.
        var central = entry.Kind is StandingChangeKind.Audit or StandingChangeKind.AuditReport
                      || entry.Kind != StandingChangeKind.Admin && entry.AuthorName == null && entry.Kind != StandingChangeKind.JobChange;

        AuthorIcon = StandingUi.Picture(
            entry.Kind == StandingChangeKind.Admin
                ? merits.IconTexture(MeritClientSystem.AdminIcon)
                : central
                    ? merits.IconTexture(MeritClientSystem.CentralCommandIcon)
                    : merits.JobIconTexture(entry.AuthorJob),
            16);
        first.AddChild(AuthorIcon);

        var from = entry.JobFrom == null ? string.Empty : merits.JobName(entry.JobFrom);
        var to = entry.JobTo == null ? string.Empty : merits.JobName(entry.JobTo);

        AuthorLabel = new Label
        {
            // A name is text a player chose and is never read as markup: plain labels throughout.
            Text = entry.Kind switch
            {
                StandingChangeKind.Admin => Loc.GetString("merits-history-giver-admin"),
                StandingChangeKind.Audit => Loc.GetString("merits-history-giver-audit", ("name", name)),
                StandingChangeKind.AuditReport => Loc.GetString("merits-history-report", ("name", name)),
                StandingChangeKind.Overturn => Loc.GetString("merits-history-overturn", ("name", name), ("job", job)),
                StandingChangeKind.JobChange => Loc.GetString(
                    entry.AuthorJob == null ? "merits-history-jobchange-console" : "merits-history-jobchange",
                    ("from", from),
                    ("to", to),
                    ("name", name),
                    ("job", job)),
                _ when entry.AuthorName == null => Loc.GetString("merits-history-giver-admin"),
                _ => name,
            },
            ToolTip = string.IsNullOrEmpty(job) ? null : job,
            ClipText = true,
            HorizontalExpand = true,
        };
        first.AddChild(AuthorLabel);

        StateLabel = new Label
        {
            Text = Dimmed ? StateText(entry.Status) : string.Empty,
            StyleClasses = { "LabelSubText" },
            Visible = Dimmed,
        };
        first.AddChild(StateLabel);

        RoundLabel = new Label
        {
            Text = roundId != 0 && entry.RoundId == roundId
                ? Loc.GetString("merits-history-round-now")
                : Loc.GetString("merits-history-round", ("round", entry.RoundId)),
            StyleClasses = { "LabelSubText" },
        };
        first.AddChild(RoundLabel);

        // The reason in italics. It is added as plain text, so nothing a player wrote is read as markup.
        ReasonLabel = new RichTextLabel
        {
            HorizontalExpand = true,
            Margin = new Thickness(30, 0, 0, 0),
            Visible = !string.IsNullOrEmpty(entry.Reason),
        };
        var reason = new FormattedMessage();
        reason.PushTag(new MarkupNode("italic", null, null));
        reason.AddText(entry.Reason ?? string.Empty);
        reason.Pop();
        ReasonLabel.SetMessage(reason);
        AddChild(ReasonLabel);

        if (overturnsLeft is not { } left || entry.Handle == 0 || overturn == null)
            return;

        var handle = entry.Handle;
        OverturnButton = new Button
        {
            Text = Loc.GetString("merits-overturn-link", ("left", left)),
            HorizontalAlignment = HAlignment.Left,
            Margin = new Thickness(30, 2, 0, 0),
        };
        OverturnButton.OnPressed += _ => overturn(handle);
        AddChild(OverturnButton);
    }

    public static string StateText(StandingChangeStatus status)
    {
        return status switch
        {
            StandingChangeStatus.Overturned => Loc.GetString("merits-state-overturned"),
            StandingChangeStatus.Undone => Loc.GetString("merits-state-undone"),
            _ => Loc.GetString("merits-state-voided"),
        };
    }
}
