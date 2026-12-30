// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Popups;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Power;
using Content.Shared.Power.Components;
using Content.Shared.PowerCell;
using Content.Shared.PowerCell.Components;
using Robust.Shared.Timing; // GraveShift

namespace Content.Server._White.Blocking;

public sealed class RechargeableBlockingSystem : EntitySystem
{
    [Dependency] private readonly BatterySystem _battery = default!;
    [Dependency] private readonly ItemToggleSystem _itemToggle = default!;
    [Dependency] private readonly IGameTiming _timing = default!; // GraveShift

    // GraveShift - no event is raised when a battery that charges at a steady rate passes the unlock percentage.
    private static readonly TimeSpan DischargedCheckInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextDischargedCheck;

    public override void Initialize()
    {
        SubscribeLocalEvent<RechargeableBlockingComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<RechargeableBlockingComponent, DamageChangedEvent>(OnDamageChanged);
        SubscribeLocalEvent<RechargeableBlockingComponent, ItemToggleActivateAttemptEvent>(AttemptToggle);
        SubscribeLocalEvent<RechargeableBlockingComponent, ChargeChangedEvent>(OnChargeChanged);
        SubscribeLocalEvent<RechargeableBlockingComponent, PowerCellChangedEvent>(OnPowerCellChanged);
    }

    // GraveShift
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextDischargedCheck)
            return;

        _nextDischargedCheck = _timing.CurTime + DischargedCheckInterval;

        var query = EntityQueryEnumerator<RechargeableBlockingComponent>();
        while (query.MoveNext(out var uid, out var component))
        {
            if (component.Discharged)
                CheckCharge(uid, component);
        }
    }

    private void OnExamined(Entity<RechargeableBlockingComponent> ent, ref ExaminedEvent args)
    {
        if (!ent.Comp.Discharged)
            return;

        args.PushMarkup(Loc.GetString("rechargeable-blocking-discharged"));
        args.PushMarkup(Loc.GetString("rechargeable-blocking-remaining-time", ("remainingTime", GetRemainingTime(ent))));
    }

    private int GetRemainingTime(EntityUid uid)
    {
        if (!_battery.TryGetBatteryComponent(uid, out var batteryComponent, out var batteryUid)
            || !TryComp<BatterySelfRechargerComponent>(batteryUid, out var recharger)
            || recharger is not { AutoRechargeRate: > 0})
            return 0;

        // GraveShift start - current charge, and count the pause before the recharge begins
        var remaining = _battery.GetChargeDifference(batteryUid.Value, batteryComponent) / recharger.AutoRechargeRate;
        if (recharger.NextAutoRecharge is { } next && next > _timing.CurTime)
            remaining += (float) (next - _timing.CurTime).TotalSeconds;

        return (int) MathF.Round(remaining);
        // GraveShift end
    }

    private void OnDamageChanged(EntityUid uid, RechargeableBlockingComponent component, DamageChangedEvent args)
    {
        if (!_battery.TryGetBatteryComponent(uid, out var batteryComponent, out var batteryUid)
            || !_itemToggle.IsActivated(uid)
            || args.DamageDelta == null)
            return;

        var batteryUse = Math.Min(args.DamageDelta.GetTotal().Float(), _battery.GetBatteryCharge((batteryUid.Value, batteryComponent))); // GraveShift - current charge
        _battery.TryUseCharge(batteryUid.Value, batteryUse);
    }

    private void AttemptToggle(EntityUid uid, RechargeableBlockingComponent component, ref ItemToggleActivateAttemptEvent args)
    {
        if (!component.Discharged)
            return;

        if (HasComp<BatterySelfRechargerComponent>(uid))
            args.Popup = Loc.GetString("rechargeable-blocking-remaining-time-popup", ("remainingTime", GetRemainingTime(uid)));
        else
            args.Popup = Loc.GetString("rechargeable-blocking-not-enough-charge-popup");

        args.Cancelled = true;
    }
    private void OnChargeChanged(EntityUid uid, RechargeableBlockingComponent component, ChargeChangedEvent args)
    {
        CheckCharge(uid, component);
    }

    private void OnPowerCellChanged(EntityUid uid, RechargeableBlockingComponent component, PowerCellChangedEvent args)
    {
        CheckCharge(uid, component);
    }

    private void CheckCharge(EntityUid uid, RechargeableBlockingComponent component)
    {
        if (!_battery.TryGetBatteryComponent(uid, out var battery, out var batteryUid))
            return;

        // GraveShift start - current charge, and apply the recharge rate. That raises ChargeChangedEvent again,
        // so the state has to be set first.
        var charge = _battery.GetBatteryCharge((batteryUid.Value, battery));
        if (charge < 1)
        {
            component.Discharged = true;
            _battery.SetAutoRechargeRate(uid, component.DischargedRechargeRate);
            _itemToggle.TryDeactivate(uid, predicted: false);
            return;
        }

        if (MathF.Round(charge / battery.MaxCharge, 2) < component.RechargePercentage)
            return;

        component.Discharged = false;
        _battery.SetAutoRechargeRate(uid, component.ChargedRechargeRate);
        // GraveShift end
    }
}
