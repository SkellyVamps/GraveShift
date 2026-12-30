// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Goobstation.Shared._GraveShift.Skills;

/// <summary>
/// Marks the controls of an engine. Someone Unfamiliar with Station Systems is warned first, and opens the window with a
/// second press.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CrewSkillEngineControlsComponent : Component;
