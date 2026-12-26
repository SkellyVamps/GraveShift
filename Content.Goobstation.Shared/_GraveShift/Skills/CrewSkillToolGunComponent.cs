// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Goobstation.Shared._GraveShift.Skills;

/// <summary>
/// Marks something that shoots but is not a real gun: a mining tool, a grappling gun, a syringe gun, a toy, a wand.
/// Marksmanship says nothing about it, so it shoots the same for everyone.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CrewSkillToolGunComponent : Component
{
    /// <summary>
    /// Off for a real gun that is based on a marked one, because a prototype cannot drop a component of its parent.
    /// </summary>
    [DataField]
    public bool Exempt = true;
}
