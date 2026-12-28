// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Goobstation.Common._GraveShift.Roleplay;

/// <summary>
/// Settings of the server's roleplay level. They are read when a new round's lobby opens, so a change counts from the next round.
/// </summary>
[CVarDefs]
public sealed class RoleplayLevelCVars
{
    /// <summary>
    /// "light", "medium", or "schedule" for medium from <see cref="MediumStart"/> to <see cref="MediumEnd"/> and light otherwise.
    /// </summary>
    public static readonly CVarDef<string> Mode =
        CVarDef.Create("graveshift.roleplay.level", "schedule", CVar.SERVERONLY);

    /// <summary>
    /// When medium roleplay starts every week while on schedule: the English name of a day and a time.
    /// </summary>
    public static readonly CVarDef<string> MediumStart =
        CVarDef.Create("graveshift.roleplay.medium_start", "Friday 18:00", CVar.SERVERONLY);

    /// <summary>
    /// When medium roleplay ends every week while on schedule. Written like <see cref="MediumStart"/>.
    /// </summary>
    public static readonly CVarDef<string> MediumEnd =
        CVarDef.Create("graveshift.roleplay.medium_end", "Monday 00:00", CVar.SERVERONLY);

    /// <summary>
    /// The time zone of these two times, as an IANA name such as "America/New_York".
    /// UTC is used when the machine does not know the name.
    /// </summary>
    public static readonly CVarDef<string> TimeZone =
        CVarDef.Create("graveshift.roleplay.time_zone", "America/New_York", CVar.SERVERONLY);

    /// <summary>
    /// URL of a Discord webhook that announces when new rounds change to light or medium roleplay. Empty for no announcements.
    /// It is named after the other webhooks, so that server owners find them all in one section.
    /// </summary>
    public static readonly CVarDef<string> DiscordWebhook =
        CVarDef.Create("discord.rp_update_webhook", "", CVar.SERVERONLY | CVar.CONFIDENTIAL);

    /// <summary>
    /// What the webhook says when new rounds change to light roleplay. Empty for the built-in message.
    /// {next} becomes the time of the next change, and {round} a sentence about a round that keeps its old level.
    /// </summary>
    public static readonly CVarDef<string> DiscordLightMessage =
        CVarDef.Create("discord.rp_light_message", "", CVar.SERVERONLY);

    /// <summary>
    /// What the webhook says when new rounds change to medium roleplay. Works like <see cref="DiscordLightMessage"/>.
    /// </summary>
    public static readonly CVarDef<string> DiscordMediumMessage =
        CVarDef.Create("discord.rp_medium_message", "", CVar.SERVERONLY);
}
