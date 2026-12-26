// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.CCVar;
using Content.Shared._vg.TileMovement;
using Content.Shared.Emag.Systems;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.Equipment.Components;
using Content.Shared.Vehicle.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Configuration;

namespace Content.Shared.Mech.Systems;

/// <summary>
/// What Goob's mechs have on top of official's.
/// </summary>
public abstract partial class MechSystem
{
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private IConfigurationManager _config = default!;

    private bool _canUseMechGunOutside;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_config, GoobCVars.MechGunOutsideMech, value => _canUseMechGunOutside = value, true);
    }

    /// <summary>
    /// GraveShift - Finds the mech that somebody pilots.
    /// </summary>
    public bool TryGetMech(EntityUid pilot, out EntityUid mech)
    {
        mech = default;
        if (!TryComp<VehicleOperatorComponent>(pilot, out var operatorComp)
            || operatorComp.Vehicle is not { } vehicle
            || !HasComp<MechComponent>(vehicle))
            return false;

        mech = vehicle;
        return true;
    }

    private void CopyTileMovement(EntityUid mech, EntityUid pilot)
    {
        if (HasComp<TileMovementComponent>(pilot))
            EnsureComp<TileMovementComponent>(mech);
    }

    [SubscribeLocalEvent]
    private void OnEmagged(Entity<MechComponent> ent, ref GotEmaggedEvent args)
    {
        if (!ent.Comp.BreakOnEmag || !_emag.CompareFlag(args.Type, EmagType.Interaction))
            return;

        args.Handled = true;
        ent.Comp.EquipmentWhitelist = null;
        Dirty(ent);
    }

    /// <summary>
    /// Mech guns fire only from a mech, unless the setting allows it, and are charged from its battery.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnShotAttempted(Entity<MechEquipmentComponent> ent, ref ShotAttemptedEvent args)
    {
        // The place and not the owner, which clients do not know.
        if (!HasComp<MechComponent>(Transform(ent).ParentUid))
        {
            if (!_canUseMechGunOutside)
                args.Cancel();
            return;
        }

        RaiseLocalEvent(ent, new HandleMechEquipmentBatteryEvent());
    }
}

/// <summary>
/// Raised on a mech gun when somebody tries to fire it, so that it can take charge from the battery of the mech.
/// </summary>
public sealed class HandleMechEquipmentBatteryEvent : EntityEventArgs;
