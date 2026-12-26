using Content.Goobstation.Common._GraveShift.VoiceChat; // GraveShift
using Content.Goobstation.Server._GraveShift.VoiceChat; // GraveShift
using Content.Goobstation.Server._GraveShift.VoiceChat.Dsp; // GraveShift
using Content.Goobstation.Shared.VoiceChat;
using NWaves.Effects;
using NWaves.Effects.Base;
using NWaves.Filters.Base;
using NWaves.Filters.BiQuad;
using NWaves.Signals.Builders;
using NWaves.Signals.Builders.Base;

namespace Content.Goobstation.Server.VoiceChat;

public enum VoiceMuffle : byte
{
    None,
    Light,
    Heavy,
}

/// <param name="Character">GraveShift - the character's voice, the touch of the species and what is worn over the mouth.</param>
/// <param name="Preview">GraveShift - the player listens to themselves in the lobby. Nobody else may get this sound.</param>
/// <param name="Body">GraveShift - who talks. Not set for a voice that needs no change.</param>
public readonly record struct VoiceEffectSettings(
    VoiceEffect Effect,
    VoiceMuffle Muffle,
    bool Megaphone = false,
    CharacterVoiceSettings Character = default,
    bool Preview = false,
    EntityUid Body = default);

public sealed class VoiceEffectProcessor
{
    private const int SampleRate = VoiceCodec.SampleRate;
    private const int FftSize = 512;
    private const int HopSize = 128;

    private VoiceEffect _effect = VoiceEffect.None;
    private VoiceMuffle _muffle = VoiceMuffle.None;
    private IOnlineFilter? _voice;
    // GraveShift start - the megaphone is part of the character's chain, or comes after a radio sound in one of its own
    private CharacterVoiceChain _character = CreateChain();
    private CharacterVoiceChain? _afterRadio;
    private float[] _samples = [];
    private VoiceEffectSettings _last;

    /// <summary>
    /// GraveShift - nothing is left to play, so a voice that needs no change passes as it is.
    /// </summary>
    public bool Idle => _voice == null && _muffleFilter == null && _character.Idle && _afterRadio is not { Idle: false };
    // GraveShift end
    private IOnlineFilter? _muffleFilter;

    // GraveShift - start: the speaker begins to talk; false if every sample stayed as it was
    public bool Process(short[] buffer, int offset, int count, VoiceEffectSettings settings, bool start = false)
    {
        // GraveShift start
        var otherVoice = IsOtherVoice(settings, _last);
        if (otherVoice)
        {
            // A reset would keep the volume that was found for the old voice, and so tell something about it.
            _character = CreateChain();
            _afterRadio = null;
        }
        else if (start)
        {
            _character.Reset();
            _afterRadio?.Reset();
        }

        _last = settings;
        // GraveShift end

        var effect = settings.Effect;
        var muffle = settings.Muffle;
        if (effect == VoiceEffect.Muffled)
        {
            effect = VoiceEffect.None;
            muffle = VoiceMuffle.Heavy;
        }

        if (effect != _effect)
        {
            _effect = effect;
            _voice = CreateVoice(effect);
        }

        if (muffle != _muffle)
        {
            _muffle = muffle;
            _muffleFilter = CreateMuffle(muffle);
        }

        // GraveShift start
        // Heavy muffling covers what is worn over the mouth.
        var character = muffle == VoiceMuffle.Heavy
            ? settings.Character with { Covering = VoiceCovering.None }
            : settings.Character;
        var afterRadio = effect == VoiceEffect.Radio;
        if (_voice == null && _muffleFilter == null && _afterRadio is not { Idle: false })
            return _character.Process(buffer.AsSpan(offset, count), character, settings.Megaphone);

        if (_samples.Length < count)
            _samples = new float[count];

        var samples = _samples.AsSpan(0, count);
        for (var i = 0; i < count; i++)
        {
            samples[i] = buffer[offset + i] / 32768f;
        }

        // A radio sound is laid over the character's voice. The other effects replace that voice, and what is worn
        // muffles them.
        if (!afterRadio)
            Run(_voice, samples);

        _character.Process(samples, character, settings.Megaphone && !afterRadio);

        if (afterRadio)
        {
            Run(_voice, samples);
            if (settings.Megaphone)
                _afterRadio ??= CreateChain();
        }

        _afterRadio?.Process(samples, default, settings.Megaphone && afterRadio);
        Run(_muffleFilter, samples);

        for (var i = 0; i < count; i++)
        {
            buffer[offset + i] = (short) Math.Clamp(samples[i] * 32767f, short.MinValue, short.MaxValue);
        }

        return true;
        // GraveShift end
    }

    // GraveShift start
    /// <summary>
    /// Whether the sound of one voice must not run on into the other: it is another person, disguise or character.
    /// What someone puts on or picks up blends in instead, and so do the sliders of a preview.
    /// </summary>
    private static bool IsOtherVoice(VoiceEffectSettings settings, VoiceEffectSettings last)
    {
        if (settings.Effect != last.Effect || settings.Preview != last.Preview)
            return true;

        if (settings.Preview)
            return false;

        return settings.Character.Voice != last.Character.Voice ||
               settings.Character.Species != last.Character.Species ||
               settings.Body != last.Body && settings.Body.IsValid() && last.Body.IsValid();
    }

    private static CharacterVoiceChain CreateChain()
    {
        return new CharacterVoiceChain(SampleRate, createMegaphone: CreateMegaphone);
    }

    private static void Run(IOnlineFilter? filter, Span<float> samples)
    {
        if (filter == null)
            return;

        foreach (ref var sample in samples)
        {
            sample = filter.Process(sample);
        }
    }

    private sealed class FilterProcessor(IOnlineFilter filter) : IVoiceProcessor
    {
        public void Process(Span<float> samples)
        {
            Run(filter, samples);
        }

        public void Reset()
        {
            filter.Reset();
        }
    }
    // GraveShift end

    private static IOnlineFilter? CreateVoice(VoiceEffect effect)
    {
        return effect switch
        {
            VoiceEffect.Robot => Chain(
                Mix(new RobotEffect(HopSize, FftSize), 1.6f)),
            VoiceEffect.Alien => Chain(
                PitchShift(0.8, 0.4f),
                Mix(new TremoloEffect(SampleRate, 0.5f, 28f, 1f), 1f),
                Mix(new DistortionEffect(DistortionMode.SoftClipping, 0f, -2f), 1f)),
            VoiceEffect.Abductor => Chain(
                PitchShift(1.35, 0.72f),
                new RingModulator(90f, 0.45f),
                Mix(new VibratoEffect(SampleRate, 6f, 0.002f), 1f)),
            VoiceEffect.Deep => Chain(
                PitchShift(0.7, 0.35f)),
            VoiceEffect.High => Chain(
                PitchShift(1.5, 0.45f)),
            VoiceEffect.Whisper => Chain(
                Mix(new WhisperEffect(HopSize, FftSize), 1.35f)),
            VoiceEffect.Radio => Chain(
                new HighPassFilter(350.0 / SampleRate, 0.707),
                new LowPassFilter(2800.0 / SampleRate, 0.707),
                Mix(new DistortionEffect(DistortionMode.SoftClipping, 4f, -4f), 1f),
                new NoiseMixer(0.012f)),
            _ => null,
        };
    }

    private static IVoiceProcessor CreateMegaphone() // GraveShift - for the character's chain
    {
        return new FilterProcessor(Chain(
            new HighPassFilter(500.0 / SampleRate, 0.9),
            new LowPassFilter(3600.0 / SampleRate, 0.9),
            Mix(new DistortionEffect(DistortionMode.HardClipping, 12f, -8f), 1f),
            new LowPassFilter(4200.0 / SampleRate, 0.707)));
    }

    private static IOnlineFilter? CreateMuffle(VoiceMuffle muffle)
    {
        return muffle switch
        {
            VoiceMuffle.Light => Chain(
                new LowPassFilter(1800.0 / SampleRate, 0.707)),
            VoiceMuffle.Heavy => Chain(
                new LowPassFilter(700.0 / SampleRate, 0.707),
                new LowPassFilter(700.0 / SampleRate, 0.707)),
            _ => null,
        };
    }

    private static PitchShiftVocoderEffect PitchShift(double shift, float gain)
    {
        return Mix(new PitchShiftVocoderEffect(SampleRate, shift, FftSize, HopSize), gain);
    }

    private static T Mix<T>(T effect, float wet) where T : IMixable
    {
        effect.Wet = wet;
        effect.Dry = 0f;
        return effect;
    }

    private static IOnlineFilter Chain(params IOnlineFilter[] filters)
    {
        return new FilterChain(filters);
    }

    private sealed class RingModulator(float frequency, float mix) : IOnlineFilter
    {
        private readonly SignalBuilder _oscillator = new SineBuilder()
            .SetParameter("frequency", frequency)
            .SampledAt(SampleRate);

        public float Process(float sample)
        {
            return sample * (1f - mix) + sample * _oscillator.NextSample() * mix;
        }

        public void Reset()
        {
            _oscillator.Reset();
        }
    }

    private sealed class NoiseMixer(float level) : IOnlineFilter
    {
        private readonly SignalBuilder _noise = new WhiteNoiseBuilder()
            .SetParameter("min", -1)
            .SetParameter("max", 1)
            .SampledAt(SampleRate);

        public float Process(float sample)
        {
            return sample + _noise.NextSample() * level;
        }

        public void Reset()
        {
            _noise.Reset();
        }
    }
}
