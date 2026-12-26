// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.Skills;

/// <summary>
/// The arithmetic of crew skills. It keeps no state.
/// </summary>
public static class CrewSkillMath
{
    public static readonly ProtoId<CrewSkillJobsPrototype> JobsId = "Default";

    /// <summary>
    /// Skill alone never cuts more than half of a time, and never doubles a speed.
    /// </summary>
    public const float MinTime = 0.5f;

    public const float MaxSpeed = 2f;

    /// <summary>
    /// The lowest a speed or another multiplier can fall, whatever the settings say.
    /// </summary>
    public const float MinMultiplier = 0.1f;

    /// <summary>
    /// The level of a skill that the job, lessons and moves say nothing about.
    /// </summary>
    public static CrewSkillLevel DefaultLevel(CrewSkillPrototype skill)
    {
        return skill.Everyday ? CrewSkillLevel.Familiar : CrewSkillLevel.Unfamiliar;
    }

    /// <summary>
    /// The level a job starts with in a skill. The best of everything the entry says about it.
    /// </summary>
    public static CrewSkillLevel StartingLevel(CrewSkillJobEntry entry, CrewSkillPrototype skill)
    {
        if (entry.Expert.Contains(skill.ID))
            return CrewSkillLevel.Expert;

        var level = Best(DefaultLevel(skill), entry.Base);

        if (entry.Skilled.Contains(skill.ID))
            return Best(level, CrewSkillLevel.Skilled);

        return entry.Familiar.Contains(skill.ID) ? Best(level, CrewSkillLevel.Familiar) : level;
    }

    /// <summary>
    /// Whether the entry of a job gives a skill any level above Unfamiliar by name or through its base.
    /// These are the skills someone who is moved to the job is Familiar in.
    /// </summary>
    public static bool Lists(CrewSkillJobEntry entry, ProtoId<CrewSkillPrototype> skill)
    {
        return entry.Base >= CrewSkillLevel.Familiar
               || entry.Expert.Contains(skill)
               || entry.Skilled.Contains(skill)
               || entry.Familiar.Contains(skill);
    }

    public static CrewSkillLevel Best(CrewSkillLevel a, CrewSkillLevel b)
    {
        return a > b ? a : b;
    }

    /// <summary>
    /// The number of an effect for a character that skills do not touch.
    /// </summary>
    public static float Today(CrewSkillEffectPrototype effect)
    {
        return effect.Today ?? (effect.Kind == CrewSkillEffectKind.Chance ? 0f : 1f);
    }

    /// <summary>
    /// The number of an effect at a level, as the data file has it.
    /// </summary>
    public static float Listed(CrewSkillEffectPrototype effect, CrewSkillLevel level)
    {
        var listed = level switch
        {
            CrewSkillLevel.Unfamiliar => effect.Unfamiliar,
            CrewSkillLevel.Familiar => effect.Familiar,
            CrewSkillLevel.Skilled => effect.Skilled,
            CrewSkillLevel.Expert => effect.Expert,
            _ => null,
        };

        return listed ?? Today(effect);
    }

    /// <summary>
    /// The finished number of an effect.
    /// </summary>
    /// <param name="level">The level that counts for effects.</param>
    /// <param name="penalty">Whether penalties apply to this skill now. It only matters for Unfamiliar.</param>
    /// <param name="strength">The strength setting: 1 is the number in the data file, 0 is none of it.</param>
    public static float Factor(CrewSkillEffectPrototype effect, CrewSkillLevel level, bool penalty, float strength)
    {
        var today = Today(effect);

        if (level == CrewSkillLevel.Unfamiliar && !penalty || !(strength > 0f))
            return today;

        var listed = Listed(effect, level);
        var value = effect.Scaled ? today + (listed - today) * strength : listed;

        return effect.Kind switch
        {
            CrewSkillEffectKind.Time => Math.Max(value, MinTime),
            CrewSkillEffectKind.Speed => Math.Clamp(value, MinMultiplier, MaxSpeed),
            CrewSkillEffectKind.Chance => Math.Clamp(value, 0f, 1f),
            _ => Math.Max(value, MinMultiplier),
        };
    }

    /// <summary>
    /// Every skill, in the order players see them.
    /// </summary>
    public static List<CrewSkillPrototype> Ordered(IPrototypeManager prototypes)
    {
        return prototypes.EnumeratePrototypes<CrewSkillPrototype>()
            .OrderBy(skill => skill.Order)
            .ThenBy(skill => skill.ID, StringComparer.Ordinal)
            .ToList();
    }
}
