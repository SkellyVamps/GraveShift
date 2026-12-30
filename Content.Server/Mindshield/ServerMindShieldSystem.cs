// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.Mindcontrol;
using Content.Server.Revolutionary.Components;
using Content.Shared.Implants;
using Content.Shared.Revolutionary.Components;

namespace Content.Server.Mindshield;

/// <summary>
/// Goobstation - server-side reactions to a mob being implanted with a mindshield
/// (ported from the old Content.Server MindShieldSystem).
/// The mindshield logic itself lives in Content.Shared (MindShieldSystem / MindshieldImplantSystem).
/// </summary>
public sealed class ServerMindShieldSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CommandStaffComponent, MindShieldImplantedEvent>(OnCommandStaffImplanted);
        SubscribeLocalEvent<MindcontrolledComponent, MindShieldImplantedEvent>(OnMindcontrolledImplanted);
    }

    private void OnCommandStaffImplanted(Entity<CommandStaffComponent> ent, ref MindShieldImplantedEvent args)
    {
        ent.Comp.Enabled = true;
    }

    private void OnMindcontrolledImplanted(Entity<MindcontrolledComponent> ent, ref MindShieldImplantedEvent args)
    {
        // Head revs break the mindshield instead, so they keep their mindcontrol (as before).
        if (HasComp<HeadRevolutionaryComponent>(ent))
            return;

        RemComp<MindcontrolledComponent>(ent);
    }
}
