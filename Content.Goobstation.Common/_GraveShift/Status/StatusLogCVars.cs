// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Goobstation.Common._GraveShift.Status;

[CVarDefs]
public sealed class StatusLogCVars
{
    /// <summary>
    /// IP addresses, with commas between them, whose questions for "/status" are not written into the log. Meant for a monitor.
    /// </summary>
    public static readonly CVarDef<string> QuietAddresses =
        CVarDef.Create("status.quiet_addresses", "", CVar.SERVERONLY);
}
