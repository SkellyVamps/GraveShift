// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Goobstation.Common._GraveShift.Discord;

// Commands with which staff act on the game. The limits count for one person and the last 60 minutes, also over a restart.
public sealed partial class ClerkCVars
{
    /// <summary>
    /// How many bans, role bans and kicks together one staff member can make from Discord in an hour. 0 for no limit.
    /// </summary>
    public static readonly CVarDef<int> StaffActionsPerHour =
        CVarDef.Create("discord.staff_actions_per_hour", 5, CVar.SERVERONLY);

    /// <summary>
    /// How many bans one staff member can lift from Discord in an hour. 0 for no limit.
    /// </summary>
    public static readonly CVarDef<int> StaffUnbansPerHour =
        CVarDef.Create("discord.staff_unbans_per_hour", 5, CVar.SERVERONLY);

    /// <summary>
    /// How many times one staff member can end or restart the round from Discord in an hour. 0 for no limit.
    /// </summary>
    public static readonly CVarDef<int> StaffRestartsPerHour =
        CVarDef.Create("discord.staff_restarts_per_hour", 3, CVar.SERVERONLY);

    /// <summary>
    /// Discord numbers of the owners of the server, with commas between them. The limits above don't hold for them, and neither do the
    /// rules about staff of the same rank and about their own bans. They still need their rights in the game.
    /// </summary>
    public static readonly CVarDef<string> OwnerIds =
        CVarDef.Create("discord.owner_ids", "", CVar.SERVERONLY);
}
