// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Server._GraveShift.VoiceChat.Dsp;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The sound code of character voices by itself, on made-up tones and vowels.
/// </summary>
[TestOf(typeof(CharacterVoiceChain))]
public sealed class CharacterVoiceChainTest
{
    private const int Rate = 16000;
    private const int Frame = 320;

    private static readonly VoiceProfile Deep = new(-3f, -2f, brightness: -0.2f);

    // Someone with a low voice and someone with a high one, who say a few vowels with pauses in between.
    private static readonly short[] _low = Speech(105f);
    private static readonly short[] _high = Speech(215f);

    [Test]
    public void NeutralStaysByteForByte()
    {
        var random = new Random(1);
        var input = new short[Frame * 20];
        for (var i = 0; i < input.Length; i++)
        {
            input[i] = (short) random.Next(short.MinValue, short.MaxValue + 1);
        }

        var tiny = new VoiceProfile(0.01f, -0.01f, 0.001f);
        var invalid = new VoiceProfile(float.NaN, float.PositiveInfinity, float.NaN, -1f, float.NegativeInfinity);
        var chain = new CharacterVoiceChain();
        foreach (var voice in new[] { default, tiny, invalid })
        {
            var settings = new CharacterVoiceSettings(voice);
            Check(CharacterVoiceChain.IsNeutral(settings), $"{voice} is not neutral");

            // Straight away, also after a changed voice once the chain was reset.
            for (var round = 0; round < 2; round++)
            {
                var output = (short[]) input.Clone();
                Run(chain, output, settings);
                Check(output.AsSpan().SequenceEqual(input), $"{voice} changed the sound in round {round}");
                Run(chain, (short[]) input.Clone(), new CharacterVoiceSettings(Deep));
                chain.Reset();
            }
        }
    }

    [Test]
    public void AToneMovesByTheChosenPitch()
    {
        var worst = 0f;
        foreach (var tone in new[] { 150f, 440f, 1500f })
        for (var pitch = -4f; pitch <= 4f; pitch += 0.5f)
        {
            var output = Shift(Tone(tone, 2f), pitch, 0f);
            var error = MathF.Abs(12f * MathF.Log2(Loudest(output, tone * 0.7f, tone * 1.4f) / tone) - pitch);
            worst = MathF.Max(worst, error);
            Check(error < 0.1f, $"{tone} Hz by {pitch}: off by {error:0.00} semitones");
        }

        TestContext.Out.WriteLine($"      largest error {worst:0.000} semitones");
    }

    [Test]
    public void AVowelMovesByTheChosenPitchAndKeepsItsResonance()
    {
        float worst = 0f, worstResonance = 0f;
        foreach (var note in new[] { 90f, 120f, 210f })
        for (var pitch = -4f; pitch <= 4f; pitch++)
        {
            var input = Vowel(note, 1300f);
            var output = Shift(input, pitch, 0f);
            var error = MathF.Abs(12f * MathF.Log2(Note(output) / note) - pitch);
            var moved = MathF.Abs(12f * MathF.Log2(Resonance(output, note * MathF.Pow(2f, pitch / 12f)) / Resonance(input, note)));
            worst = MathF.Max(worst, error);
            worstResonance = MathF.Max(worstResonance, moved);
            Check(error < 0.2f, $"{note} Hz by {pitch}: off by {error:0.00} semitones");
            Check(moved < 1f, $"{note} Hz by {pitch}: the resonance moved by {moved:0.00} semitones");
        }

        TestContext.Out.WriteLine($"      largest pitch error {worst:0.000}, resonance moved at most {worstResonance:0.00} semitones");
    }

    [Test]
    public void SizeMovesTheResonanceAndNotThePitch()
    {
        foreach (var note in new[] { 90f, 120f, 210f })
        {
            var input = Vowel(note, 1300f);
            var before = Resonance(input, note);
            foreach (var size in new[] { -3f, -1.5f, 1.5f, 3f })
            {
                var output = Shift(input, 0f, size);
                var pitch = MathF.Abs(12f * MathF.Log2(Note(output) / note));
                var moved = 12f * MathF.Log2(Resonance(output, note) / before);
                TestContext.Out.WriteLine($"      {note} Hz, size {size}: resonance {moved:+0.00;-0.00}, pitch off by {pitch:0.000}");
                Check(pitch < 0.05f, $"{note} Hz, size {size}: pitch moved by {pitch:0.00}");
                Check(MathF.Abs(moved - size) < 1f, $"{note} Hz, size {size}: resonance moved by {moved:0.00}");
            }
        }
    }

    [Test]
    public void ExtremeValuesStayFiniteAndUnderTheLimit()
    {
        var values = new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, float.MaxValue, -1e30f, 1e30f };
        var settings = Everything().Select(s => s.Settings).ToList();
        foreach (var v in values)
        {
            settings.Add(new(new(v, v, v, v, v, v, v), VoiceSpeciesColour.Woody, VoiceCovering.Helmet));
            settings.Add(new(new(v, -v, 0.5f, v, 0.3f, v, v), (VoiceSpeciesColour) 250, (VoiceCovering) 250));
        }

        var random = new Random(2);
        var square = new short[Rate / 2];
        var noise = new short[Rate / 2];
        for (var i = 0; i < square.Length; i++)
        {
            square[i] = i / 40 % 2 == 0 ? short.MaxValue : short.MinValue;
            noise[i] = (short) random.Next(short.MinValue, short.MaxValue + 1);
        }

        var limit = (int) MathF.Ceiling(PeakLimiter.Ceiling * 32768f);
        foreach (var s in settings)
        {
            if (CharacterVoiceChain.IsNeutral(s))
                continue;

            foreach (var input in new[] { square, noise })
            {
                var output = (short[]) input.Clone();
                Run(new CharacterVoiceChain(), output, s);
                Check(output.All(x => Math.Abs((int) x) <= limit), $"{s} is over the limit");
                Check(output.Skip(Rate / 4).Any(x => x != 0), $"{s} is silent");
            }

            // Invalid sound for a moment; afterwards speech must come through again.
            var chain = new CharacterVoiceChain();
            var buffer = new float[Frame];
            for (var frame = 0; frame < 120; frame++)
            {
                for (var i = 0; i < Frame; i++)
                {
                    buffer[i] = frame is > 3 and < 7 ? values[i % values.Length] : _low[(frame * Frame + i) % _low.Length] / 32768f;
                }

                chain.Process(buffer, s);
                Check(buffer.All(x => float.IsFinite(x) && MathF.Abs(x) <= PeakLimiter.Ceiling), $"{s} is invalid");
            }

            Check(buffer.Any(x => x != 0f), $"{s} stays silent after invalid sound");
        }
    }

    [Test]
    public void TheLoudnessStays()
    {
        var worst = (Name: "", Db: 0f);
        foreach (var (who, speech) in new[] { ("low", _low), ("high", _high) })
        foreach (var level in new[] { 0.15f, 1f, 2f })
        foreach (var (name, settings) in Everything())
        {
            var input = speech.Select(x => (short) Math.Clamp(x * level, -32768f, 32767f)).ToArray();
            var output = (short[]) input.Clone();
            Run(new CharacterVoiceChain(), output, settings);
            var difference = Level(output) - Level(input);
            if (MathF.Abs(difference) > MathF.Abs(worst.Db))
                worst = ($"{name}, {who} voice, level {level}", difference);

            // With everything at its most, quiet made-up speech comes out louder. The recorded voices that the sound code
            // was made with stay within 3 dB there too.
            var most = name == "Most of all" ? 9f : 3f;
            Check(MathF.Abs(difference) <= most, $"{name}, {who} voice, level {level}: {difference:+0.0;-0.0} dB");
        }

        TestContext.Out.WriteLine($"      furthest: {worst.Name}: {worst.Db:+0.0;-0.0} dB");
    }

    [Test]
    public void TheLengthOfThePiecesMakesNoDifference()
    {
        foreach (var (name, settings) in Everything())
        {
            var whole = (short[]) _high.Clone();
            Run(new CharacterVoiceChain(), whole, settings);

            var pieces = (short[]) _high.Clone();
            var chain = new CharacterVoiceChain();
            var random = new Random(3);
            for (var at = 0; at < pieces.Length;)
            {
                var length = Math.Min(random.Next(1, 700), pieces.Length - at);
                chain.Process(pieces.AsSpan(at, length), settings);
                at += length;
            }

            for (var i = 0; i < whole.Length; i++)
            {
                if (Math.Abs(whole[i] - pieces[i]) > 1)
                    Assert.Fail($"{name}: sample {i} differs, {whole[i]} and {pieces[i]}");
            }
        }
    }

    [Test]
    public void NothingClicksWhenSomethingChanges()
    {
        var worst = (Name: "", Ratio: 0f);
        foreach (var (name, first, second) in Switches())
        foreach (var tone in new[] { 150f, 200f, 317f })
        {
            // At several places in the wave.
            for (var at = 74; at < 78; at++)
            {
                var middle = at;
                var ratio = Clicks(tone, f => f < middle ? first : second, middle, middle);
                if (ratio > worst.Ratio)
                    worst = ($"{name}, {tone} Hz", ratio);
                Check(ratio < 2.5f, $"{name}, {tone} Hz: {ratio:0.0} times as sharp as the steady tone");
            }
        }

        TestContext.Out.WriteLine($"      sharpest: {worst.Name}, {worst.Ratio:0.00} times the steady tone (a click is 5 to 15)");
    }

    [Test]
    public void NothingClicksWithTwoChangesInARow()
    {
        var worst = (Name: "", Ratio: 0f);
        foreach (var (name, first, second) in Switches())
        for (var frames = 1; frames <= 6; frames++)
        {
            foreach (var third in new[] { first, new CharacterVoiceSettings(default, Covering: VoiceCovering.PlagueMask) })
            {
                var length = frames;
                var ratio = Clicks(200f, f => f < 75 ? first : f < 75 + length ? second : third, 75, 75 + length);
                if (ratio > worst.Ratio)
                    worst = ($"{name}, then another after {length * 20} ms", ratio);
                Check(ratio < 2.5f, $"{name}, another after {length * 20} ms: {ratio:0.0} times as sharp");
            }
        }

        // Much faster than anyone can: every frame something else.
        var all = Switches().Select(s => s.Second).ToList();
        var wild = Clicks(200f, f => f is >= 70 and < 90 ? all[f * 7 % all.Count] : default, 70, 90);
        TestContext.Out.WriteLine($"      sharpest: {worst.Name}, {worst.Ratio:0.00} times; a change every 20 ms: {wild:0.00} times");
        Check(wild < 2.5f, $"a change every frame: {wild:0.0} times as sharp");
    }

    [Test]
    public void AfterAChangeToNeutralEveryByteIsTheSameAgain()
    {
        foreach (var (name, settings) in Everything())
        {
            var output = _low.ToArray();
            var chain = new CharacterVoiceChain();
            const int change = 60;
            for (var f = 0; f < output.Length / Frame; f++)
            {
                chain.Process(output.AsSpan(f * Frame, Frame), f < change ? settings : default);
            }

            // 10 ms of blending, then the real voice.
            const int exact = change * Frame + 160;
            Check(output.AsSpan(exact).SequenceEqual(_low.AsSpan(exact)), $"{name}: still changed after 10 ms");
        }
    }

    [Test]
    public void TheMegaphoneStaysUnderTheLimit()
    {
        // A stand-in that is far too loud.
        var output = _low.ToArray();
        var chain = new CharacterVoiceChain(createMegaphone: () => new DistortionProcessor(30f, 1f));
        for (var f = 0; f < output.Length / Frame; f++)
        {
            chain.Process(output.AsSpan(f * Frame, Frame), default, f is > 50 and < 150);
        }

        Check(output.AsSpan(0, 51 * Frame).SequenceEqual(_low.AsSpan(0, 51 * Frame)), "changed before it was on");
        Check(output.AsSpan(151 * Frame).SequenceEqual(_low.AsSpan(151 * Frame)), "changed after it was off");
        var limit = PeakLimiter.Ceiling * 32768f + 1;
        var loud = output.Skip(60 * Frame).Take(80 * Frame).ToArray();
        Check(loud.All(x => Math.Abs((int) x) <= limit), "over the limit");
        Check(Level(loud) > Level(_low.Skip(60 * Frame).Take(80 * Frame).ToArray()) + 6, "not louder");
    }

    [Test]
    public void TheStatedDelayIsTheRealOne()
    {
        foreach (var (name, voice, expected) in new[]
                 {
                     ("size", new VoiceProfile(0f, 1f), CharacterVoiceChain.LongestLatency),
                     ("brightness", new VoiceProfile(0f, 0f, 0.5f), PeakLimiter.Latency),
                 })
        {
            var output = new short[8000];
            output[4000] = 20000;
            Run(new CharacterVoiceChain(), output, new(voice));
            var at = Enumerable.Range(0, output.Length).MaxBy(i => Math.Abs((int) output[i])) - 4000;
            TestContext.Out.WriteLine($"      {name}: {at} samples, {at / 16.0:0.0} ms");
            Check(Math.Abs(at - expected) <= 2, $"{name}: {at} samples late instead of {expected}");
        }
    }

    [Test]
    public void SilenceStaysSilent()
    {
        foreach (var (name, settings) in Everything())
        {
            var output = _low.Concat(new short[Rate * 2]).ToArray();
            Run(new CharacterVoiceChain(), output, settings);
            Check(output.Skip(_low.Length + Rate).All(x => x == 0), $"{name} makes sound in a pause");
        }
    }

    [Test]
    public void AfterAResetNothingOldIsLeft()
    {
        foreach (var (name, settings) in Everything())
        {
            var chain = new CharacterVoiceChain();
            Run(chain, (short[]) _low.Clone(), settings);
            chain.Reset();
            var output = new short[Rate];
            Run(chain, output, settings);
            Check(output.All(x => x == 0), $"{name} still has old sound");
        }

        // A voice chosen before someone starts to talk is there from the first sound; the real one never slips out.
        var next = new CharacterVoiceSettings(Deep);
        var reused = new CharacterVoiceChain();
        Run(reused, (short[]) _low.Clone(), new(new VoiceProfile(-1f, 0.5f, roughness: 0.3f, breathiness: 0.3f, tremble: 0.8f), default, VoiceCovering.Helmet));
        reused.Reset();
        var again = (short[]) _high.Clone();
        var first = (short[]) _high.Clone();
        Run(reused, again, next);
        Run(new CharacterVoiceChain(), first, next);
        var delay = CharacterVoiceChain.LongestLatency - 320;
        Check(first.Take(delay).All(x => x == 0) && again.Take(delay).All(x => x == 0), "the real voice slips out at the start");
    }

    private static IEnumerable<(string Name, CharacterVoiceSettings First, CharacterVoiceSettings Second)> Switches()
    {
        // A steady tone bends gently, so a click stands out. Effects that make noise themselves are left out here.
        var deep = new VoiceProfile(-3f, -1.5f);
        var pairs = new (string, CharacterVoiceSettings, CharacterVoiceSettings)[]
        {
            ("natural and deep", default(CharacterVoiceSettings), new(deep)),
            ("natural and pitch 1", default(CharacterVoiceSettings), new(new(1f, 0f))),
            ("natural and size 1", default(CharacterVoiceSettings), new(new(0f, 1f))),
            ("natural and nose", default(CharacterVoiceSettings), new(new(0f, 0f, nasality: 1f))),
            ("nose and pitch with nose", new(new(0f, 0f, nasality: 1f)), new(new(2f, 0f, nasality: 1f))),
            ("pitch slider", new(deep), new(new(3f, -1.5f))),
            ("pitch slider to 0", new(deep), new(new(0f, -1.5f))),
            ("size slider", new(deep), new(new(-3f, 2f))),
            ("brightness", new(deep), new(new(-3f, -1.5f, 1f))),
            ("deep and nose", new(deep), new(new(-3f, -1.5f, nasality: 1f))),
            ("tremble", new(deep), new(new(-3f, -1.5f, tremble: 1f))),
        }.ToList();

        foreach (var covering in new[] { VoiceCovering.Cloth, VoiceCovering.PlagueMask, VoiceCovering.Helmet })
        {
            pairs.Add(($"natural and {covering}", default(CharacterVoiceSettings), new(default, Covering: covering)));
            pairs.Add(($"deep and {covering}", new(deep), new(deep, Covering: covering)));
        }

        foreach (var (name, first, second) in pairs)
        {
            yield return (name + ", there", first, second);
            yield return (name + ", back", second, first);
        }
    }

    /// <summary>
    /// The largest step and bend between samples around the changes, in times those of the steady tone before and after.
    /// </summary>
    private static float Clicks(float tone, Func<int, CharacterVoiceSettings> settings, int from, int to, int seed = 1)
    {
        var output = Tone(tone, 3f);
        var chain = new CharacterVoiceChain(seed: seed);
        for (var f = 0; f < output.Length / Frame; f++)
        {
            chain.Process(output.AsSpan(f * Frame, Frame), settings(f));
        }

        float steadyStep = 0f, step = 0f, steadyBend = 0f, bend = 0f;
        for (var i = Rate / 2; i < output.Length - 1; i++)
        {
            float s = Math.Abs(output[i] - output[i - 1]);
            float b = Math.Abs(output[i + 1] - 2 * output[i] + output[i - 1]);
            if (i > from * Frame - 2 && i < to * Frame + 3000)
                (step, bend) = (MathF.Max(step, s), MathF.Max(bend, b));
            else
                (steadyStep, steadyBend) = (MathF.Max(steadyStep, s), MathF.Max(steadyBend, b));
        }

        return MathF.Max(step / steadyStep, bend / steadyBend);
    }

    private static IEnumerable<(string Name, CharacterVoiceSettings Settings)> Everything()
    {
        foreach (var species in Enum.GetValues<VoiceSpeciesColour>())
        {
            if (species != VoiceSpeciesColour.None)
                yield return ($"Species {species}", new(default, species));
        }

        foreach (var covering in Enum.GetValues<VoiceCovering>())
        {
            if (covering != VoiceCovering.None)
                yield return ($"Covering {covering}", new(default, Covering: covering));
        }

        // Corners of the two sliders, each amount at its most, and things that come together in a round.
        foreach (var pitch in new[] { -4f, 0f, 4f })
        foreach (var size in new[] { -3f, 0f, 3f })
        {
            if (pitch != 0f || size != 0f)
                yield return ($"Sliders {pitch} {size}", new(new(pitch, size)));
        }

        yield return ("Dark", new(new(0, 0, brightness: -1)));
        yield return ("Thin", new(new(0, 0, brightness: 1)));
        yield return ("Rough", new(new(0, 0, roughness: 0.6f)));
        yield return ("Breath", new(new(0, 0, breathiness: 0.6f)));
        yield return ("Nose", new(new(0, 0, nasality: 1)));
        yield return ("Shaky", new(new(0, 0, tremble: 1)));
        yield return ("Most of all", new(new(4, 3, 1, 0.6f, 0.6f, 1, 1), VoiceSpeciesColour.Rasp, VoiceCovering.GasMask));
        yield return ("Least of all", new(new(-4, -3, -1, 0.6f, 0.6f, 1, 1), VoiceSpeciesColour.Shaggy, VoiceCovering.Cloth));
    }

    private static void Run(CharacterVoiceChain chain, short[] samples, CharacterVoiceSettings settings)
    {
        for (var at = 0; at < samples.Length; at += Frame)
        {
            chain.Process(samples.AsSpan(at, Math.Min(Frame, samples.Length - at)), settings);
        }
    }

    /// <summary>
    /// Four seconds: vowels of different length, loudness and resonance whose pitch wavers, and pauses.
    /// </summary>
    private static short[] Speech(float note)
    {
        var random = new Random(5);
        var result = new short[Rate * 4];
        var phase = 0.0;
        var at = 0;
        while (at < result.Length)
        {
            var length = random.Next(Rate / 8, Rate / 3);
            var loudness = 1500 + 3500 * random.NextDouble();
            var resonance = 400 + 1600 * random.NextDouble();
            for (var i = 0; i < length && at < result.Length; i++, at++)
            {
                var pitch = note * (1 + 0.08 * Math.Sin(2 * Math.PI * 1.3 * at / Rate) + 0.01 * Math.Sin(2 * Math.PI * 5.5 * at / Rate));
                phase += 2 * Math.PI * pitch / Rate;
                var sum = 0.0;
                for (var h = 1; h * pitch < 7000; h++)
                {
                    var first = Math.Log2(h * pitch / resonance) * 3;
                    var second = Math.Log2(h * pitch / 2700) * 4;
                    sum += (0.04 + Math.Exp(-first * first) + 0.2 * Math.Exp(-second * second)) * Math.Sin(h * phase + h * h * 0.7);
                }

                result[at] = (short) (loudness * sum * Math.Sqrt(note / 120) * Math.Sin(Math.PI * i / length));
            }

            at += random.Next(Rate / 20, Rate / 6);
        }

        // As loud as somebody close to a microphone.
        var scale = 3277 / Math.Sqrt(result.Where(x => Math.Abs((int) x) > 160).Average(x => (double) x * x));
        return Array.ConvertAll(result, x => (short) Math.Clamp(x * scale, -32000, 32000));
    }

    private static short[] Shift(short[] input, float pitch, float size)
    {
        var output = (short[]) input.Clone();
        Run(new CharacterVoiceChain(), output, new(new(pitch, size)));
        return output;
    }

    private static short[] Tone(float frequency, float seconds)
    {
        var result = new short[(int) (Rate * seconds) / Frame * Frame];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = (short) (8000 * Math.Sin(2 * Math.PI * frequency * i / Rate));
        }

        return result;
    }

    /// <summary>All overtones of a note, loudest around one resonance.</summary>
    private static short[] Vowel(float note, float resonance)
    {
        var result = new short[Rate * 2];
        for (var i = 0; i < result.Length; i++)
        {
            var sum = 0.0;
            for (var h = 1; h * note < 7000; h++)
            {
                var distance = Math.Log2(h * note / resonance) * 12;
                sum += (0.05 + Math.Exp(-distance * distance / 50)) * Math.Sin(2 * Math.PI * h * note * i / Rate + h * h * 0.7);
            }

            result[i] = (short) (2500 * sum * Math.Sqrt(note / 120));
        }

        return result;
    }

    private static double Strength(short[] samples, double frequency)
    {
        double re = 0, im = 0;
        const int from = Rate / 2;
        for (var i = from; i < from + Rate; i++)
        {
            var window = 0.5 - 0.5 * Math.Cos(2 * Math.PI * (i - from) / Rate);
            var (sin, cos) = Math.SinCos(2 * Math.PI * frequency * i / Rate);
            re += samples[i] * window * cos;
            im += samples[i] * window * sin;
        }

        return Math.Sqrt(re * re + im * im);
    }

    private static float Loudest(short[] samples, float low, float high)
    {
        double best = 0, at = 0;
        for (double f = low; f < high; f += 1)
        {
            if (Strength(samples, f) is var s && s > best)
                (best, at) = (s, f);
        }

        for (var f = at - 1; f < at + 1; f += 0.05)
        {
            if (Strength(samples, f) is var s && s > best)
                (best, at) = (s, f);
        }

        return (float) at;
    }

    /// <summary>The pitch of a sound with overtones, from how well it repeats.</summary>
    private static float Note(short[] samples)
    {
        double Repeats(int lag)
        {
            double sum = 0, a = 0, b = 0;
            for (var i = Rate / 2; i < Rate * 3 / 2; i++)
            {
                sum += (double) samples[i] * samples[i + lag];
                a += (double) samples[i] * samples[i];
                b += (double) samples[i + lag] * samples[i + lag];
            }

            return sum / Math.Sqrt(a * b);
        }

        var lags = Enumerable.Range(Rate / 400, Rate / 55 - Rate / 400).Select(l => (Lag: l, R: Repeats(l))).ToList();
        var top = lags.Max(l => l.R);
        var i = lags.FindIndex(l => l.R > top * 0.93);
        while (i + 1 < lags.Count && lags[i + 1].R > lags[i].R)
        {
            i++;
        }

        // A more exact value from the tenth repetition.
        var lag = (double) lags[i].Lag;
        for (var times = 2; times <= 10; times++)
        {
            var middle = (int) Math.Round(lag * times);
            var best = Enumerable.Range(middle - 3, 7).MaxBy(Repeats);
            var (l, m, r) = (Repeats(best - 1), Repeats(best), Repeats(best + 1));
            lag = (best + 0.5 * (l - r) / (l - 2 * m + r)) / times;
        }

        return (float) (Rate / lag);
    }

    /// <summary>The middle of the resonance, from the strength of the overtones around it.</summary>
    private static float Resonance(short[] samples, float note)
    {
        double sum = 0, weights = 0;
        for (var h = 1; h * note < 3200; h++)
        {
            var strength = Math.Pow(Strength(samples, h * note), 2);
            var weight = strength / h;
            sum += weight * Math.Log2(h * note);
            weights += weight;
        }

        return (float) Math.Pow(2, sum / weights);
    }

    private static float Level(short[] samples)
    {
        var sum = samples.Sum(x => (double) x * x);
        return (float) (10 * Math.Log10(sum / samples.Length + 1e-9));
    }

    private static void Check(bool condition, string message)
    {
        Assert.That(condition, message);
    }
}
