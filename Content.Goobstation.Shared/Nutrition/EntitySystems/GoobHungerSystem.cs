// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Nutrition.Prototypes;

namespace Content.Goobstation.Shared.Nutrition.EntitySystems;

public sealed partial class GoobHungerSystem : EntitySystem
{
    [Dependency] private SatiationSystem _satiation = null!;

    /// <summary>
    /// A check that returns if the entity's hunger is above a hunger threshold. || Goobstation
    /// Ported to Satiation (upstream #34166): <paramref name="threshold"/> is a hunger threshold key such as "Peckish".
    /// </summary>
    /// <param name="food">If set, the hunger value to check instead of the entity's current hunger.</param>
    public bool IsHungerAboveState(EntityUid uid, SatiationValue threshold, float? food = null, SatiationComponent? comp = null)
    {
        if (!Resolve(uid, ref comp, false) || !comp.Has(SatiationSystem.Hunger))
            return false; // It's never going to go hungry, so it's probably fine to assume that it's not... you know, hungry.

        var ent = new Entity<SatiationComponent>(uid, comp);
        var delta = 0f;
        if (food is { } value && _satiation.GetValueOrNull(ent, SatiationSystem.Hunger) is { } current)
            delta = value - current;

        return _satiation.IsValueInRange(ent, SatiationSystem.Hunger, above: threshold, hypotheticalValueDelta: delta);
    }
}
