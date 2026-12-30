// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Mech.Components;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Vehicle;

namespace Content.Goobstation.Shared.Mech;

public sealed partial class SharedMechSystem : EntitySystem
{
    [Dependency] private NpcFactionSystem _faction = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<NpcFactionMemberComponent, OnVehicleEnteredEvent>(OnFactionPilotInserted);
        SubscribeLocalEvent<NpcFactionMemberComponent, OnVehicleExitedEvent>(OnFactionPilotEjected);
    }

    private void OnFactionPilotInserted(Entity<NpcFactionMemberComponent> ent, ref OnVehicleEnteredEvent args)
    {
        if (!HasComp<MechComponent>(args.Vehicle))
            return;

        _faction.ClearFactions((args.Vehicle, null), false);
        _faction.AddFactions((args.Vehicle, null), ent.Comp.Factions);
    }

    private void OnFactionPilotEjected(Entity<NpcFactionMemberComponent> ent, ref OnVehicleExitedEvent args)
    {
        if (!HasComp<MechComponent>(args.Vehicle))
            return;

        // as-is this will break for mechs that for whatever reason also have a faction
        // but mechs shouldn't generally have a faction so
        _faction.ClearFactions((args.Vehicle, null));
    }
}
