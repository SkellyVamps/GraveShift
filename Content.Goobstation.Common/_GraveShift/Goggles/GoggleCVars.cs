// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Goobstation.Common._GraveShift.Goggles;

/// <summary>
/// Player settings for goggles.
/// </summary>
[CVarDefs]
public sealed class GoggleCVars
{
    /// <summary>
    /// Whether goggles such as mesons colour the wearer's view while they are switched on.
    /// </summary>
    public static readonly CVarDef<bool> Tint =
        CVarDef.Create("graveshift.goggle_tint", true, CVar.CLIENTONLY | CVar.ARCHIVE);
}
