// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using Content.Goobstation.Common._GraveShift.Roleplay;

namespace Content.Goobstation.Server._GraveShift.Roleplay;

public enum RoleplayLevelMode : byte
{
    Schedule,
    Light,
    Medium,
}

/// <summary>
/// Works out the roleplay level of a moment from the server's settings.
/// </summary>
public sealed record RoleplaySchedule(RoleplayLevelMode Mode, RoleplayWeekTime Start, RoleplayWeekTime End, TimeZoneInfo Zone)
{
    private static readonly string[] TimeFormats = { "H:mm", "h:mm tt", "h:mmtt", "h tt", "htt" };

    public RoleplayPeriod Period => new(Start, End, Zone.Id);

    public RoleplayLevelInfo At(DateTimeOffset time)
    {
        switch (Mode)
        {
            case RoleplayLevelMode.Light:
                return new RoleplayLevelInfo(RoleplayLevel.Light, null);
            case RoleplayLevelMode.Medium:
                return new RoleplayLevelInfo(RoleplayLevel.Medium, null);
        }

        var period = Period;
        return new RoleplayLevelInfo(period.Contains(WeekTime(LocalTime(time))) ? RoleplayLevel.Medium : RoleplayLevel.Light, period);
    }

    /// <summary>
    /// When the level changes next after a moment, or null if it does not depend on the time.
    /// </summary>
    public DateTimeOffset? NextChange(DateTimeOffset time)
    {
        if (Mode != RoleplayLevelMode.Schedule)
            return null;

        var local = LocalTime(time).DateTime;
        var next = Period.Contains(WeekTime(local)) ? End : Start;
        var date = local.Date.AddDays(((int) next.Day - (int) local.DayOfWeek + 7) % 7).AddMinutes(next.MinuteOfDay);
        if (date <= local)
            date = date.AddDays(7);

        // An hour that is left out when the clocks go forward.
        if (Zone.IsInvalidTime(date))
            date = date.AddHours(1);

        return new DateTimeOffset(date, Zone.GetUtcOffset(date));
    }

    public DateTimeOffset LocalTime(DateTimeOffset time)
    {
        return TimeZoneInfo.ConvertTime(time, Zone);
    }

    public static RoleplayWeekTime WeekTime(DateTimeOffset local)
    {
        return new RoleplayWeekTime(local.DayOfWeek, local.Hour, local.Minute);
    }

    public static bool TryParseMode(string text, out RoleplayLevelMode mode)
    {
        return TryParseName(text, out mode);
    }

    /// <summary>
    /// Reads the English name of a day and a time, such as "Friday 18:00" or "Friday 6:00 PM".
    /// </summary>
    public static bool TryParseWeekTime(string text, out RoleplayWeekTime time)
    {
        time = default;
        var words = text.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length != 2 ||
            !TryParseName<DayOfWeek>(words[0], out var day) ||
            !TimeOnly.TryParseExact(words[1], TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var clock))
        {
            return false;
        }

        time = new RoleplayWeekTime(day, clock.Hour, clock.Minute);
        return true;
    }

    // Enum.TryParse also takes numbers, which nobody means here.
    private static bool TryParseName<T>(string text, out T value) where T : struct, Enum
    {
        foreach (var candidate in Enum.GetValues<T>())
        {
            if (!string.Equals(candidate.ToString(), text.Trim(), StringComparison.OrdinalIgnoreCase))
                continue;

            value = candidate;
            return true;
        }

        value = default;
        return false;
    }
}
