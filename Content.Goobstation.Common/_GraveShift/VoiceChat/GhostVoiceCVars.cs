// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Goobstation.Common._GraveShift.VoiceChat;

/// <summary>
/// Settings of voice chat for the dead.
/// </summary>
[CVarDefs]
public sealed class GhostVoiceCVars
{
    /// <summary>
    /// Which radio channels of the living ordinary ghosts hear by voice: "all", "alive" for those their radio had when
    /// they died, or "none". Anything else means "all". A change counts at once.
    /// </summary>
    public static readonly CVarDef<string> Channels =
        CVarDef.Create("voice.ghost_channels", "all", CVar.SERVERONLY | CVar.ARCHIVE, "Which radio channels of the living ghosts hear in voice chat: all, alive (those their radio had when they died) or none. The channel of the dead, admin ghosts and typed radio messages are not affected.");
}
