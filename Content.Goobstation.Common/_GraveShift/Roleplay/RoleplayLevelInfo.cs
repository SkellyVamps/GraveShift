// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Common._GraveShift.Roleplay;

/// <summary>
/// How much roleplay the server asks of its players.
/// </summary>
public enum RoleplayLevel : byte
{
    Light,
    Medium,
}

/// <summary>
/// A moment that comes back every week.
/// </summary>
/// <param name="Minutes">Minutes since the start of Sunday.</param>
public readonly record struct RoleplayWeekTime(ushort Minutes)
{
    public const int MinutesPerDay = 24 * 60;
    public const int MinutesPerWeek = 7 * MinutesPerDay;

    public RoleplayWeekTime(DayOfWeek day, int hour, int minute)
        : this((ushort) ((int) day * MinutesPerDay + hour * 60 + minute))
    {
    }

    public DayOfWeek Day => (DayOfWeek) (Minutes / MinutesPerDay);
    public int MinuteOfDay => Minutes % MinutesPerDay;
}

/// <summary>
/// The part of every week that is medium roleplay.
/// </summary>
/// <param name="Zone">The IANA name of the time zone that both times are in.</param>
public sealed record RoleplayPeriod(RoleplayWeekTime Start, RoleplayWeekTime End, string Zone)
{
    /// <summary>
    /// The end does not belong to the period. A period can go over the end of the week.
    /// </summary>
    public bool Contains(RoleplayWeekTime time)
    {
        return Start.Minutes < End.Minutes
            ? time.Minutes >= Start.Minutes && time.Minutes < End.Minutes
            : time.Minutes >= Start.Minutes || time.Minutes < End.Minutes;
    }
}

/// <summary>
/// The roleplay level of a round.
/// </summary>
/// <param name="Level">The level that applies.</param>
/// <param name="MediumPeriod">When the server is medium, or null when the level does not depend on the time.</param>
public readonly record struct RoleplayLevelInfo(RoleplayLevel Level, RoleplayPeriod? MediumPeriod);
