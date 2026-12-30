// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// A handheld radio or intercom that players can talk into while they hold a key or a button, with a volume for the
/// voices its speaker plays.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VoiceRadioDeviceComponent : Component
{
    /// <summary>
    /// From 0 to 1. See <see cref="VoiceRadioVolume"/>.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float Volume = VoiceRadioVolume.Start;
}

/// <summary>
/// What the volume of a radio's speaker means. Up to <see cref="Quiet"/> it carries like a whisper, above that like
/// somebody talking.
/// </summary>
public static class VoiceRadioVolume
{
    /// <summary>
    /// The highest quiet volume. Here a speaker sounds as one without a volume does.
    /// </summary>
    public const float Quiet = 0.2f;

    /// <summary>
    /// The volume of a new device.
    /// </summary>
    public const float Start = 0.5f;

    private const float LowestLoudGain = 0.7f;

    public static bool IsLoud(float volume)
    {
        return volume > Quiet;
    }

    public static float GetRange(float volume, float whisper, float talk)
    {
        return IsLoud(volume) ? talk : MathF.Min(whisper, talk);
    }

    /// <summary>
    /// How loud the voice is close to the speaker, from 0 to 1.
    /// </summary>
    public static float GetGain(float volume)
    {
        return IsLoud(volume)
            ? MathHelper.Lerp(LowestLoudGain, 1f, Math.Min((volume - Quiet) / (1f - Quiet), 1f))
            : Math.Max(volume, 0f) / Quiet;
    }
}
