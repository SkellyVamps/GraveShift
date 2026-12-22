// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Goobstation.Client._GraveShift.Merits;

/// <summary>
/// The service record as a window of its own, for players without a PDA (the lobby, ghosts, the station AI).
/// </summary>
public sealed class MeritRecordWindow : DefaultWindow
{
    public MeritRecordWindow()
    {
        Title = Loc.GetString("merits-window-title");
        MinSize = new Vector2(420, 360);
        SetSize = new Vector2(520, 520);
        Resizable = true;

        Contents.AddChild(new MeritRecordControl());
    }
}
