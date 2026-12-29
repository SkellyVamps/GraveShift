// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Goobstation.Common._GraveShift.Updates;

/// <summary>
/// Settings for installing new versions of the server.
/// </summary>
[CVarDefs]
public sealed partial class UpdateCVars
{
    /// <summary>
    /// Whether the server may start on a PostgreSQL database that a newer version has already changed. Normally it refuses, because an
    /// older version can break data that it doesn't know. Only for somebody who knows that the two versions fit together.
    /// </summary>
    public static readonly CVarDef<bool> AllowNewerDatabase =
        CVarDef.Create("database.graveshift_allow_newer", false, CVar.SERVERONLY);
}
