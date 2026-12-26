// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using Content.Goobstation.Common._GraveShift.StatusEffects;
using Content.Shared.Stunnable;
using Robust.Shared.Prototypes;

namespace Content.Shared.StatusEffectNew;

public sealed partial class StatusEffectsSystem
{
    /// <summary>
    /// Finds the effect that a second use should prolong. False means that a new one has to be added.
    /// Only stuns and effects with <see cref="TimedComponentsStatusEffectComponent"/> differ from <see cref="TryGetStatusEffect"/>.
    /// </summary>
    private bool TryReapplyStatusEffect(
        EntityUid target,
        EntProtoId effectProto,
        [NotNullWhen(true)] out EntityUid? effect,
        bool adding)
    {
        if (!TryGetStatusEffect(target, effectProto, out effect))
            return false;

        if (!HasComp<TimedComponentsStatusEffectComponent>(effect))
        {
            // Whoever became immune to stuns while stunned stays stunned, but not for longer.
            if (effectProto != SharedStunSystem.StunId || CanAddStatusEffect(target, effectProto))
                return true;

            effect = null;
            return false;
        }

        // It ended earlier in this tick and is about to be deleted, so prolonging it would be lost.
        if (EntityManager.IsQueuedForDeletion(effect.Value))
        {
            Del(effect.Value);
            effect = null;
            return false;
        }

        // The target may have become immune since. Adding a new effect fails for the same reason.
        if (!CanAddStatusEffect(target, effectProto))
        {
            effect = null;
            return false;
        }

        var ev = new TimedStatusEffectReappliedEvent(target, adding);
        RaiseLocalEvent(effect.Value, ref ev);
        return true;
    }
}
