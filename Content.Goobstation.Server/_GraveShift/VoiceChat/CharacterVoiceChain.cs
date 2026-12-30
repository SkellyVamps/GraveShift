// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Server._GraveShift.VoiceChat.Dsp;

namespace Content.Goobstation.Server._GraveShift.VoiceChat;

/// <summary>
/// Changes one speaker's voice: the character's voice, then the touch of the species, then what is worn over the
/// mouth, then the same loudness as before, then the megaphone if there is one, then a limiter. With default settings
/// nothing is touched at all.
/// </summary>
/// <remarks>
/// Not safe for use from several threads at once; each speaker needs their own.
/// The voice comes 4 ms late, or 36 ms when its pitch or size is changed.
/// When the settings change while someone talks, the new sound first runs unheard until it has filled up and then
/// blends in. If the voice must change at once instead, call <see cref="Reset"/> first. For another person's voice, make
/// a new chain: this one remembers how loud the old voice had to be.
/// </remarks>
public sealed class CharacterVoiceChain
{
    /// <summary>How late a voice comes whose pitch or size is changed, in samples.</summary>
    public const int LongestLatency = SpectralShifter.Latency + PeakLimiter.Latency;

    private const int MaxPiece = 320;

    // How long a new sound runs unheard: until the limiter, the echoes and, if new, the shifter have filled up.
    private const int WarmUp = PeakLimiter.Latency + 320;
    private const int ShifterWarmUp = WarmUp + SpectralShifter.Latency;

    // How long it then takes to replace the old one: 10 ms.
    private const int Blend = 160;

    private readonly int _sampleRate;
    private readonly int _seed;
    private readonly Func<IVoiceProcessor>? _createMegaphone;

    private readonly float[] _work = new float[MaxPiece];
    private readonly float[] _raw = new float[MaxPiece];
    private readonly float[] _shifted = new float[MaxPiece];
    private readonly float[] _incoming = new float[MaxPiece];

    // Without a path the voice is untouched. The shifter is shared, so that both sides of a blend stay in step.
    private Path? _path;
    private Path? _nextPath;
    private SpectralShifter? _shifter;

    private (CharacterVoiceSettings Settings, bool Megaphone) _requested;
    private (CharacterVoiceSettings Settings, bool Megaphone) _used;
    private bool _changing;
    private int _warmUpLeft;
    private int _blended;

    // Nothing was heard yet, so there is nothing to blend with.
    private bool _fresh = true;

    /// <param name="sampleRate">Samples per second.</param>
    /// <param name="seed">Decides the noise in the voice.</param>
    /// <param name="createMegaphone">Makes the effect that is used when a megaphone is on. It may be called often.</param>
    public CharacterVoiceChain(int sampleRate = 16000, int seed = 1, Func<IVoiceProcessor>? createMegaphone = null)
    {
        _sampleRate = sampleRate;
        _seed = seed;
        _createMegaphone = createMegaphone;
    }

    /// <summary>
    /// Nothing is left to play or to blend: with neutral settings the voice stays exactly as it is.
    /// </summary>
    public bool Idle => _path == null && !_changing;

    /// <summary>
    /// Whether the voice stays exactly as it is.
    /// </summary>
    public static bool IsNeutral(CharacterVoiceSettings settings)
    {
        return Clean(settings) == default;
    }

    /// <summary>
    /// Changes a piece of any length. False if every sample stayed as it was.
    /// </summary>
    public bool Process(Span<short> samples, CharacterVoiceSettings settings, bool megaphone = false)
    {
        var changed = false;
        while (samples.Length > 0)
        {
            if (!Prepare(settings, megaphone))
                return changed;

            changed = true;
            var piece = samples[..Math.Min(samples.Length, PieceLength())];
            var work = _work.AsSpan(0, piece.Length);
            for (var i = 0; i < piece.Length; i++)
            {
                work[i] = piece[i] / 32768f;
            }

            ProcessPiece(work);

            for (var i = 0; i < piece.Length; i++)
            {
                piece[i] = (short) Math.Clamp(MathF.Round(work[i] * 32768f), short.MinValue, short.MaxValue);
            }

            samples = samples[piece.Length..];
        }

        return changed;
    }

    /// <inheritdoc cref="Process(Span{short}, CharacterVoiceSettings, bool)"/>
    public bool Process(Span<float> samples, CharacterVoiceSettings settings, bool megaphone = false)
    {
        var changed = false;
        while (samples.Length > 0)
        {
            if (!Prepare(settings, megaphone))
                return changed;

            changed = true;
            var piece = samples[..Math.Min(samples.Length, PieceLength())];
            ProcessPiece(piece);
            samples = samples[piece.Length..];
        }

        return changed;
    }

    /// <summary>
    /// Forgets the sound heard so far, and makes the next change of settings happen at once. Call it whenever someone
    /// starts to talk again; otherwise the last 36 ms of the previous sentence come out first.
    /// </summary>
    public void Reset()
    {
        if (_changing)
            FinishChange();

        _shifter?.Reset();
        _path?.Reset();
        _fresh = true;
    }

    private static CharacterVoiceSettings Clean(CharacterVoiceSettings settings)
    {
        return settings with { Voice = settings.Voice.Clamped() };
    }

    /// <summary>
    /// Takes new settings over. False if the sound must stay untouched.
    /// </summary>
    private bool Prepare(CharacterVoiceSettings settings, bool megaphone)
    {
        // Two blends at once would click, so while one is heard (10 ms) the next change waits.
        if ((settings, megaphone) != _requested && (!_changing || _warmUpLeft > 0))
        {
            _requested = (settings, megaphone);
            Change((Clean(settings), megaphone && _createMegaphone != null));
        }

        if (_path != null || _changing)
            return true;

        _fresh = false;
        return false;
    }

    private void Change((CharacterVoiceSettings Settings, bool Megaphone) next)
    {
        var last = _used;
        if (next == last)
            return;

        _used = next;
        var voice = next.Settings.Voice;
        var needsNewShifter = voice.NeedsShifter && _shifter == null;
        if (needsNewShifter)
            _shifter = new SpectralShifter(voice.Pitch, voice.Formant);
        else if (voice.NeedsShifter)
            _shifter!.SetSemitones(voice.Pitch, voice.Formant);

        // Moving only the two sliders leaves the rest running: the shifter blends by itself.
        if (voice.NeedsShifter && last.Settings.Voice.NeedsShifter && WithoutShift(next) == WithoutShift(last))
            return;

        // A change that nobody heard yet makes way for this one.
        var warmUp = needsNewShifter || _changing ? ShifterWarmUp : WarmUp;
        var before = _changing ? _nextPath ?? _path : _path;
        _nextPath = next == default ? null : new Path(next.Settings, CreateMegaphone(next.Megaphone), _sampleRate, _seed);
        if (before != null)
            _nextPath?.StartFrom(before);

        _changing = true;
        _warmUpLeft = _nextPath == null ? 0 : warmUp;
        _blended = 0;
        if (_fresh)
            FinishChange();
    }

    private static (CharacterVoiceSettings, bool) WithoutShift((CharacterVoiceSettings Settings, bool Megaphone) all)
    {
        return (all.Settings with { Voice = all.Settings.Voice with { Pitch = 0f, Formant = 0f } }, all.Megaphone);
    }

    private IVoiceProcessor? CreateMegaphone(bool on)
    {
        return on ? _createMegaphone?.Invoke() : null;
    }

    private void FinishChange()
    {
        _path = _nextPath;
        _nextPath = null;
        _changing = false;
        _warmUpLeft = 0;
        if (_path is not { Shifted: true })
            _shifter = null;
    }

    private int PieceLength()
    {
        if (!_changing)
            return MaxPiece;

        return Math.Min(MaxPiece, _warmUpLeft > 0 ? _warmUpLeft : Blend - _blended);
    }

    private void ProcessPiece(Span<float> piece)
    {
        _fresh = false;
        foreach (ref var x in piece)
        {
            x = float.IsFinite(x) ? Math.Clamp(x, -4f, 4f) : 0f;
        }

        var raw = _raw.AsSpan(0, piece.Length);
        var shifted = _shifted.AsSpan(0, piece.Length);
        piece.CopyTo(raw);
        piece.CopyTo(shifted);
        _shifter?.Process(shifted);

        _path?.Process(raw, shifted, piece);
        if (!_changing)
            return;

        var incoming = _incoming.AsSpan(0, piece.Length);
        raw.CopyTo(incoming);
        _nextPath?.Process(raw, shifted, incoming);

        if (_warmUpLeft > 0)
        {
            _warmUpLeft -= piece.Length;
            return;
        }

        for (var i = 0; i < piece.Length; i++)
        {
            var share = (_blended + i + 1f) / Blend;
            share *= share * (3f - 2f * share);
            piece[i] += (incoming[i] - piece[i]) * share;
        }

        _blended += piece.Length;
        if (_blended >= Blend)
            FinishChange();
    }

    /// <summary>
    /// Everything after the shifter, for one choice of settings.
    /// </summary>
    private sealed class Path
    {
        public readonly bool Shifted;

        private readonly IVoiceProcessor[] _steps;
        private readonly IVoiceProcessor? _megaphone;
        private readonly LoudnessMatcher _loudness;
        private readonly PeakLimiter _limiter = new();

        public Path(CharacterVoiceSettings settings, IVoiceProcessor? megaphone, int sampleRate, int seed)
        {
            Shifted = settings.Voice.NeedsShifter;
            _steps =
            [
                .. VoiceColouring.ForVoice(settings.Voice, sampleRate, seed),
                .. VoiceColouring.ForSpecies(settings.Species, sampleRate, seed + 10),
                .. VoiceColouring.ForCovering(settings.Covering, sampleRate, seed + 20),
            ];
            _megaphone = megaphone;
            _loudness = new LoudnessMatcher(sampleRate, Shifted ? SpectralShifter.Latency : 0);
        }

        public void StartFrom(Path other)
        {
            _loudness.StartFrom(other._loudness);
        }

        public void Process(ReadOnlySpan<float> raw, ReadOnlySpan<float> shifted, Span<float> result)
        {
            (Shifted ? shifted : raw).CopyTo(result);
            _loudness.Listen(raw);
            foreach (var step in _steps)
            {
                step.Process(result);
            }

            _loudness.Apply(result);
            _megaphone?.Process(result);
            _limiter.Process(result);
        }

        public void Reset()
        {
            foreach (var step in _steps)
            {
                step.Reset();
            }

            _megaphone?.Reset();
            _loudness.Reset();
            _limiter.Reset();
        }
    }
}
