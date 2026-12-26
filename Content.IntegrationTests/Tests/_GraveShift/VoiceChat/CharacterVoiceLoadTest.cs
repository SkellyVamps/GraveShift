// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Diagnostics;
using System.Linq;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// What it costs the server when 40 people talk at the same time without a pause: unpacking the sound, changing it and
/// packing it again, as the web server does. Everything else is the same as without character voices.
/// </summary>
[TestOf(typeof(VoiceEffectProcessor))]
[NonParallelizable]
public sealed class CharacterVoiceLoadTest
{
    private const int Speakers = 40;
    private const int Seconds = 5;
    private const int Frames = Seconds * VoiceCodec.SampleRate / VoiceCodec.FrameSamples;

    // Everything at once, which costs more than any ready-made voice.
    private static readonly VoiceEffectSettings Changed = new(default,
        VoiceMuffle.None,
        Character: new CharacterVoiceSettings(new VoiceProfile(-3f, -2f, -0.3f, 0.3f, 0.3f, 0.5f, 0.5f), VoiceSpeciesColour.Hiss, VoiceCovering.GasMask));

    // For comparison: the disguiser, which was there before.
    private static readonly VoiceEffectSettings Disguised = new(VoiceEffect.Deep, VoiceMuffle.None);

    [Test]
    public void FortySpeakersFitOnOneCore()
    {
        var speech = MakeSpeech();
        Measure(speech, Speakers, Changed);
        var none = Best(0, Changed);
        var ten = Best(10, Changed);
        var all = Best(Speakers, Changed);
        var disguised = Best(Speakers, Disguised);
        TestContext.Out.WriteLine($"{Speakers} speakers, share of one core: {none:P1} with no changed voice, {ten:P1} with 10, {all:P1} with {Speakers}; " +
                                  $"{disguised:P1} with {Speakers} disguisers");

        // Far above what it takes, so that a busy machine does not fail this.
        Assert.That(all, Is.LessThan(1.0));
        Assert.That(none, Is.LessThan(0.1));

        // The time that other programs on the machine take does not count.
        double Best(int changed, VoiceEffectSettings settings)
        {
            return Enumerable.Range(0, 5).Min(_ => Measure(speech, changed, settings));
        }
    }

    private static double Measure(byte[][] speech, int changed, VoiceEffectSettings settings)
    {
        var processors = Enumerable.Range(0, Speakers).Select(_ => new VoiceEffectProcessor()).ToArray();
        var predictors = new int[Speakers];
        var indices = new int[Speakers];
        var samples = new short[VoiceCodec.FrameSamples];
        var output = new byte[VoiceCodec.FrameBytes];
        var watch = Stopwatch.StartNew();
        for (var frame = 0; frame < Frames; frame++)
        for (var speaker = 0; speaker < Speakers; speaker++)
        {
            var payload = speech[(frame + speaker * 7) % speech.Length];
            var processor = processors[speaker];
            var own = speaker < changed ? settings : default;
            if (own == default && processor.Idle)
            {
                payload.CopyTo(output, 0);
                continue;
            }

            VoiceCodec.Decode(payload, samples);
            processor.Process(samples, 0, samples.Length, own);
            VoiceCodec.Encode(samples, ref predictors[speaker], ref indices[speaker], output);
        }

        return watch.Elapsed.TotalSeconds / Seconds;
    }

    private static byte[][] MakeSpeech()
    {
        var predictor = 0;
        var index = 0;
        var frames = new byte[Frames][];
        var samples = new short[VoiceCodec.FrameSamples];
        for (var frame = 0; frame < Frames; frame++)
        {
            for (var i = 0; i < samples.Length; i++)
            {
                var time = (double) (frame * samples.Length + i) / VoiceCodec.SampleRate;
                var sum = 0.0;
                for (var overtone = 1; overtone <= 20; overtone++)
                {
                    sum += Math.Sin(2 * Math.PI * 140 * overtone * time) / overtone;
                }

                samples[i] = (short) (sum * 6000 * (0.6 + 0.4 * Math.Sin(2 * Math.PI * 3 * time)));
            }

            frames[frame] = new byte[VoiceCodec.FrameBytes];
            VoiceCodec.Encode(samples, ref predictor, ref index, frames[frame]);
        }

        return frames;
    }
}
