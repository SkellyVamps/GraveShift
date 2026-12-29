// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Goobstation.Common._GraveShift.Discord;

// Admin help. The staff role that is pinged is "discord.on_call_ping", the channel of admin chat "admin.chat_discord_channel_id".
public sealed partial class ClerkCVars
{
    /// <summary>
    /// Channel in which each conversation of admin help gets a thread. Only staff may see it.
    /// </summary>
    public static readonly CVarDef<string> AhelpChannel =
        CVarDef.Create("discord.ahelp_channel_id", "", CVar.SERVERONLY);

    /// <summary>
    /// How many minutes after the end of the round open conversations are closed. The next lobby closes them in any case.
    /// </summary>
    public static readonly CVarDef<int> AhelpCloseMinutes =
        CVarDef.Create("discord.ahelp_close_minutes", 30, CVar.SERVERONLY);
}
