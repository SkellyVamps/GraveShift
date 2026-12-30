// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.ViewVariables;

namespace Content.Goobstation.Common._GraveShift.VoiceChat;

/// <summary>
/// The voice that belongs to a body. Only the server has it: other players' programs must not learn the numbers.
/// </summary>
[RegisterComponent]
public sealed partial class VoiceCharacterComponent : Component
{
    /// <summary>
    /// As the player chose it. The limits of the server are applied when somebody talks.
    /// </summary>
    [ViewVariables]
    public VoiceProfile Voice;

    /// <summary>
    /// Whether the species of the body colours the voice.
    /// </summary>
    [ViewVariables]
    public bool SpeciesEffect;

    /// <summary>
    /// Who chose this voice. Copies of the body keep it, so that an admin can find them all.
    /// </summary>
    [ViewVariables]
    public NetUserId? ChosenBy;
}
