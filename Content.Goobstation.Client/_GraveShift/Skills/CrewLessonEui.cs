// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Eui;
using Content.Goobstation.Shared._GraveShift.Skills;
using Content.Shared.Eui;
using JetBrains.Annotations;
using Robust.Client.Graphics;

namespace Content.Goobstation.Client._GraveShift.Skills;

/// <summary>
/// Asks the player whether they want the lesson somebody offers. Closing the window refuses.
/// </summary>
[UsedImplicitly]
public sealed class CrewLessonEui : BaseEui
{
    public readonly CrewLessonWindow Window = new();

    // One answer only, and none when the server closes the window.
    private bool _over;

    public CrewLessonEui()
    {
        Window.Accept.OnPressed += _ => Answer(CrewLessonAnswer.Accept);
        Window.Refuse.OnPressed += _ => Answer(CrewLessonAnswer.Refuse);
        Window.RefuseAll.OnPressed += _ => Answer(CrewLessonAnswer.RefuseAll);
        Window.OnClose += () => Answer(CrewLessonAnswer.Refuse);
    }

    private void Answer(CrewLessonAnswer answer)
    {
        if (_over)
            return;

        _over = true;
        SendMessage(new CrewLessonAnswerMessage(answer));
        Window.Close();
    }

    public override void Opened()
    {
        base.Opened();
        IoCManager.Resolve<IClyde>().RequestWindowAttention();
        Window.OpenCentered();
    }

    public override void HandleState(EuiStateBase state)
    {
        base.HandleState(state);

        if (state is CrewLessonEuiState lesson)
            Window.Show(lesson);
    }

    public override void Closed()
    {
        base.Closed();
        _over = true;
        Window.Close();
    }
}
