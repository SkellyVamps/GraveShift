// SPDX-License-Identifier: MIT

namespace Content.Shared.Weapons.Ranged.Events;

/// <summary>
///     Raised directed on the gun entity when ammo is shot to calculate its spread.
///     GraveShift: then also on the shooter, unless the gun shoots by itself.
/// </summary>
/// <param name="Spread">The spread of the ammo, can be changed by handlers.</param>
/// <param name="Gun">GraveShift: the gun that shoots.</param>
/// <param name="User">GraveShift: who shoots, the mech for mech guns.</param>
[ByRefEvent]
public record struct GunGetAmmoSpreadEvent(Angle Spread, EntityUid Gun, EntityUid? User); // GraveShift - gun and shooter
