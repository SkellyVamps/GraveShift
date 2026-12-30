// SPDX-License-Identifier: MIT
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f)

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// How voice passes a structure while it blocks air, such as a closed door or a window. Structures that block air
/// without this component, such as walls, use the server's default barrier settings, which stop voice.
/// </summary>
[RegisterComponent]
public sealed partial class VoiceAcousticBarrierComponent : Component
{
    /// <summary>
    /// Extra distance, in tiles, that the voice has to carry to get through.
    /// </summary>
    [DataField]
    public float Penalty = 4f;

    /// <summary>
    /// Muffling from 0 to 1.
    /// </summary>
    [DataField]
    public float Muffle = 0.6f;

    /// <summary>
    /// Stops voice completely.
    /// </summary>
    [DataField]
    public bool Blocks;
}
