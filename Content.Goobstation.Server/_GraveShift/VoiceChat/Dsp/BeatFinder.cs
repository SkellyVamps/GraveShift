// SPDX-License-Identifier: AGPL-3.0-or-later

using System;

namespace Content.Goobstation.Server._GraveShift.VoiceChat.Dsp;

/// <summary>
/// Finds how long one beat of the vocal cords lasts, by looking for the distance after which the sound repeats.
/// </summary>
public sealed class BeatFinder
{
    // Voices between about 57 and 400 Hz, at 16 kHz.
    private const int Shortest = 40;
    private const int Longest = 280;

    // The search first runs on every fourth sample, then again around the best place.
    private const int Coarse = 4;
    private const int Compared = 232;

    private readonly float[] _coarse;
    private readonly float[] _match = new float[Longest / Coarse + 1];
    private float _last = DefaultBeat;

    private const float DefaultBeat = 100f;

    public BeatFinder(int length)
    {
        if (length < Longest + Compared)
            throw new ArgumentException("Too short for the longest beat.", nameof(length));

        _coarse = new float[length / Coarse];
    }

    /// <summary>
    /// The length of a beat in samples, in the middle of the sound given. Without a clear one, the last found.
    /// </summary>
    public float Find(ReadOnlySpan<float> sound)
    {
        for (var i = 0; i < _coarse.Length; i++)
        {
            _coarse[i] = sound[i * Coarse] + sound[i * Coarse + 1] + sound[i * Coarse + 2] + sound[i * Coarse + 3];
        }

        var top = 0f;
        for (var beat = Shortest / Coarse; beat <= Longest / Coarse; beat++)
        {
            _match[beat] = Match(_coarse, beat, Compared / Coarse);
            top = MathF.Max(top, _match[beat]);
        }

        if (top < 0.3f)
            return _last;

        // Two beats repeat as well as one, so the first place that is nearly as good as the best counts.
        var best = Shortest / Coarse;
        while (_match[best] < top * 0.9f)
        {
            best++;
        }

        while (best < Longest / Coarse && _match[best + 1] > _match[best])
        {
            best++;
        }

        var from = Math.Max(best * Coarse - Coarse, Shortest);
        var to = Math.Min(best * Coarse + Coarse, Longest - 1);
        var fine = from;
        var fineMatch = float.MinValue;
        for (var beat = from; beat <= to; beat++)
        {
            var match = Match(sound, beat, Compared);
            if (match > fineMatch)
                (fine, fineMatch) = (beat, match);
        }

        // The top of a curve through the three best places gives parts of a sample.
        var before = Match(sound, fine - 1, Compared);
        var after = Match(sound, fine + 1, Compared);
        var bend = before - 2f * fineMatch + after;
        var offset = bend < 0f ? Math.Clamp(0.5f * (before - after) / bend, -0.5f, 0.5f) : 0f;
        return _last = fine + offset;
    }

    public void Reset()
    {
        _last = DefaultBeat;
    }

    /// <summary>
    /// How alike two stretches this far apart are, at most 1. Both lie around the middle.
    /// </summary>
    private static float Match(ReadOnlySpan<float> sound, int beat, int length)
    {
        var start = (sound.Length - beat - length) / 2;
        var first = sound.Slice(start, length);
        var second = sound.Slice(start + beat, length);
        float product = 0f, a = 0f, b = 0f;
        for (var i = 0; i < first.Length; i++)
        {
            product += first[i] * second[i];
            a += first[i] * first[i];
            b += second[i] * second[i];
        }

        return product / MathF.Sqrt(a * b + 1e-12f);
    }
}
