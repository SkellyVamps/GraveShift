// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common._GraveShift.Skills;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.Skills;

// Surgery: the better of the surgery speed component and the skill, never both. The timed action itself is left
// out of the timed work list on purpose, or the skill would count twice.
public abstract partial class SharedCrewSkillsSystem
{
    private static readonly ProtoId<CrewSkillEffectPrototype> SurgerySpeed = "SurgerySpeed";

    private void OnGetSurgerySpeed(Entity<CrewSkillsComponent> ent, ref GetSurgeryUserSpeedEvent args)
    {
        args.Speed = Math.Max(args.Speed, GetFactor(ent, SurgerySpeed));
    }
}
