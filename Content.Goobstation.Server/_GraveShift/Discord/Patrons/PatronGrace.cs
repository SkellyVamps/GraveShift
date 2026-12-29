// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Database;

namespace Content.Goobstation.Server._GraveShift.Discord.Patrons;

/// <summary>
/// What becomes of a patron level that the bot gave, as the roles of the person come and go.
/// </summary>
public static class PatronGrace
{
    /// <summary>
    /// A better role counts at once. With a lower one or none, the level stays for some days, counted from the first time it was seen
    /// like that. Then it drops to what the person has at that moment, or ends.
    /// </summary>
    /// <param name="present">What the database says now, or null if it knows nothing about the person.</param>
    /// <param name="wanted">The level that their best role brings, or null for none. A lower number is a better level.</param>
    /// <param name="grace">How long the level stays.</param>
    /// <returns>What the database should say. Null only if there is nothing to store.</returns>
    public static DiscordPatronState? Next(DiscordPatronState? present, int? wanted, DateTimeOffset now, TimeSpan grace)
    {
        if (present is not { EndedAt: null })
            return wanted is { } first ? new DiscordPatronState(first) : present;

        if (wanted <= present.Tier)
            return new DiscordPatronState(wanted.Value);

        var lost = present.RoleLostAt ?? now;
        if (now - lost < grace)
            return present with { RoleLostAt = lost };

        return wanted is { } lower
            ? new DiscordPatronState(lower)
            : present with { RoleLostAt = lost, EndedAt = now };
    }
}
