// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Damage.Components;
using Content.Shared.Emp;
using Content.Shared.Item.ItemToggle;

namespace Content.Shared._Shitcode.Weapons.Misc;

/// <summary>
/// Goob - EMP turns stun weapons (batons, prods...) off.
/// Was on Goob's StunbatonComponent before official split it into generic components (#44870).
/// </summary>
public sealed partial class StunWeaponEmpSystem : EntitySystem
{
    [Dependency] private ItemToggleSystem _itemToggle = default!;

    [SubscribeLocalEvent]
    private void OnEmp(Entity<StaminaDamageOnHitRequiresToggleComponent> ent, ref EmpPulseEvent args)
    {
        args.Affected = true;
        args.Disabled = true;
        _itemToggle.TryDeactivate(ent.Owner);
    }
}
