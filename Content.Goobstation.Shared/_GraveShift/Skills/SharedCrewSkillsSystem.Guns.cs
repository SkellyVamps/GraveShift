// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Weapons.Ranged;
using Content.Shared.Item;
using Content.Shared.Mech.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.Skills;

// How far shots stray. Every shot goes through one of two numbers: a bullet or a beam through the angle of its aim,
// the pellets of a shotgun through the width of their fan, which the aim does not reach.
public abstract partial class SharedCrewSkillsSystem
{
    private static readonly ProtoId<CrewSkillEffectPrototype> GunSpread = "GunSpread";

    private void InitializeGuns()
    {
        SubscribeLocalEvent<CrewSkillsComponent, GetRecoilModifiersEvent>(OnGetRecoil);
        SubscribeLocalEvent<CrewSkillsComponent, GunGetAmmoSpreadEvent>(OnGetAmmoSpread);
        // The game takes the mech for the shooter.
        SubscribeLocalEvent<MechComponent, GetRecoilModifiersEvent>(OnMechGetRecoil);
        SubscribeLocalEvent<MechComponent, GunGetAmmoSpreadEvent>(OnMechGetAmmoSpread);
    }

    private void OnGetRecoil(Entity<CrewSkillsComponent> ent, ref GetRecoilModifiersEvent args)
    {
        if (args.User == ent.Owner)
            WidenAim(ent, args);
    }

    private void OnMechGetRecoil(Entity<MechComponent> ent, ref GetRecoilModifiersEvent args)
    {
        if (args.User == ent.Owner)
            WidenAim(_vehicle.GetOperatorOrNull(ent.Owner), args);
    }

    private void OnGetAmmoSpread(Entity<CrewSkillsComponent> ent, ref GunGetAmmoSpreadEvent args)
    {
        if (args.User == ent.Owner)
            args.Spread *= GetGunSpread(ent, args.Gun);
    }

    private void OnMechGetAmmoSpread(Entity<MechComponent> ent, ref GunGetAmmoSpreadEvent args)
    {
        if (args.User == ent.Owner)
            args.Spread *= GetGunSpread(_vehicle.GetOperatorOrNull(ent.Owner), args.Gun);
    }

    private void WidenAim(EntityUid? shooter, GetRecoilModifiersEvent args)
    {
        // A gun that never strays has nothing to widen, and nothing to tell the player about.
        if (TryComp<GunComponent>(args.Gun, out var gun) && gun.CurrentAngle.Theta != 0)
            args.Modifier *= GetGunSpread(shooter, args.Gun);
    }

    /// <summary>
    /// What the skill of a shooter makes of the spread of a gun. Only guns that are carried or mounted on a mech
    /// count: turrets and the guns of ships are no items. Small creatures are, so creatures are left out as well.
    /// </summary>
    private float GetGunSpread(EntityUid? shooter, EntityUid gun)
    {
        if (shooter is not { } user
            || !HasComp<ItemComponent>(gun)
            || HasComp<MobStateComponent>(gun)
            || TryComp<CrewSkillToolGunComponent>(gun, out var tool) && tool.Exempt)
            return 1f;

        var factor = GetFactor(user, GunSpread);
        if (factor > 1f && ProtoMan.TryIndex(GunSpread, out var proto))
            OnPenaltyFelt(user, proto.Skill);

        return factor;
    }
}
