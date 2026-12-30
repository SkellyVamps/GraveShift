// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Goobstation.Common._GraveShift.Discord;

/// <summary>
/// Settings of the Night Clerk, the Discord bot: its core and the linking of accounts. Each later stage has a file of its own.
/// They are named after the other Discord settings, so that server owners find them all in one section.
/// Numbers of channels are text, as Discord's numbers are too long for the config. An empty channel switches its feature off.
/// </summary>
[CVarDefs]
public sealed partial class ClerkCVars
{
    /// <summary>
    /// Channel in which the bot writes down every staff command and its own faults. Without it, all staff actions are refused.
    /// </summary>
    public static readonly CVarDef<string> StaffLogChannel =
        CVarDef.Create("discord.staff_log_channel_id", "", CVar.SERVERONLY);

    /// <summary>
    /// Channels in which staff commands work, with commas between them. Empty means that they work nowhere. The staff menu stands in each of them.
    /// </summary>
    public static readonly CVarDef<string> StaffCommandChannels =
        CVarDef.Create("discord.staff_command_channel_ids", "", CVar.SERVERONLY);

    /// <summary>
    /// Whether staff can act on the game from Discord. If false, the bot refuses every staff action, and lookups too.
    /// "clerkstop" also makes the file "clerk-stopped" in the data folder. As long as that is there, nothing is allowed, whatever is
    /// set here, also after a restart. Only "clerkstart" deletes it.
    /// </summary>
    public static readonly CVarDef<bool> StaffActions =
        CVarDef.Create("discord.staff_actions", true, CVar.SERVERONLY);

    /// <summary>
    /// Channel with the message through which players link their accounts.
    /// </summary>
    public static readonly CVarDef<string> LinkChannel =
        CVarDef.Create("discord.link_channel_id", "", CVar.SERVERONLY);

    /// <summary>
    /// How many minutes a code from the lobby can be used.
    /// </summary>
    public static readonly CVarDef<int> LinkCodeMinutes =
        CVarDef.Create("discord.link_code_minutes", 30, CVar.SERVERONLY);

    /// <summary>
    /// Grave Coins for linking, once for each person. 0 for none.
    /// </summary>
    public static readonly CVarDef<int> LinkReward =
        CVarDef.Create("discord.link_reward", 500, CVar.SERVERONLY);

    /// <summary>
    /// How many hours the main account must have played on this server before the reward is paid. Linking works at any time.
    /// 0 pays at once.
    /// </summary>
    public static readonly CVarDef<int> LinkRewardHours =
        CVarDef.Create("discord.link_reward_hours", 5, CVar.SERVERONLY);

    /// <summary>
    /// How many days players wait after they unlinked themselves until they can do it again.
    /// </summary>
    public static readonly CVarDef<int> UnlinkDays =
        CVarDef.Create("discord.unlink_days", 30, CVar.SERVERONLY);
}
