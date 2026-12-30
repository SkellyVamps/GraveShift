// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Body.Systems;
using Robust.Shared.GameStates;

namespace Content.Shared._GraveShift.Body.Components;

/// <summary>
/// Which slot of its parent limb something is in. Official's bodies only know which limb it belongs to.
/// Means nothing while it has no parent.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedBodySystem))]
public sealed partial class BodySlotComponent : Component
{
    [DataField, AutoNetworkedField]
    public string Slot = string.Empty;

    /// <summary>
    /// Limbs and organs have slots of their own, which may have the same names.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Organ;
}
