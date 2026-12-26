// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.Skills;

/// <summary>
/// What the rest of the game asks about crew skills. Server and client give the same answers for the player's
/// own character, so predicted code may use them. A client knows nothing about anyone else and gets the
/// numbers of the normal game for them.
/// </summary>
public abstract partial class SharedCrewSkillsSystem : EntitySystem
{
    /// <summary>
    /// The finished number of an effect for whoever does the work: settings, quiet rounds and hidden training
    /// are already in it. The normal game's number (1, or 0 for a chance) for anyone without skills.
    /// </summary>
    public float GetFactor(EntityUid? user, ProtoId<CrewSkillEffectPrototype> effect)
    {
        if (TryComp<CrewSkillsComponent>(user, out var skills) && skills.Factors.TryGetValue(effect, out var factor))
            return factor;

        return ProtoMan.TryIndex(effect, out var proto) ? CrewSkillMath.Today(proto) : 1f;
    }

    /// <summary>
    /// Whether the penalty of being Unfamiliar in a skill applies to someone now. A trained colleague beside them can
    /// still lift it from some of the work, so ask <see cref="GetFactor"/> what a piece of work costs.
    /// </summary>
    public bool HasPenalty(EntityUid? user, ProtoId<CrewSkillPrototype> skill)
    {
        return TryComp<CrewSkillsComponent>(user, out var skills)
               && skills.Penalties.GetValueOrDefault(skill) == CrewSkillPenalty.Applies;
    }
}
