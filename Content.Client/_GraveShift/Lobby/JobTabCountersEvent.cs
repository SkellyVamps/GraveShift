// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Client.UserInterface.Controls;

namespace Content.Client._GraveShift.Lobby;

/// <summary>
/// Client-local: the job tab of the character editor is rebuilding its job list and offers the row above it
/// to be filled. Whoever subscribes puts the standing points of the player there. It lives in this assembly
/// because it carries a control and the editor cannot see the code that fills it.
/// </summary>
[ByRefEvent]
public readonly record struct JobTabCountersEvent(BoxContainer Row);
