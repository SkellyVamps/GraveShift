// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Goobstation.Common._GraveShift.Discord;

// Roles for standing.
public sealed partial class ClerkCVars
{
    /// <summary>
    /// Channel with a short post when somebody has earned the highest role of a department or qualified for a command job. If it is
    /// empty there are no posts, but the bot still hands out the roles.
    /// </summary>
    public static readonly CVarDef<string> StandingChannel =
        CVarDef.Create("discord.standing_channel_id", "", CVar.SERVERONLY);
}
