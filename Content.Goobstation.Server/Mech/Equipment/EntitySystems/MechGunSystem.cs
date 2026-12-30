// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Mech.Systems;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.Equipment.Components;
using Content.Shared.Mech.Systems;
using Content.Shared.Power.Components;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.Goobstation.Server.Mech.Equipment.EntitySystems;
public sealed partial class MechGunSystem : EntitySystem
{
    [Dependency] private ServerMechSystem _mech = default!;
    [Dependency] private BatterySystem _battery = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MechEquipmentComponent, HandleMechEquipmentBatteryEvent>(OnHandleMechEquipmentBattery);
        SubscribeLocalEvent<BatteryAmmoProviderComponent, CheckMechWeaponBatteryEvent>(OnCheckBattery);
    }

    private void OnHandleMechEquipmentBattery(EntityUid uid, MechEquipmentComponent component, HandleMechEquipmentBatteryEvent args)
    {
        if (!component.EquipmentOwner.HasValue)
            return;

        if (!HasComp<MechComponent>(component.EquipmentOwner.Value))
            return;

        if (TryComp<BatteryComponent>(uid, out var battery))
        {
            var ev = new CheckMechWeaponBatteryEvent(battery);
            RaiseLocalEvent(uid, ref ev);

            if (ev.Cancelled)
                return;

            ChargeGunBattery(uid, battery);
        }
    }

    private void OnCheckBattery(EntityUid uid, BatteryAmmoProviderComponent component, ref CheckMechWeaponBatteryEvent args)
    {
        if (_battery.GetBatteryCharge((uid, args.Battery)) > component.FireCost) // GraveShift - current charge
            args.Cancelled = true;
    }

    private void ChargeGunBattery(EntityUid uid, BatteryComponent component)
    {
        if (!TryComp<MechEquipmentComponent>(uid, out var mechEquipment) || !mechEquipment.EquipmentOwner.HasValue)
            return;

        var maxCharge = component.MaxCharge;
        var currentCharge = _battery.GetBatteryCharge((uid, component)); // GraveShift - current charge

        var chargeDelta = maxCharge - currentCharge;

        // TODO: The battery charge of the mech would be spent directly when fired.
        if (chargeDelta <= 0)
            return;

        if (!_mech.TryUseEnergy(mechEquipment.EquipmentOwner.Value, chargeDelta))
            return;

        _battery.SetCharge(uid, component.MaxCharge);
    }
}

[ByRefEvent]
public record struct CheckMechWeaponBatteryEvent(BatteryComponent Battery, bool Cancelled = false);
