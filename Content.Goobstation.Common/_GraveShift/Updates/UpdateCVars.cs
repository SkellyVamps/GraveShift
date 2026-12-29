// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Goobstation.Common._GraveShift.Updates;

/// <summary>
/// Settings for installing new versions of the server, see Docs/Designs/auto-update.md.
/// </summary>
[CVarDefs]
public sealed partial class UpdateCVars
{
    /// <summary>
    /// The main switch: whether the server looks for new releases and can install them. It also needs the start script
    /// (Tools/_GraveShift/pelican/start.sh) and a server that comes from one of our releases.
    /// </summary>
    public static readonly CVarDef<bool> Watch =
        CVarDef.Create("graveshift.update.watch", false, CVar.SERVERONLY);

    /// <summary>
    /// Address of the Discord webhook through which the start script tells staff what became of an update while the game is off.
    /// Without one that works, no update is approved. Whoever knows the address can write there, so it never goes into a log.
    /// </summary>
    public static readonly CVarDef<string> Webhook =
        CVarDef.Create("graveshift.update.webhook", "", CVar.SERVERONLY | CVar.CONFIDENTIAL);

    /// <summary>
    /// How much the panel lets the folder of the server grow, in MB. Pelican writes the number into the config before each start.
    /// -1 = unknown, then no update is approved. 0 = no limit.
    /// </summary>
    public static readonly CVarDef<int> DiskLimitMb =
        CVarDef.Create("graveshift.update.disk_limit_mb", -1, CVar.SERVERONLY);

    /// <summary>
    /// How many minutes the server has to be empty before it restarts for an approved update.
    /// </summary>
    public static readonly CVarDef<int> EmptyMinutes =
        CVarDef.Create("graveshift.update.empty_minutes", 5, CVar.SERVERONLY);

    /// <summary>
    /// How fast a new version is downloaded during the round. 0 = no limit.
    /// </summary>
    public static readonly CVarDef<int> DownloadKbPerSecond =
        CVarDef.Create("graveshift.update.download_kb_per_second", 8192, CVar.SERVERONLY);

    /// <summary>
    /// Channel in which the Night Clerk shows new releases to staff, with a button to install them. If it is empty, there are no such
    /// messages, and the command "serverupdate" still works.
    /// </summary>
    public static readonly CVarDef<string> Channel =
        CVarDef.Create("discord.update_channel_id", "", CVar.SERVERONLY);

    /// <summary>
    /// How the connection to PostgreSQL is encrypted, for the game and for the copy before an update: "prefer" = if the database offers it,
    /// "require" = always, "verify-full" = always, and the certificate has to belong to the host.
    /// </summary>
    public static readonly CVarDef<string> DatabaseSslMode =
        CVarDef.Create("database.graveshift_ssl_mode", "prefer", CVar.SERVERONLY);

    /// <summary>
    /// File with the certificate that has signed the one of the database, for "verify-full". Empty = those that the system trusts.
    /// </summary>
    public static readonly CVarDef<string> DatabaseSslRootCertificate =
        CVarDef.Create("database.graveshift_ssl_root_certificate", "", CVar.SERVERONLY);

    /// <summary>
    /// Whether the server may start on a PostgreSQL database that a newer version has already changed. Normally it refuses, because an
    /// older version can break data that it doesn't know. Only for somebody who knows that the two versions fit together.
    /// </summary>
    public static readonly CVarDef<bool> AllowNewerDatabase =
        CVarDef.Create("database.graveshift_allow_newer", false, CVar.SERVERONLY);
}
