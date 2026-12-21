// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Revolutionary;
using Content.Shared.StatusIcon;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.Mindshield.Components;

/// <summary>
/// This component, on a clothing item, on an implant or on an entity, prevents "mind control". This means that you won't be convertable to the revolution, for instance.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState] //Goobstation - AutoGenerateComponentState
[Access(typeof(MindShieldSystem), typeof(SharedRevolutionarySystem))] // Goobstation - revs can break mindshields
public sealed partial class MindShieldComponent : Component
{
    // Goobstation - kept from the pre-refactor component; official now uses MindShieldSystem.StatusIcon
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public ProtoId<SecurityIconPrototype> MindShieldStatusIcon = "MindShieldIcon";

    // Goobstation - revs update
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public ProtoId<SecurityIconPrototype> MindShieldBrokenStatusIcon = "MindShieldBrokenIcon";

    // Goobstation - uses to show headrevs with disabled ability
    [DataField, AutoNetworkedField]
    public bool Broken = false;
}
