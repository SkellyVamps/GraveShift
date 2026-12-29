// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Goobstation.Common._GraveShift.Discord;

// Rounds. The role that is pinged for a new lobby is "discord.round_end_role", or one that the bot makes if that is empty.
public sealed partial class ClerkCVars
{
    /// <summary>
    /// Channel with one message for each round and its thread for out-of-character chat.
    /// </summary>
    public static readonly CVarDef<string> RoundChannel =
        CVarDef.Create("discord.round_channel_id", "", CVar.SERVERONLY);

    /// <summary>
    /// How many minutes must lie between two pings for a new lobby, so that restarts can't be used to ping people.
    /// </summary>
    public static readonly CVarDef<int> LobbyPingMinutes =
        CVarDef.Create("discord.lobby_ping_minutes", 30, CVar.SERVERONLY);
}
