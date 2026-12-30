// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared._GraveShift.Skills;
using Content.Server.EUI;
using Content.Shared.Eui;

namespace Content.Goobstation.Server._GraveShift.Skills;

/// <summary>
/// The window that asks a pupil whether they want a lesson. Closing it, or leaving the game, refuses.
/// </summary>
public sealed class CrewLessonEui(CrewSkillsSystem skills, EntityUid pupil, CrewLessonEuiState state) : BaseEui
{
    public override void Opened()
    {
        base.Opened();
        StateDirty();
    }

    public override EuiStateBase GetNewState()
    {
        return state;
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);

        if (!IsShutDown && msg is CrewLessonAnswerMessage message)
            skills.AnswerFromWindow(pupil, this, message.Answer);
    }

    public override void Closed()
    {
        base.Closed();
        skills.WindowClosed(pupil, this);
    }
}
