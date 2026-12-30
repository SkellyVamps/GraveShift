// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;
using Content.Shared.Inventory;

namespace Content.Shared.Storage.Components;

/// <summary>
/// Applies an ongoing pickup area around the attached entity.
/// </summary>
[RegisterComponent, NetworkedComponent]
[AutoGenerateComponentState]
[AutoGenerateComponentPause]
public sealed partial class MagnetPickupComponent : Component
{
    [ViewVariables(VVAccess.ReadWrite), DataField("nextScan")]
    [AutoPausedField]
    [AutoNetworkedField]
    public TimeSpan NextScan = TimeSpan.Zero;

    /// <summary>
    /// If true, ignores SlotFlags and can magnet pickup on hands/ground.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite), DataField]
    [AutoNetworkedField]
    public bool ForcePickup = true;

    // GraveShift - official's cyborg magnet options. SlotFlags defaults to null here (Goob uses ForcePickup instead of a slot requirement).
    /// <summary>
    /// What container slot the magnet needs to be in to work. Null means no slot requirement.
    /// </summary>
    [DataField]
    public SlotFlags? SlotFlags;

    /// <summary>
    /// If true, the magnet only works while held in the holder's active hand (cyborg modules).
    /// </summary>
    [DataField]
    public bool RequireActiveHand;

    [ViewVariables(VVAccess.ReadWrite), DataField("range")]
    public float Range = 1f;
}
