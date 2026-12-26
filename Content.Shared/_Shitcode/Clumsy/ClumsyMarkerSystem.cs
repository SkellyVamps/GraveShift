// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Clumsy.Components;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared.Clumsy;

/// <summary>
/// Goob - keeps <see cref="ClumsyComponent.StatusEffect"/> applied while <see cref="ClumsyComponent"/> exists.
/// </summary>
public sealed partial class ClumsyMarkerSystem : EntitySystem
{
    [Dependency] private StatusEffectsSystem _statusEffects = default!;

    [SubscribeLocalEvent]
    private void OnMapInit(Entity<ClumsyComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.StatusEffect is { } effect)
            _statusEffects.TrySetStatusEffectDuration(ent, effect);
    }

    [SubscribeLocalEvent]
    private void OnRemove(Entity<ClumsyComponent> ent, ref ComponentRemove args)
    {
        if (ent.Comp.StatusEffect is { } effect)
            _statusEffects.TryRemoveStatusEffect(ent, effect);
    }

    /// <summary>
    /// Removes every clumsy status effect from an entity, but keeps <see cref="ClumsyComponent"/> as a marker (clown car etc).
    /// </summary>
    /// <returns>True if anything was removed.</returns>
    public bool TryRemoveClumsiness(EntityUid uid)
    {
        var removed = false;
        if (TryComp<ClumsyComponent>(uid, out var clumsy) && clumsy.StatusEffect is { } effect)
        {
            removed |= _statusEffects.TryRemoveStatusEffect(uid, effect);
            clumsy.StatusEffect = null;
            Dirty(uid, clumsy);
        }

        var toRemove = new HashSet<EntProtoId>();
        foreach (var status in _statusEffects.EnumerateStatusEffects(uid))
        {
            if (!HasComp<ClumsyCatchStatusEffectComponent>(status)
                && !HasComp<ClumsyDefibStatusEffectComponent>(status)
                && !HasComp<ClumsyGunStatusEffectComponent>(status)
                && !HasComp<ClumsyInjectorStatusEffectComponent>(status)
                && !HasComp<ClumsyVaultStatusEffectComponent>(status))
                continue;

            if (MetaData(status).EntityPrototype is { } proto)
                toRemove.Add(proto.ID);
        }

        // don't let permanent status effects (clown job) re-add it on clone etc.
        if (TryComp<PermanentStatusEffectsComponent>(uid, out var permanent) && toRemove.Count > 0)
            permanent.StatusEffects = new HashSet<EntProtoId>(permanent.StatusEffects.Except(toRemove));

        foreach (var proto in toRemove)
        {
            removed |= _statusEffects.TryRemoveStatusEffect(uid, proto);
        }

        return removed;
    }
}
