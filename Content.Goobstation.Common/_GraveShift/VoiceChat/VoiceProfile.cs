// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT License,
// Copyright (c) 2017-2026 Space Wizards Federation, text in LICENSES/MIT.txt. Changed for GraveShift (16 kHz).

using System;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Goobstation.Common._GraveShift.VoiceChat;

/// <summary>
/// How a character's voice differs from the player's own: settings for effects laid over whatever the microphone
/// picks up. All zero means the player's real voice.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public partial struct VoiceProfile : IEquatable<VoiceProfile>
{
    /// <summary>The furthest the pitch may move, in semitones. A server setting may lower it, never raise it.</summary>
    public const float MaxPitch = 4f;

    /// <summary>The furthest the voice size may move, in semitones.</summary>
    public const float MaxFormant = 3f;

    public const float MaxRoughness = 0.6f;
    public const float MaxBreathiness = 0.6f;

    /// <summary>Pitch, in semitones.</summary>
    [DataField]
    public float Pitch;

    /// <summary>Voice size, in semitones. Positive sounds like a smaller person, negative like a larger one.</summary>
    [DataField]
    public float Formant;

    /// <summary>From -1 (dark, warm) to 1 (bright, thin).</summary>
    [DataField]
    public float Brightness;

    /// <summary>Gravelly irregularity, 0 to <see cref="MaxRoughness"/>.</summary>
    [DataField]
    public float Roughness;

    /// <summary>Breath mixed into the voice, 0 to <see cref="MaxBreathiness"/>.</summary>
    [DataField]
    public float Breathiness;

    /// <summary>Talking through the nose, 0 to 1.</summary>
    [DataField]
    public float Nasality;

    /// <summary>Shaky voice, 0 to 1.</summary>
    [DataField]
    public float Tremble;

    public static readonly VoiceProfile Neutral = default;

    public VoiceProfile(float pitch, float formant, float brightness = 0, float roughness = 0, float breathiness = 0,
        float nasality = 0, float tremble = 0)
    {
        Pitch = pitch;
        Formant = formant;
        Brightness = brightness;
        Roughness = roughness;
        Breathiness = breathiness;
        Nasality = nasality;
        Tremble = tremble;
    }

    public readonly bool IsNeutral => this == Neutral;

    public readonly bool NeedsShifter => Pitch != 0 || Formant != 0;

    public readonly VoiceProfile Clamped()
    {
        return Clamped(MaxPitch, MaxFormant);
    }

    /// <summary>
    /// Brings every value into the allowed range. Invalid numbers and amounts too small to hear become 0, so that
    /// such a voice counts as neutral.
    /// </summary>
    public readonly VoiceProfile Clamped(float maxPitch, float maxFormant)
    {
        maxPitch = Clean(maxPitch, 0f, MaxPitch, 0f);
        maxFormant = Clean(maxFormant, 0f, MaxFormant, 0f);
        return new VoiceProfile(
            Clean(Pitch, -maxPitch, maxPitch, 0.05f),
            Clean(Formant, -maxFormant, maxFormant, 0.05f),
            Clean(Brightness, -1f, 1f, 0.01f),
            Clean(Roughness, 0f, MaxRoughness, 0.01f),
            Clean(Breathiness, 0f, MaxBreathiness, 0.01f),
            Clean(Nasality, 0f, 1f, 0.01f),
            Clean(Tremble, 0f, 1f, 0.01f));
    }

    private static float Clean(float value, float min, float max, float audible)
    {
        if (!float.IsFinite(value) || MathF.Abs(value) < audible)
            return 0f;

        return Math.Clamp(value, min, max);
    }

    public readonly bool Equals(VoiceProfile other)
    {
        return Pitch.Equals(other.Pitch)
               && Formant.Equals(other.Formant)
               && Brightness.Equals(other.Brightness)
               && Roughness.Equals(other.Roughness)
               && Breathiness.Equals(other.Breathiness)
               && Nasality.Equals(other.Nasality)
               && Tremble.Equals(other.Tremble);
    }

    public override readonly bool Equals(object? obj)
    {
        return obj is VoiceProfile other && Equals(other);
    }

    public override readonly int GetHashCode()
    {
        return HashCode.Combine(Pitch, Formant, Brightness, Roughness, Breathiness, Nasality, Tremble);
    }

    public static bool operator ==(VoiceProfile a, VoiceProfile b)
    {
        return a.Equals(b);
    }

    public static bool operator !=(VoiceProfile a, VoiceProfile b)
    {
        return !a.Equals(b);
    }

    public override readonly string ToString()
    {
        return $"pitch {Pitch:0.##}, size {Formant:0.##}, brightness {Brightness:0.##}, roughness {Roughness:0.##}, breath {Breathiness:0.##}, nasal {Nasality:0.##}, tremble {Tremble:0.##}";
    }
}
