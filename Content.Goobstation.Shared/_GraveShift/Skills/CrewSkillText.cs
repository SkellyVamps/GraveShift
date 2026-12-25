// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Localization;

namespace Content.Goobstation.Shared._GraveShift.Skills;

/// <summary>
/// Wording that the character window and the admin commands share.
/// </summary>
public static class CrewSkillText
{
    public static string Level(ILocalizationManager loc, CrewSkillLevel level)
    {
        return loc.GetString($"crew-skill-level-{level}");
    }

    /// <summary>
    /// What a finished number means, such as "Surgery: 50% faster". Null when it changes nothing.
    /// </summary>
    public static string? Effect(ILocalizationManager loc, CrewSkillEffectPrototype effect, float factor)
    {
        var name = loc.GetString(effect.Name);

        if (effect.Kind == CrewSkillEffectKind.Chance)
        {
            var chance = (int) MathF.Round(factor * 100f);
            return chance == 0 ? null : loc.GetString("crew-skills-effect-chance", ("name", name), ("percent", chance));
        }

        var percent = (int) MathF.Round((factor - 1f) * 100f);
        if (percent == 0)
            return null;

        var kind = effect.Kind switch
        {
            CrewSkillEffectKind.Time => "time",
            CrewSkillEffectKind.Speed => "speed",
            _ => "amount",
        };

        return loc.GetString($"crew-skills-effect-{kind}-{(percent > 0 ? "up" : "down")}", ("name", name), ("percent", Math.Abs(percent)));
    }
}
