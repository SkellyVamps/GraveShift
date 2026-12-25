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
/// Days of the week. The bit of a day is its number in <see cref="DayOfWeek"/>.
/// </summary>
[Flags]
public enum RoleplayDays : byte
{
    None = 0,
    Sunday = 1 << 0,
    Monday = 1 << 1,
    Tuesday = 1 << 2,
    Wednesday = 1 << 3,
    Thursday = 1 << 4,
    Friday = 1 << 5,
    Saturday = 1 << 6,
    Weekend = Saturday | Sunday,
    All = Weekend | Monday | Tuesday | Wednesday | Thursday | Friday,
}

/// <summary>
/// The roleplay level of a round.
/// </summary>
/// <param name="Level">The level that applies.</param>
/// <param name="MediumDays">The medium days, or none when the level does not depend on the day.</param>
public readonly record struct RoleplayLevelInfo(RoleplayLevel Level, RoleplayDays MediumDays)
{
    public bool OnSchedule => MediumDays != RoleplayDays.None;
}
