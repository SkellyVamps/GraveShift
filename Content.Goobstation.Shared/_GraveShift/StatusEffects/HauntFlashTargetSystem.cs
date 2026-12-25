// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common._GraveShift.StatusEffects;
using Content.Shared.StatusEffectNew.Components;
using Robust.Shared.Containers;
using Robust.Shared.Network;

namespace Content.Goobstation.Shared._GraveShift.StatusEffects;

/// <summary>
/// Adds <see cref="HauntFlashTargetComponent"/> to entities that get a status effect.
/// </summary>
public sealed partial class HauntFlashTargetSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;

    [SubscribeLocalEvent]
    private void OnInserted(Entity<StatusEffectComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        if (_net.IsClient
            || args.Container.ID != StatusEffectContainerComponent.ContainerId
            || HasComp<TimedComponentsStatusEffectComponent>(ent))
            return;

        EnsureComp<HauntFlashTargetComponent>(args.Container.Owner);
    }
}
