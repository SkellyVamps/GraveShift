// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Goobstation.Common._GraveShift.Discord;

// Ban appeals. They need all three channels.
public sealed partial class ClerkCVars
{
    /// <summary>
    /// Channel with the button for appeals.
    /// </summary>
    public static readonly CVarDef<string> AppealChannel =
        CVarDef.Create("discord.appeal_channel_id", "", CVar.SERVERONLY);

    /// <summary>
    /// Forum with a public post for each appeal.
    /// </summary>
    public static readonly CVarDef<string> AppealForum =
        CVarDef.Create("discord.appeal_forum_id", "", CVar.SERVERONLY);

    /// <summary>
    /// Channel for the details of each appeal and the buttons of staff. Only staff may see it.
    /// </summary>
    public static readonly CVarDef<string> AppealStaffChannel =
        CVarDef.Create("discord.appeal_staff_channel_id", "", CVar.SERVERONLY);

    /// <summary>
    /// How many days must lie between a denied appeal and the next one against the same ban.
    /// </summary>
    public static readonly CVarDef<int> AppealWaitDays =
        CVarDef.Create("discord.appeal_wait_days", 30, CVar.SERVERONLY);

    /// <summary>
    /// How many hours a code from the ban screen can be used.
    /// </summary>
    public static readonly CVarDef<int> AppealCodeHours =
        CVarDef.Create("discord.appeal_code_hours", 24, CVar.SERVERONLY);
}
