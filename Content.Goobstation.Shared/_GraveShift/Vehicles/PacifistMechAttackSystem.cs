// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.CombatMode.Pacification;
using Content.Shared.Mech.Components;

namespace Content.Goobstation.Shared._GraveShift.Vehicles;

/// <summary>
/// Pacifists cannot attack a mech with a pilot, the same as an occupied vehicle.
/// Not needed any more once mechs run on the vehicle system, which has this rule itself.
/// </summary>
public sealed partial class PacifistMechAttackSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MechComponent, AttemptPacifiedAttackEvent>(OnAttemptPacifiedAttack);
    }

    private void OnAttemptPacifiedAttack(Entity<MechComponent> ent, ref AttemptPacifiedAttackEvent args)
    {
        if (ent.Comp.PilotSlot.ContainedEntity == null)
            return;

        args.Cancelled = true;
        args.Reason = "pacified-cannot-harm-indirect";
    }
}
