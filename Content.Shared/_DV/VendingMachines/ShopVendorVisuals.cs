// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared._DV.VendingMachines;

// GraveShift - official's vending machine refactor (#44896) removed the shared VendingMachineVisuals appearance data
// (vending machines use component states now), so shop vendors get their own copy.

[Serializable, NetSerializable]
public enum ShopVendorVisuals : byte
{
    VisualState
}

[Serializable, NetSerializable]
public enum ShopVendorVisualState : byte
{
    Normal,
    Off,
    Broken,
    Eject,
    Deny
}
