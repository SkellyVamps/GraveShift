// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared._GraveShift.VoiceChat;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// Puts a voice in one ear. The engine has no panning, so the sound is given two channels with one of them silent.
/// </summary>
public static class VoiceEarAudio
{
    public static bool IsOneEar(VoiceEar ear)
    {
        return ear is VoiceEar.Left or VoiceEar.Right;
    }

    /// <summary>
    /// Writes left and right samples in turn. <paramref name="stereo"/> takes twice as many samples as there are in
    /// <paramref name="mono"/>.
    /// </summary>
    public static void ToStereo(ReadOnlySpan<short> mono, VoiceEar ear, Span<short> stereo)
    {
        for (var i = 0; i < mono.Length; i++)
        {
            stereo[2 * i] = ear is VoiceEar.Left or VoiceEar.Both ? mono[i] : (short) 0;
            stereo[2 * i + 1] = ear is VoiceEar.Right or VoiceEar.Both ? mono[i] : (short) 0;
        }
    }
}
