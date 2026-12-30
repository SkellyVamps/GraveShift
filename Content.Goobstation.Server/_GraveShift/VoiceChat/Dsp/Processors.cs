// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT License,
// Copyright (c) 2017-2026 Space Wizards Federation, text in LICENSES/MIT.txt. Changed for GraveShift (16 kHz).

using System;

namespace Content.Goobstation.Server._GraveShift.VoiceChat.Dsp;

/// <summary>
/// Follows how loud a signal is, with separate times for rising and falling.
/// </summary>
public struct EnvelopeFollower
{
    private readonly float _attack;
    private readonly float _release;
    public float Value;

    public EnvelopeFollower(int sampleRate, float attackMs, float releaseMs)
    {
        _attack = Coefficient(sampleRate, attackMs);
        _release = Coefficient(sampleRate, releaseMs);
        Value = 0f;
    }

    public static float Coefficient(int sampleRate, float ms)
    {
        return ms <= 0f ? 0f : MathF.Exp(-1f / (sampleRate * ms / 1000f));
    }

    public float Next(float x)
    {
        var level = MathF.Abs(x);
        var coefficient = level > Value ? _attack : _release;
        Value = coefficient * Value + (1f - coefficient) * level;
        if (Value < 1e-15f)
            Value = 0f;
        return Value;
    }
}

/// <summary>
/// Soft distortion.
/// </summary>
public sealed class DistortionProcessor(float drive, float mix) : IVoiceProcessor
{
    private readonly float _drive = MathF.Max(1f, drive);

    public void Process(Span<float> buffer)
    {
        for (var i = 0; i < buffer.Length; i++)
        {
            var x = buffer[i];
            buffer[i] = x + (MathF.Tanh(x * _drive) - x) * mix;
        }
    }

    public void Reset()
    {
    }
}

/// <summary>
/// Multiplies part of the signal by a sine tone: metallic.
/// </summary>
public sealed class RingModulatorProcessor(int sampleRate, float frequency, float mix) : IVoiceProcessor
{
    private readonly float _step = 2f * MathF.PI * frequency / sampleRate;
    private float _phase;

    public void Process(Span<float> buffer)
    {
        for (var i = 0; i < buffer.Length; i++)
        {
            var x = buffer[i];
            buffer[i] = x + (x * MathF.Sin(_phase) - x) * mix;
            _phase += _step;
            if (_phase > 2f * MathF.PI)
                _phase -= 2f * MathF.PI;
        }
    }

    public void Reset()
    {
        _phase = 0f;
    }
}

/// <summary>
/// Lets the loudness swing. With jitter the swing is irregular, which sounds rough.
/// </summary>
public sealed class TremoloProcessor(int sampleRate, float rate, float depth, float jitter, int seed) : IVoiceProcessor
{
    private readonly float _baseStep = 2f * MathF.PI * rate / sampleRate;
    private VoiceRandom _random = new(seed);
    private float _phase;
    private float _rateNow = 1f;
    private float _rateTarget = 1f;
    private int _counter;

    public void Process(Span<float> buffer)
    {
        for (var i = 0; i < buffer.Length; i++)
        {
            if (jitter > 0f && (_counter++ & 63) == 0)
            {
                if (MathF.Abs(_rateNow - _rateTarget) < 0.05f)
                    _rateTarget = 1f + _random.NextBipolar() * jitter;

                _rateNow += (_rateTarget - _rateNow) * 0.3f;
            }

            buffer[i] *= 1f - depth * (0.5f + 0.5f * MathF.Sin(_phase));
            _phase += _baseStep * _rateNow;
            if (_phase > 2f * MathF.PI)
                _phase -= 2f * MathF.PI;
        }
    }

    public void Reset()
    {
        _phase = 0f;
    }
}

/// <summary>
/// Remembers the last samples and reads between them.
/// </summary>
public sealed class DelayLine
{
    private readonly float[] _buffer;
    private readonly int _mask;
    private int _write;

    public DelayLine(int maxSamples)
    {
        var size = 8;
        while (size < maxSamples + 4)
        {
            size *= 2;
        }

        _buffer = new float[size];
        _mask = size - 1;
    }

    public void Write(float x)
    {
        _buffer[_write] = x;
        _write = (_write + 1) & _mask;
    }

    /// <summary>
    /// The sample written <paramref name="delay"/> samples ago (2 or more; 1 is the newest). Uses four neighbours,
    /// because two would swallow the high sounds at 16 kHz.
    /// </summary>
    public float Read(float delay)
    {
        delay = Math.Clamp(delay, 2f, _mask - 2);
        var whole = (int) delay;
        var t = delay - whole;
        var position = _write - whole;
        var newer = _buffer[(position + 1) & _mask];
        var a = _buffer[position & _mask];
        var b = _buffer[(position - 1) & _mask];
        var older = _buffer[(position - 2) & _mask];

        var c1 = 0.5f * (b - newer);
        var c2 = newer - 2.5f * a + 2f * b - 0.5f * older;
        var c3 = 0.5f * (older - newer) + 1.5f * (a - b);
        return ((c3 * t + c2) * t + c1) * t + a;
    }

    public void Clear()
    {
        Array.Clear(_buffer);
    }
}

/// <summary>
/// Short feedback: the ring of a tube, a beak or the inside of a helmet.
/// </summary>
public sealed class CombProcessor(int sampleRate, float delayMs, float feedback, float mix) : IVoiceProcessor
{
    private readonly DelayLine _line = new((int) (sampleRate * delayMs / 1000f) + 1);
    private readonly float _delay = MathF.Max(2f, MathF.Round(sampleRate * delayMs / 1000f));
    private readonly float _feedback = Math.Clamp(feedback, -0.9f, 0.9f);

    public void Process(Span<float> buffer)
    {
        for (var i = 0; i < buffer.Length; i++)
        {
            var x = buffer[i];
            var y = x + _line.Read(_delay) * _feedback;
            if (MathF.Abs(y) < 1e-15f)
                y = 0f;
            _line.Write(y);
            buffer[i] = x + (y - x) * mix;
        }
    }

    public void Reset()
    {
        _line.Clear();
    }
}

/// <summary>
/// A delay that swings: a wavering pitch when it replaces the voice, a wobble when mixed with it.
/// </summary>
public sealed class ModulatedDelayProcessor(int sampleRate, float baseDelayMs, float depthMs, float rate, float mix)
    : IVoiceProcessor
{
    private readonly DelayLine _line = new((int) (sampleRate * (baseDelayMs + depthMs) / 1000f) + 2);
    private readonly float _base = sampleRate * baseDelayMs / 1000f;
    private readonly float _depth = sampleRate * depthMs / 1000f;
    private readonly float _step = 2f * MathF.PI * rate / sampleRate;
    private float _phase;

    public void Process(Span<float> buffer)
    {
        for (var i = 0; i < buffer.Length; i++)
        {
            var x = buffer[i];
            _line.Write(x);
            var delayed = _line.Read(_base + _depth * (0.5f + 0.5f * MathF.Sin(_phase)));
            _phase += _step;
            if (_phase > 2f * MathF.PI)
                _phase -= 2f * MathF.PI;

            buffer[i] = x + (delayed - x) * mix;
        }
    }

    public void Reset()
    {
        _line.Clear();
        _phase = 0f;
    }
}

/// <summary>
/// Breath or hiss that is only there while the voice is.
/// </summary>
public sealed class BreathProcessor : IVoiceProcessor
{
    private readonly int _sampleRate;
    private readonly float _level;
    private readonly Biquad _low;
    private readonly Biquad _high;
    private VoiceRandom _random;
    private EnvelopeFollower _envelope;

    public BreathProcessor(int sampleRate, float level, float lowCut, float highCut, int seed)
    {
        _sampleRate = sampleRate;
        _level = level;
        _low = new Biquad(BiquadType.HighPass, sampleRate, lowCut);
        _high = new Biquad(BiquadType.LowPass, sampleRate, highCut);
        _random = new VoiceRandom(seed);
        _envelope = new EnvelopeFollower(sampleRate, 5f, 60f);
    }

    public void Process(Span<float> buffer)
    {
        for (var i = 0; i < buffer.Length; i++)
        {
            var noise = _high.ProcessSample(_low.ProcessSample(_random.NextBipolar()));
            buffer[i] += noise * _level * _envelope.Next(buffer[i]);
        }
    }

    public void Reset()
    {
        _envelope = new EnvelopeFollower(_sampleRate, 5f, 60f);
        _low.Reset();
        _high.Reset();
    }
}

/// <summary>
/// Small irregular clicks that are only there while the voice is.
/// </summary>
public sealed class ChitterProcessor(int sampleRate, float ratePerSecond, float level, int seed) : IVoiceProcessor
{
    private readonly float _chance = ratePerSecond / sampleRate;
    private readonly float _decay = EnvelopeFollower.Coefficient(sampleRate, 2f);
    private readonly Biquad _colour = new(BiquadType.BandPass, sampleRate, 3200f, 1.2f);
    private VoiceRandom _random = new(seed);
    private EnvelopeFollower _envelope = new(sampleRate, 5f, 60f);
    private float _impulse;

    public void Process(Span<float> buffer)
    {
        for (var i = 0; i < buffer.Length; i++)
        {
            var loudness = _envelope.Next(buffer[i]);
            if (_random.NextFloat() < _chance)
                _impulse = (0.5f + 0.5f * _random.NextFloat()) * level * loudness;

            buffer[i] += _colour.ProcessSample(_impulse * _random.NextBipolar());
            _impulse = _impulse < 1e-15f ? 0f : _impulse * _decay;
        }
    }

    public void Reset()
    {
        _impulse = 0f;
        _envelope = new EnvelopeFollower(sampleRate, 5f, 60f);
        _colour.Reset();
    }
}
