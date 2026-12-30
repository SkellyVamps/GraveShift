// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Client.UserInterface;

namespace Content.Client._GraveShift.Lobby;

/// <summary>
/// Asks for no more than its own minimum size, whatever is in it. What is in it gets the room that the other controls leave.
/// </summary>
public sealed class RemainingRoom : Control
{
    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        base.MeasureOverride(availableSize);
        return Vector2.Zero;
    }
}
