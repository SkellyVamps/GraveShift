// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// What the walls, doors, windows and air between a speaker and one listener do to the voice. The volume comes on top
/// of the normal fall-off over distance, so open air is <see cref="Clean"/>. Both values are in steps, so that
/// listeners can still be grouped into few messages.
/// </summary>
public readonly record struct VoiceAcoustic(byte Gain, byte Muffle)
{
    public const byte Steps = 15;

    public static readonly VoiceAcoustic Clean = new(Steps, 0);

    public float GainFactor => Math.Min(Gain, Steps) / (float) Steps;
    public float MuffleFactor => Math.Min(Muffle, Steps) / (float) Steps;

    /// <summary>
    /// The volume never rounds down to nothing: whoever the server decided can hear gets something.
    /// </summary>
    public static VoiceAcoustic From(float gain, float muffle)
    {
        return new VoiceAcoustic(
            (byte) Math.Clamp((int) MathF.Round(gain * Steps), 1, Steps),
            (byte) Math.Clamp((int) MathF.Round(muffle * Steps), 0, Steps));
    }
}
