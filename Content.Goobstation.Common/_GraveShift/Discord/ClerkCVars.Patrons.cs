// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Goobstation.Common._GraveShift.Discord;

// Patron perks for roles on Discord. The levels are those in Resources/Prototypes/_Goobstation/Patrons/tiers.yml. The role numbers
// there are Goob's and are not used.
public sealed partial class ClerkCVars
{
    /// <summary>
    /// Number of the role for the lowest level. Empty: no role brings it. The same goes for the other four.
    /// </summary>
    public static readonly CVarDef<string> PatronRoleEmber =
        CVarDef.Create("discord.patron_role_ember", "", CVar.SERVERONLY);

    public static readonly CVarDef<string> PatronRoleLantern =
        CVarDef.Create("discord.patron_role_lantern", "", CVar.SERVERONLY);

    public static readonly CVarDef<string> PatronRoleFloodlight =
        CVarDef.Create("discord.patron_role_floodlight", "", CVar.SERVERONLY);

    public static readonly CVarDef<string> PatronRoleBeacon =
        CVarDef.Create("discord.patron_role_beacon", "", CVar.SERVERONLY);

    /// <summary>
    /// Number of the role for the highest level.
    /// </summary>
    public static readonly CVarDef<string> PatronRoleLighthouse =
        CVarDef.Create("discord.patron_role_lighthouse", "", CVar.SERVERONLY);

    /// <summary>
    /// Whether people who boost the Discord server get the lowest level. Only if at least one of the roles above is set.
    /// </summary>
    public static readonly CVarDef<bool> BoosterPerks =
        CVarDef.Create("discord.booster_perks", true, CVar.SERVERONLY);

    /// <summary>
    /// How many days the perks go on after the role is gone, or after only one for a lower level is left. 0 ends them at once.
    /// </summary>
    public static readonly CVarDef<int> PatronGraceDays =
        CVarDef.Create("discord.patron_grace_days", 7, CVar.SERVERONLY);
}
