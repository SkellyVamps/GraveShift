// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Common._GraveShift.VoiceChat;

/// <summary>
/// What someone wears over the mouth, each with its own sound.
/// </summary>
[Serializable, NetSerializable]
public enum VoiceCovering : byte
{
    None,

    /// <summary>Balaclava, bandana, scarf, surgical mask.</summary>
    Cloth,

    GasMask,
    PlagueMask,

    /// <summary>A closed helmet, such as that of a space suit.</summary>
    Helmet,
}

/// <summary>
/// Everything that shapes a character's voice. The default value leaves the voice untouched.
/// </summary>
public readonly record struct CharacterVoiceSettings(
    VoiceProfile Voice,
    VoiceSpeciesColour Species = VoiceSpeciesColour.None,
    VoiceCovering Covering = VoiceCovering.None);
