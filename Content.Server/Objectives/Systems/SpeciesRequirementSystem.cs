// SPDX-License-Identifier: MIT

using Content.Server.Objectives.Components;
using Content.Shared.Humanoid;
using Content.Shared.Objectives.Components;

namespace Content.Server.Objectives.Systems;

/// <summary>
/// Handles species requirement for objectives that require a certain species.
/// </summary>
public sealed partial class SpeciesRequirementSystem : EntitySystem
{
    [Dependency] private SharedHumanoidAppearanceSystem _humanoid = default!; // GraveShift

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SpeciesRequirementComponent, RequirementCheckEvent>(OnCheck);
    }

    private void OnCheck(Entity<SpeciesRequirementComponent> requirement, ref RequirementCheckEvent args)
    {
        if (args.Cancelled)
            return;

        if (!_humanoid.TryGetSpecies(args.Mind.OwnedEntity, out var species)) { // GraveShift
            args.Cancelled = true;
            return;
        }
        if (!requirement.Comp.AllowedSpecies.Contains(species))
        {
            args.Cancelled = true;
            return;
        }
    }
}
