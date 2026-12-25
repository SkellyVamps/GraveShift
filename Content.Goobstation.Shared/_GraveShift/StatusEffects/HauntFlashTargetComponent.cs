// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Goobstation.Shared._GraveShift.StatusEffects;

/// <summary>
/// Marks an entity that a wraith's Haunt flashes: one that has had any status effect other than those based on
/// <c>GraveShiftStatusEffectBase</c>. It stays after the effect has ended.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class HauntFlashTargetComponent : Component;
