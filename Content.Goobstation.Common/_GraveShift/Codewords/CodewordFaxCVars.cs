// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Goobstation.Common._GraveShift.Codewords;

/// <summary>
/// Settings of the fax that tells Central Command the round's traitor codewords.
/// </summary>
[CVarDefs]
public sealed class CodewordFaxCVars
{
    /// <summary>
    /// Whether the fax is sent at all.
    /// </summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("graveshift.codeword_fax.enabled", true, CVar.SERVERONLY);

    /// <summary>
    /// The earliest moment it can arrive, in minutes of round time.
    /// </summary>
    public static readonly CVarDef<float> MinMinutes =
        CVarDef.Create("graveshift.codeword_fax.min_minutes", 30f, CVar.SERVERONLY);

    /// <summary>
    /// The latest moment, in minutes of round time.
    /// </summary>
    public static readonly CVarDef<float> MaxMinutes =
        CVarDef.Create("graveshift.codeword_fax.max_minutes", 40f, CVar.SERVERONLY);
}
