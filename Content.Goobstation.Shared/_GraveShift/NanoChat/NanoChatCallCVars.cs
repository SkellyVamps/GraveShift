// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Goobstation.Shared._GraveShift.NanoChat;

/// <summary>
/// Settings of NanoChat calls. All can be changed during a round.
/// </summary>
[CVarDefs]
public sealed class NanoChatCallCVars
{
    /// <summary>
    /// Whether people can call each other. Switching it off ends the running calls.
    /// </summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("graveshift.nanochat.calls", true, CVar.SERVERONLY);

    /// <summary>
    /// How long a PDA rings before the call is given up, in seconds.
    /// </summary>
    public static readonly CVarDef<float> RingTime =
        CVarDef.Create("graveshift.nanochat.ring_time", 30f, CVar.SERVERONLY);

    /// <summary>
    /// How long one person has to wait before ringing the same person again, in seconds.
    /// </summary>
    public static readonly CVarDef<float> RingCooldown =
        CVarDef.Create("graveshift.nanochat.ring_cooldown", 10f, CVar.SERVERONLY);
}
