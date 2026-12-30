// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Goobstation.Common._GraveShift.StatusEffects;

/// <summary>
/// Put on a status effect that only affects entities which name it in <see cref="StatusEffectReceiverComponent.Allowed"/>.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class AllowListStatusEffectComponent : Component;
