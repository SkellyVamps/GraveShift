// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Client._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Skills;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Goobstation.Client._GraveShift.Skills;

/// <summary>
/// The offer of a lesson with the three answers a pupil has.
/// </summary>
public sealed class CrewLessonWindow : DefaultWindow
{
    private readonly RichTextLabel _question = new() { HorizontalAlignment = HAlignment.Left, MaxWidth = 380 };
    private readonly RichTextLabel _details = new() { HorizontalAlignment = HAlignment.Left, MaxWidth = 380, Margin = new Thickness(0, 6, 0, 10) };

    // Off until the server has said what the offer is.
    public readonly Button Accept = new() { Text = Loc.GetString("crew-skills-lesson-accept"), Disabled = true };
    public readonly Button Refuse = new() { Text = Loc.GetString("crew-skills-lesson-refuse") };
    public readonly Button RefuseAll = new() { Text = Loc.GetString("crew-skills-lesson-refuse-all") };

    public CrewLessonWindow()
    {
        Title = Loc.GetString("crew-skills-lesson-title");

        ContentsContainer.AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(6),
            Children =
            {
                _question,
                _details,
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    SeparationOverride = 6,
                    Children = { Accept, Refuse, RefuseAll },
                },
            },
        });
    }

    public void Show(CrewLessonEuiState state)
    {
        // The name of the teacher is not read as markup.
        _question.SetMessage(FormattedMessage.FromUnformatted(state.Question), defaultColor: Color.White);
        _details.SetMessage(FormattedMessage.FromUnformatted(state.Details), defaultColor: StandingUi.Dim);
        Accept.Disabled = !state.CanAccept;
    }
}
