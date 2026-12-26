// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Goobstation.Common._GraveShift.VoiceChat;

/// <summary>
/// Settings of the voices that characters have in voice chat. All of them count at once.
/// </summary>
[CVarDefs]
public sealed class CharacterVoiceCVars
{
    /// <summary>
    /// When off, everyone is heard with their real voice. What players chose is kept.
    /// </summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("voice.character_voices", true, CVar.SERVER | CVar.REPLICATED | CVar.ARCHIVE, "Whether characters can have a voice of their own in voice chat.");

    /// <summary>
    /// How far a character's pitch may be from the real one, in semitones. More than <see cref="VoiceProfile.MaxPitch"/>
    /// has no effect.
    /// </summary>
    public static readonly CVarDef<float> MaxPitch =
        CVarDef.Create("voice.character_max_pitch", VoiceProfile.MaxPitch, CVar.SERVER | CVar.REPLICATED | CVar.ARCHIVE, "How far a character's pitch may be from the player's own, in semitones, 0 to 4.");

    /// <summary>
    /// How far a character's voice size may be from the real one, in semitones. More than
    /// <see cref="VoiceProfile.MaxFormant"/> has no effect.
    /// </summary>
    public static readonly CVarDef<float> MaxFormant =
        CVarDef.Create("voice.character_max_formant", VoiceProfile.MaxFormant, CVar.SERVER | CVar.REPLICATED | CVar.ARCHIVE, "How far a character's voice size may be from the player's own, in semitones, 0 to 3.");
}
