// SPDX-License-Identifier: AGPL-3.0-or-later

using System;

namespace Content.Goobstation.Server._GraveShift.VoiceChat.Dsp;

/// <summary>
/// Keeps a changed voice as loud as the real one. It compares both over about half a second, weighted like the ear
/// hears them, and slowly turns the changed one up or down.
/// </summary>
public sealed class LoudnessMatcher
{
    private const int Block = 64;
    private const int MaxDelayBlocks = 16;
    private const float MaxGain = 2.8f;
    private const float MinGain = 0.35f;

    // Quieter pieces than this (about -50 dB) are pauses and say nothing about the voice.
    private const float Pause = 1e-5f * Block;

    // Counts as heard before the first word, so that the first pieces do not swing the volume.
    private const float Prior = 1e-4f * Block;

    private readonly float _keep;
    private readonly Meter _before;
    private readonly Meter _after;
    private readonly float[] _delayed = new float[MaxDelayBlocks * 2];
    private readonly int _delay;
    private int _writeBlock;
    private int _readBlock;
    private float _energyBefore = Prior;
    private float _energyAfter = Prior;
    private float _gain = 1f;
    private float _gainStep;

    /// <param name="sampleRate">Samples per second.</param>
    /// <param name="delaySamples">How much later the changed voice comes.</param>
    public LoudnessMatcher(int sampleRate, int delaySamples)
    {
        _delay = Math.Min((delaySamples + Block / 2) / Block, MaxDelayBlocks);
        _keep = MathF.Exp(-Block / (sampleRate * 0.5f));
        _before = new Meter(sampleRate);
        _after = new Meter(sampleRate);
    }

    public float Gain => _gain;

    /// <summary>
    /// Takes the volume over from a matcher that this one replaces.
    /// </summary>
    public void StartFrom(LoudnessMatcher other)
    {
        _gain = other._gain;
        _energyBefore = Prior * _gain * _gain;
    }

    /// <summary>
    /// Listens to the real voice. Call it before <see cref="Apply"/>, with pieces of the same length and at most
    /// 1024 samples.
    /// </summary>
    public void Listen(ReadOnlySpan<float> voice)
    {
        foreach (var x in voice)
        {
            if (_before.Next(x) is not { } energy)
                continue;

            _delayed[_writeBlock % _delayed.Length] = energy;
            _writeBlock = (_writeBlock + 1) % (_delayed.Length * 1024);
        }
    }

    public void Apply(Span<float> changed)
    {
        for (var i = 0; i < changed.Length; i++)
        {
            var measured = _after.Next(changed[i]);
            changed[i] *= _gain;
            _gain += _gainStep;

            if (measured is not { } after)
                continue;

            var before = _delayed[(_readBlock + _delayed.Length - _delay) % _delayed.Length];
            _readBlock = (_readBlock + 1) % (_delayed.Length * 1024);

            if (before > Pause)
            {
                _energyBefore = _energyBefore * _keep + before * (1f - _keep);
                _energyAfter = _energyAfter * _keep + after * (1f - _keep);
            }

            var target = Math.Clamp(MathF.Sqrt(_energyBefore / MathF.Max(_energyAfter, 1e-12f)), MinGain, MaxGain);
            _gainStep = (target - _gain) / (Block * 8);
        }
    }

    /// <summary>
    /// Forgets the sound but keeps the volume found.
    /// </summary>
    public void Reset()
    {
        Array.Clear(_delayed);
        _before.Reset();
        _after.Reset();
        _writeBlock = 0;
        _readBlock = 0;
        _gainStep = 0f;
    }

    /// <summary>
    /// The energy of each block, with the weighting usual for loudness: less bass, a little more treble.
    /// </summary>
    private sealed class Meter(int sampleRate)
    {
        private readonly Biquad _bass = new(BiquadType.HighPass, sampleRate, 60f, 0.5f);
        private readonly Biquad _treble = new(BiquadType.HighShelf, sampleRate, 1500f, 0.7071f, 4f);
        private float _sum;
        private int _count;

        public float? Next(float x)
        {
            var y = _treble.ProcessSample(_bass.ProcessSample(x));
            _sum += y * y;
            if (++_count < Block)
                return null;

            var energy = _sum;
            _sum = 0f;
            _count = 0;
            _bass.Flush();
            _treble.Flush();
            return energy;
        }

        public void Reset()
        {
            _sum = 0f;
            _count = 0;
            _bass.Reset();
            _treble.Reset();
        }
    }
}
