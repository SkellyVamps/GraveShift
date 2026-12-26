// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Destructible;
using Content.Shared.Damage.Systems;
using Content.Shared.Emp;
using Content.Shared.Mech;
using Content.Shared.Mech.Components;

namespace Content.Server.Mech.Systems;

/// <summary>
/// What Goob's mechs have on top of official's.
/// </summary>
public sealed partial class ServerMechSystem
{
    private void SpawnStartingEquipment(Entity<MechComponent> ent)
    {
        foreach (var equipment in ent.Comp.StartingEquipment)
        {
            TryInsertEquipment(ent, SpawnAttachedTo(equipment, Transform(ent).Coordinates), ent.Comp);
        }
    }

    // The mech breaks first, so the hit that breaks it does not hurt the pilot, who is thrown out.
    [SubscribeLocalEvent(after: [typeof(DestructibleSystem)])]
    private void OnDamageChanged(Entity<MechComponent> ent, ref DamageChangedEvent args)
    {
        // GraveShift - a mech works again as soon as it has less damage than it breaks at, however it was repaired.
        if (!args.DamageIncreased
            && ent.Comp.State == MechState.Broken
            && TryComp<DestructibleComponent>(ent, out var destructible)
            && !destructible.IsBroken)
            SetMechState(ent, MechState.Normal);

        UpdateUserInterface(ent, ent.Comp);

        if (args.DamageIncreased && args.DamageDelta != null && Vehicle.GetOperatorOrNull(ent.Owner) is { } pilot)
            _damageable.ChangeDamage(pilot, args.DamageDelta * ent.Comp.MechToPilotDamageMultiplier);
    }

    // The pulse reaches the battery inside the mech by itself, and an empty battery stops the mech.
    [SubscribeLocalEvent]
    private void OnEmpPulse(Entity<MechComponent> ent, ref EmpPulseEvent args)
    {
        args.Affected = true;
        args.Disabled = true;
    }
}
