// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common._GraveShift.StatusEffects;
using Content.Shared.StatusEffectNew;

namespace Content.Goobstation.Shared._GraveShift.StatusEffects;

/// <summary>
/// Keeps effects with <see cref="AllowListStatusEffectComponent"/> off entities that do not list them.
/// </summary>
public sealed partial class StatusEffectReceiverSystem : EntitySystem
{
    [SubscribeLocalEvent]
    private void OnBeforeAdded(Entity<StatusEffectReceiverComponent> ent, ref BeforeStatusEffectAddedEvent args)
    {
        if (ProtoMan.Index(args.Effect).HasComp<AllowListStatusEffectComponent>(Factory)
            && !ent.Comp.Allowed.Contains(args.Effect))
            args.Cancelled = true;
    }
}
