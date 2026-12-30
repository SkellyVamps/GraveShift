// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using Content.Goobstation.Common._GraveShift.Roleplay;

namespace Content.Shared._GraveShift.Roleplay;

/// <summary>
/// What players and admins read about the roleplay level.
/// </summary>
public static class RoleplayLevelText
{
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
        var text = Loc.GetString("roleplay-level-rules", ("level", Key(info.Level)));
        return WithSchedule(text, " ", info) + " " + Loc.GetString("roleplay-level-rules-fixed");
    }

    /// <summary>
    /// The markup next to a rule that only applies at medium roleplay.
    /// </summary>
    public static string MediumRuleNotice(RoleplayLevelInfo info)
    {
        return Loc.GetString("roleplay-level-medium-rule", ("level", Key(info.Level)));
    }

    /// <summary>
    /// What Discord is told when new rounds get another level.
    /// </summary>
    /// <param name="running">The level of a round that is still going on with another one, or null.</param>
    /// <param name="nextChange">When the level changes again, or null if it does not.</param>
    public static (string Title, string Text) Discord(RoleplayLevelInfo info, RoleplayLevel? running, DateTimeOffset? nextChange)
    {
        var text = WithSchedule(Loc.GetString("roleplay-level-discord-text", ("level", Key(info.Level))), "\n\n", info);

        if (nextChange is { } next)
            text += "\n" + Loc.GetString("roleplay-level-discord-next", ("time", DiscordTime(next)));

        if (running is { } old)
            text += "\n\n" + DiscordRunning(old);

        return (Loc.GetString("roleplay-level-discord-title", ("level", Key(info.Level))), text);
    }

    /// <summary>
    /// A time that Discord shows to everyone in their own time zone.
    /// </summary>
    public static string DiscordTime(DateTimeOffset time)
    {
        return $"<t:{time.ToUnixTimeSeconds()}:F>";
    }

    public static string DiscordRunning(RoleplayLevel running)
    {
        return Loc.GetString("roleplay-level-discord-running", ("level", Key(running)));
    }

    public static string Time(RoleplayWeekTime time)
    {
        var clock = DateTime.UnixEpoch.AddMinutes(time.MinuteOfDay).ToString("h:mm tt", CultureInfo.InvariantCulture);
        return Loc.GetString("roleplay-level-time", ("day", time.Day.ToString()), ("time", clock));
    }

    private static string WithSchedule(string text, string separator, RoleplayLevelInfo info)
    {
        if (info.MediumPeriod is not { } period)
            return text;

        // "America/New_York": the last part is a city that people know.
        var zone = Loc.GetString("roleplay-level-zone",
            ("zone", period.Zone.Replace('/', '_')),
            ("city", period.Zone.Split('/')[^1].Replace('_', ' ')));

        return text + separator + Loc.GetString("roleplay-level-schedule",
            ("start", Time(period.Start)),
            ("end", Time(period.End)),
            ("zone", zone));
    }

    private static string Key(RoleplayLevel level)
    {
        return level == RoleplayLevel.Medium ? "medium" : "light";
    }
}
