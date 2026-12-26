// SPDX-License-Identifier: MIT
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f)

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// How much shorter voice carries out of, or into, something with a person inside. The muffled sound of someone in a
/// container is added separately by the voice chat effects, and a container never stops voice on its own.
/// </summary>
[RegisterComponent]
public sealed partial class VoiceContainerAcousticsComponent : Component
{
    /// <summary>
    /// Extra distance in tiles.
    /// </summary>
    [DataField]
    public float Penalty = 1.5f;
}
