// SPDX-License-Identifier: AGPL-3.0-or-later

using System;

namespace Content.Goobstation.Server._GraveShift.VoiceChat.Dsp;

/// <summary>
/// The last step: nothing gets louder than <see cref="Ceiling"/>. It looks a moment ahead and turns the volume down
/// smoothly before a peak instead of cutting it off. The result comes <see cref="Latency"/> samples late (4 ms).
/// </summary>
public sealed class PeakLimiter : IVoiceProcessor
{
    /// <summary>1 dB below the loudest possible sample.</summary>
    public const float Ceiling = 0.891f;

    public const int Latency = Block * 2;

    private const int Block = 32;

    // How far the volume may rise again per block; about 60 ms from half to full.
    private const float Rise = 1.024f;

    private float[] _playing = new float[Block];
    private float[] _waiting = new float[Block];
    private float[] _filling = new float[Block];
    private int _position;
    private float _allowedWaiting = 1f;
    private float _gain = 1f;
    private float _step;

    public void Process(Span<float> buffer)
    {
        for (var i = 0; i < buffer.Length; i++)
        {
            var x = buffer[i];
            _filling[_position] = float.IsFinite(x) ? Math.Clamp(x, -100f, 100f) : 0f;
            buffer[i] = Math.Clamp(_playing[_position] * _gain, -Ceiling, Ceiling);
            _gain += _step;

            if (++_position < Block)
                continue;

            _position = 0;
            NextBlock();
        }
    }

    private void NextBlock()
    {
        var peak = 0f;
        foreach (var x in _filling)
        {
            peak = MathF.Max(peak, MathF.Abs(x));
        }

        // The waiting block plays next. Its volume runs in a straight line to a value that suits both it and the block
        // after it, so it is low enough all the way.
        var allowedFilling = peak > Ceiling ? Ceiling / peak : 1f;
        var end = MathF.Min(MathF.Min(_allowedWaiting, allowedFilling), _gain * Rise);
        _step = (end - _gain) / Block;
        _allowedWaiting = allowedFilling;

        (_playing, _waiting, _filling) = (_waiting, _filling, _playing);
    }

    public void Reset()
    {
        Array.Clear(_playing);
        Array.Clear(_waiting);
        Array.Clear(_filling);
        _position = 0;
        _allowedWaiting = 1f;
        _gain = 1f;
        _step = 0f;
    }
}
