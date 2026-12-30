// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Roles;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._GraveShift.Lobby;

/// <summary>
/// The orange note under a job that the coming map does not have.
/// </summary>
public sealed class JobMapNoteLabel : RichTextLabel
{
    public readonly ProtoId<JobPrototype> Job;
    public readonly string Note;

    public JobMapNoteLabel(ProtoId<JobPrototype> job, string note)
    {
        Job = job;
        Note = note;
        HorizontalExpand = true;
        MaxWidth = 650;
        Margin = new Thickness(12, 0, 6, 3);
        StyleClasses.Add("LabelSubText");
        SetMessage(note, defaultColor: Color.FromHex("#E8A33D"));
    }
}
