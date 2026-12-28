// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common._GraveShift.Roleplay;
using Content.Shared.Localizations;

namespace Content.Shared._GraveShift.Roleplay;

/// <summary>
/// What players and admins read about the roleplay level.
/// </summary>
public static class RoleplayLevelText
{
    // The week as people read it, with the weekend at its end.
    private static readonly RoleplayDays[] Week =
    {
        RoleplayDays.Monday,
        RoleplayDays.Tuesday,
        RoleplayDays.Wednesday,
        RoleplayDays.Thursday,
        RoleplayDays.Friday,
        RoleplayDays.Saturday,
        RoleplayDays.Sunday,
    };

    public static string Name(RoleplayLevel level)
    {
        return Loc.GetString("roleplay-level-name", ("level", Key(level)));
    }

    public static string RoundStart(RoleplayLevel level)
    {
        return Loc.GetString("roleplay-level-round-start", ("level", Key(level)));
    }

    public static string Tooltip(RoleplayLevelInfo info)
    {
        return WithSchedule(Loc.GetString("roleplay-level-tooltip", ("level", Key(info.Level))), "\n", info);
    }

    /// <summary>
    /// The markup at the top of the rules.
    /// </summary>
    public static string RulesNotice(RoleplayLevelInfo info)
    {
        var text = Loc.GetString("roleplay-level-rules", ("level", Key(info.Level)), ("schedule", ScheduleKey(info)));
        return WithSchedule(text, " ", info) + " " + Loc.GetString("roleplay-level-rules-fixed");
    }

    /// <summary>
    /// The markup next to a rule that only applies at medium roleplay.
    /// </summary>
    public static string MediumRuleNotice(RoleplayLevelInfo info)
    {
        return Loc.GetString("roleplay-level-medium-rule", ("level", Key(info.Level)), ("schedule", ScheduleKey(info)));
    }

    /// <summary>
    /// What Discord is told when new rounds get another level.
    /// </summary>
    /// <param name="running">The level of a round that is still going on with another one, or null.</param>
    public static (string Title, string Text) Discord(RoleplayLevelInfo info, RoleplayLevel? running)
    {
        var text = WithSchedule(Loc.GetString("roleplay-level-discord-text", ("level", Key(info.Level))), "\n\n", info);
        if (running is { } old)
            text += "\n\n" + Loc.GetString("roleplay-level-discord-running", ("level", Key(old)));

        return (Loc.GetString("roleplay-level-discord-title", ("level", Key(info.Level))), text);
    }

    public static string Days(RoleplayDays days)
    {
        var names = new List<string>();
        foreach (var day in Week)
        {
            if ((days & day) != 0)
                names.Add(Loc.GetString("roleplay-level-day", ("day", day.ToString())));
        }

        return ContentLocalizationManager.FormatList(names);
    }

    private static string WithSchedule(string text, string separator, RoleplayLevelInfo info)
    {
        if (!info.OnSchedule)
            return text;

        var schedule = info.MediumDays == RoleplayDays.Weekend
            ? Loc.GetString("roleplay-level-schedule-weekend")
            : Loc.GetString("roleplay-level-schedule-days", ("days", Days(info.MediumDays)));

        return text + separator + schedule;
    }

    private static string Key(RoleplayLevel level)
    {
        return level == RoleplayLevel.Medium ? "medium" : "light";
    }

    private static string ScheduleKey(RoleplayLevelInfo info)
    {
        return info.OnSchedule ? "yes" : "no";
    }
}
