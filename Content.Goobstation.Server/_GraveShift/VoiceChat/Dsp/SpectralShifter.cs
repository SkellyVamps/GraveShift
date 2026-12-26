// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT License,
// Copyright (c) 2017-2026 Space Wizards Federation, text in LICENSES/MIT.txt. Changed for GraveShift (16 kHz).

using System;

namespace Content.Goobstation.Server._GraveShift.VoiceChat.Dsp;

/// <summary>
/// Moves pitch and voice size separately.
/// </summary>
/// <remarks>
/// Each piece of sound is split into a smooth outline (the resonances, roughly "who is talking") and the fine lines
/// in it (the note being spoken). The lines move by the pitch ratio, the outline by the size ratio. All bins around
/// one line move together, and all lines stay in step with each other: they are turned as if the piece came a little
/// earlier or later, by less than one beat of the voice. Without that the voice sounds washed out, like in a tin.
/// The outline is an average over exactly one beat rate of the voice. Narrower, and single lines would show in it;
/// wider, and real resonances would count as lines and move with the pitch, like a tape played too fast.
/// The result comes <see cref="Latency"/> samples late (32 ms).
/// </remarks>
public sealed class SpectralShifter : IVoiceProcessor
{
    public const int Latency = FrameSize;

    private const int FrameSize = 512;
    private const int Oversample = 4;
    private const int Hop = FrameSize / Oversample;
    private const int Half = FrameSize / 2;

    // How much of a piece is kept for the next one.
    private const int Overlap = FrameSize - Hop;

    // The narrowest average that gives the outline, in bins. One line is already about this wide.
    private const float NarrowestOutline = 3f;

    // About how wide the window makes a single line, in bins.
    private const float LineWidth = 2f;

    // From here up (about 5 kHz) speech is mostly hiss, which has no pitch. Leaving it in place keeps "s" and "t" clear.
    private const int PitchedBins = 160;

    private readonly Fft _fft = new(FrameSize);
    private readonly float[] _window = new float[FrameSize];

    private readonly float[] _inFifo = new float[FrameSize];
    private readonly float[] _outFifo = new float[Hop];
    private readonly float[] _outAccum = new float[FrameSize];
    private readonly float[] _re = new float[FrameSize];
    private readonly float[] _im = new float[FrameSize];
    private readonly float[] _srcRe = new float[Half + 1];
    private readonly float[] _srcIm = new float[Half + 1];
    private readonly float[] _mag = new float[Half + 1];
    private readonly float[] _lastRe = new float[Half + 1];
    private readonly float[] _lastIm = new float[Half + 1];
    private readonly float[] _envelope = new float[Half + 1];
    private readonly float[] _prefix = new float[Half + 3];

    private readonly BeatFinder _beat = new(FrameSize);

    private int _rover;

    // How many samples earlier the piece has to sound to continue the last one. Always less than one beat.
    private float _ahead;

    public float PitchRatio { get; private set; } = 1f;
    public float FormantRatio { get; private set; } = 1f;

    public SpectralShifter(float pitch, float formant)
    {
        SetSemitones(pitch, formant);

        for (var i = 0; i < FrameSize; i++)
        {
            _window[i] = 0.5f - 0.5f * MathF.Cos(2f * MathF.PI * i / FrameSize);
        }
    }

    /// <summary>
    /// Can be called while sound is running; the change blends in.
    /// </summary>
    public void SetSemitones(float pitch, float formant)
    {
        PitchRatio = MathF.Pow(2f, pitch / 12f);
        FormantRatio = MathF.Pow(2f, formant / 12f);
    }

    public void Process(Span<float> buffer)
    {
        for (var i = 0; i < buffer.Length; i++)
        {
            _inFifo[Overlap + _rover] = buffer[i];
            buffer[i] = _outFifo[_rover];

            if (++_rover < Hop)
                continue;

            _rover = 0;
            ProcessFrame();

            Array.Copy(_outAccum, _outFifo, Hop);
            Array.Copy(_outAccum, Hop, _outAccum, 0, Overlap);
            Array.Clear(_outAccum, Overlap, Hop);
            Array.Copy(_inFifo, Hop, _inFifo, 0, Overlap);
        }
    }

    private void ProcessFrame()
    {
        for (var k = 0; k < FrameSize; k++)
        {
            _re[k] = _inFifo[k] * _window[k];
            _im[k] = 0f;
        }

        _fft.Transform(_re, _im, false);

        for (var k = 0; k <= Half; k++)
        {
            _srcRe[k] = _re[k];
            _srcIm[k] = _im[k];
            _mag[k] = MathF.Sqrt(_re[k] * _re[k] + _im[k] * _im[k]);
        }

        // The first average takes in exactly one line everywhere, which leaves steps between the lines. The second
        // turns the steps into slopes. Lines are wide themselves, so it needs less for that.
        var beat = _beat.Find(_inFifo);
        var spacing = FrameSize / beat;
        Average(_mag, _envelope, MathF.Max(spacing, NarrowestOutline));
        if (spacing > LineWidth + 1f)
            Average(_envelope, _envelope, spacing - LineWidth);

        Array.Clear(_re);
        Array.Clear(_im);

        // Also with an unchanged pitch, so that a change to it blends in cleanly.
        MovePitch(beat);

        _fft.Transform(_re, _im, true);

        // Hann windows on the way in and out, squared and overlapped four times, sum to 1.5. The factor 2 stands for
        // the negative frequencies, which are left out.
        const float scale = 2f / (FrameSize * 1.5f);
        for (var k = 0; k < FrameSize; k++)
        {
            _outAccum[k] += scale * _window[k] * _re[k];
        }
    }

    private void MovePitch(float beat)
    {
        const float advance = 2f * MathF.PI * Hop / FrameSize;

        // A higher voice needs its beats sooner. As they are all alike, whole beats can be left out or repeated.
        _ahead += (PitchRatio - 1f) * Hop;
        _ahead -= MathF.Round(_ahead / beat) * beat;

        var start = 0;
        while (start <= Half)
        {
            // One line: from the valley at start over the top to the next valley.
            var peak = start;
            while (peak < Half && _mag[peak + 1] >= _mag[peak])
            {
                peak++;
            }

            var end = peak;
            while (end < Half && _mag[end + 1] < _mag[end])
            {
                end++;
            }

            // The true frequency of the line, in bins, from how far its phase moved since the last piece.
            var moved = MathF.Atan2(_srcIm[peak] * _lastRe[peak] - _srcRe[peak] * _lastIm[peak],
                _srcRe[peak] * _lastRe[peak] + _srcIm[peak] * _lastIm[peak]);
            var frequency = peak + WrapPhase(moved - peak * advance) / advance;
            var shift = frequency * (PitchRatio - 1f);
            var bins = (int) MathF.Round(shift);

            var turn = frequency * _ahead * (2f * MathF.PI / FrameSize);

            // Whole bins are moved; the rest is corrected so that it is exact in the middle of the piece.
            var (sin, cos) = MathF.SinCos(turn + MathF.PI * (shift - bins));
            var gain = Gain(peak, peak + bins);
            for (var k = start; k <= end; k++)
            {
                var target = k + bins;
                if (target is >= 0 and < PitchedBins)
                    Add(k, target, cos * gain, sin * gain);
            }

            start = end + 1;
        }

        for (var k = PitchedBins; k <= Half; k++)
        {
            Add(k, k, Gain(k, k), 0f);
        }

        Array.Copy(_srcRe, _lastRe, Half + 1);
        Array.Copy(_srcIm, _lastIm, Half + 1);
    }

    /// <summary>
    /// A moving average over so many bins, which need not be a whole number.
    /// </summary>
    private void Average(float[] from, float[] to, float width)
    {
        _prefix[0] = 0f;
        for (var k = 0; k <= Half; k++)
        {
            _prefix[k + 1] = _prefix[k] + from[k];
        }

        // Past the end nothing is added.
        _prefix[Half + 2] = _prefix[Half + 1];

        for (var k = 0; k <= Half; k++)
        {
            var low = MathF.Max(k + 0.5f - width * 0.5f, 0f);
            var high = MathF.Min(k + 0.5f + width * 0.5f, Half + 1);
            to[k] = MathF.Max((SumBelow(high) - SumBelow(low)) / (high - low), 1e-6f);
        }
    }

    private float SumBelow(float place)
    {
        var whole = (int) place;
        return _prefix[whole] + (_prefix[whole + 1] - _prefix[whole]) * (place - whole);
    }

    /// <summary>
    /// How much louder or quieter something gets when it moves to another place under the outline.
    /// </summary>
    private float Gain(int from, int to)
    {
        var source = Math.Clamp(to / FormantRatio, 0f, Half);
        var index = Math.Min((int) source, Half - 1);
        var fraction = source - index;
        var outline = _envelope[index] + (_envelope[index + 1] - _envelope[index]) * fraction;

        // The lower limit is for whistling: one single line has no outline to move into and would vanish.
        // The upper one keeps the faint noise beside it from being blown up in its place.
        return Math.Clamp(outline / _envelope[from], 0.1f, 32f);
    }

    private void Add(int from, int to, float cos, float sin)
    {
        // These two have no counterpart among the negative frequencies.
        var share = to is 0 or Half ? 0.5f : 1f;
        _re[to] += share * (_srcRe[from] * cos - _srcIm[from] * sin);
        _im[to] += share * (_srcRe[from] * sin + _srcIm[from] * cos);
    }

    private static float WrapPhase(float phase)
    {
        return phase - 2f * MathF.PI * MathF.Floor((phase + MathF.PI) / (2f * MathF.PI));
    }

    public void Reset()
    {
        Array.Clear(_inFifo);
        Array.Clear(_outFifo);
        Array.Clear(_outAccum);
        Array.Clear(_lastRe);
        Array.Clear(_lastIm);
        _beat.Reset();
        _ahead = 0f;
        _rover = 0;
    }
}
