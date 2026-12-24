// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Roles;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._GraveShift.Lobby;

/// <summary>
/// The note under a job in the character editor, wrapped over as many lines as it needs.
/// </summary>
public sealed class JobPointNoteLabel : RichTextLabel
{
    public readonly ProtoId<JobPrototype> Job;
    public readonly string Note;

    public JobPointNoteLabel(ProtoId<JobPrototype> job, string note)
    {
        Job = job;
        Note = note;
        HorizontalExpand = true;
        MaxWidth = 650;
        Margin = new Thickness(12, 0, 6, 3);
        StyleClasses.Add("LabelSubText");
        SetMessage(note);
    }
}
