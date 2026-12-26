// SPDX-License-Identifier: AGPL-3.0-or-later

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
public sealed record RoleplaySchedule(RoleplayLevelMode Mode, RoleplayDays MediumDays, TimeZoneInfo Zone)
{
    public RoleplayLevelInfo At(DateTimeOffset time)
    {
        switch (Mode)
        {
            case RoleplayLevelMode.Light:
                return new RoleplayLevelInfo(RoleplayLevel.Light, RoleplayDays.None);
            case RoleplayLevelMode.Medium:
                return new RoleplayLevelInfo(RoleplayLevel.Medium, RoleplayDays.None);
        }

        var today = (RoleplayDays) (1 << (int) LocalTime(time).DayOfWeek);
        var level = (MediumDays & today) != 0 ? RoleplayLevel.Medium : RoleplayLevel.Light;

        // With every day the same, there is no schedule to tell players about.
        return new RoleplayLevelInfo(level, MediumDays == RoleplayDays.All ? RoleplayDays.None : MediumDays);
    }

    public DateTimeOffset LocalTime(DateTimeOffset time)
    {
        return TimeZoneInfo.ConvertTime(time, Zone);
    }

    public static bool TryParseMode(string text, out RoleplayLevelMode mode)
    {
        return TryParseName(text, out mode);
    }

    /// <summary>
    /// Reads names of days separated by commas. Words that are no day are left out and returned in <paramref name="unknown"/>.
    /// </summary>
    public static RoleplayDays ParseDays(string text, out List<string> unknown)
    {
        var days = RoleplayDays.None;
        unknown = new List<string>();

        foreach (var word in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (TryParseName<DayOfWeek>(word, out var day))
                days |= (RoleplayDays) (1 << (int) day);
            else
                unknown.Add(word);
        }

        return days;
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
