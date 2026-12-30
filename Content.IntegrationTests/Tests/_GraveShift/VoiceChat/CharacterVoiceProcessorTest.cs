// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The character's voice together with disguises, what is worn, megaphones and lockers, in the sound itself.
/// </summary>
[TestOf(typeof(VoiceEffectProcessor))]
public sealed class CharacterVoiceProcessorTest
{
    private const int Frame = VoiceCodec.FrameSamples;
    private const int Frames = 100;

    private static readonly VoiceProfile Low = new(-3f, -2f);
    private static readonly short[] Voice = MakeVoice();

    [Test]
    public void ARealVoiceStaysByteForByte()
    {
        var processor = new VoiceEffectProcessor();
        Assert.That(Run(processor, default, out var changed), Is.EqualTo(Voice));
        Assert.That(changed, Is.False);
        Assert.That(processor.Idle, Is.True);

        // Also when somebody had another voice before.
        Assert.That(Run(processor, Character(Low), out changed), Is.Not.EqualTo(Voice));
        Assert.That(changed, Is.True);
        Assert.That(Run(processor, default, out changed), Is.EqualTo(Voice), "The end of the old voice was still heard.");
        Assert.That(changed, Is.False);
    }

    /// <summary>
    /// Otherwise two people with the same disguiser voice could be told apart. Whispering and the noise of a radio are
    /// made at random, so they cannot be compared like this.
    /// </summary>
    [Test]
    public void ADisguiseSoundsTheSameWhateverTheCharacter()
    {
        foreach (var effect in VoiceDisguiseVoices.ForDisguiser.Where(effect => effect != VoiceEffect.Whisper))
        {
            var alone = new VoiceEffectSettings(effect, VoiceMuffle.None);
            var expected = Run(new VoiceEffectProcessor(), alone, out _);
            var processor = new VoiceEffectProcessor();
            Run(processor, Character(Low, VoiceSpeciesColour.Hiss), out _);
            Assert.That(Run(processor, alone, out _), Is.EqualTo(expected), $"{effect}");
        }
    }

    /// <summary>
    /// With a mask on, the volume is matched to the voice. What was found for the character must not count for the
    /// disguise, nor for the next body.
    /// </summary>
    [Test]
    public void AMaskKeepsNoVolumeOfTheVoiceBefore()
    {
        var before = Character(new VoiceProfile(-3f, -2f, roughness: 0.6f, breathiness: 0.6f), VoiceSpeciesColour.Rasp, VoiceCovering.GasMask) with
        {
            Body = new EntityUid(1),
        };
        var robot = Character(default, covering: VoiceCovering.GasMask) with { Effect = VoiceEffect.Robot, Body = new EntityUid(1) };
        var other = Character(new VoiceProfile(2f, 1f), covering: VoiceCovering.GasMask) with { Body = new EntityUid(2) };
        foreach (var after in new[] { robot, robot with { Megaphone = true }, other })
        {
            var expected = Run(new VoiceEffectProcessor(), after, out _);
            var processor = new VoiceEffectProcessor();
            Run(processor, before, out _);
            Assert.That(Run(processor, after, out _), Is.EqualTo(expected), $"{after}");
        }
    }

    [Test]
    public void EverythingCanBeHeardTogether()
    {
        var character = new CharacterVoiceSettings(Low, VoiceSpeciesColour.Rasp, VoiceCovering.GasMask);
        foreach (var effect in Enum.GetValues<VoiceEffect>())
        foreach (var muffle in new[] { VoiceMuffle.None, VoiceMuffle.Heavy })
        foreach (var megaphone in new[] { false, true })
        {
            var output = Run(new VoiceEffectProcessor(), new VoiceEffectSettings(effect, muffle, megaphone, character), out var changed);
            var loudness = Loudness(output) / Loudness(Voice);
            Assert.That(changed, Is.True);
            Assert.That(loudness, Is.InRange(0.02, 6.0), $"{effect}, {muffle}, megaphone {megaphone}");
        }
    }

    [Test]
    public void EachCoveringHasASoundOfItsOwn()
    {
        var sounds = Enum.GetValues<VoiceCovering>()
            .Select(covering => Run(new VoiceEffectProcessor(), Character(default, covering: covering), out _))
            .ToList();
        for (var i = 0; i < sounds.Count; i++)
        for (var j = 0; j < i; j++)
        {
            Assert.That(sounds[i], Is.Not.EqualTo(sounds[j]));
        }

        // In a locker nobody can tell what is worn.
        var locker = new VoiceEffectSettings(default, VoiceMuffle.Heavy);
        Assert.That(Run(new VoiceEffectProcessor(), Character(default, covering: VoiceCovering.Helmet) with { Muffle = VoiceMuffle.Heavy }, out _),
            Is.EqualTo(Run(new VoiceEffectProcessor(), locker, out _)));
    }

    /// <summary>
    /// The voice is played a little later than it comes in. What is still to come must not go out under another name.
    /// </summary>
    [Test]
    public void NothingIsLeftOfAnotherVoice()
    {
        var body = new EntityUid(1);
        var first = Character(Low) with { Body = body };
        foreach (var second in new[]
                 {
                     Character(new VoiceProfile(2f, 1f)) with { Body = body },
                     Character(Low, VoiceSpeciesColour.Rasp) with { Body = body },
                     first with { Body = new EntityUid(2) },
                     first with { Preview = true },
                 })
        {
            Assert.That(Heard(first, second), Is.False, $"{second}");
        }

        // The end of what was said is not played minutes later either.
        Assert.That(Heard(first, first, true), Is.False);

        // Without a change, the end of the voice is heard: this test can hear it.
        Assert.That(Heard(first, first), Is.True);

        bool Heard(VoiceEffectSettings before, VoiceEffectSettings after, bool start = false)
        {
            var processor = new VoiceEffectProcessor();
            Run(processor, before, out _);
            var silence = new short[Frame];
            processor.Process(silence, 0, Frame, after, start);
            return silence.Any(sample => sample != 0);
        }
    }

    private static VoiceEffectSettings Character(
        VoiceProfile voice,
        VoiceSpeciesColour species = VoiceSpeciesColour.None,
        VoiceCovering covering = VoiceCovering.None)
    {
        return new VoiceEffectSettings(default, VoiceMuffle.None, Character: new CharacterVoiceSettings(voice, species, covering));
    }

    private static short[] Run(VoiceEffectProcessor processor, VoiceEffectSettings settings, out bool changed)
    {
        var output = (short[]) Voice.Clone();
        changed = false;
        for (var i = 0; i < Frames; i++)
        {
            changed |= processor.Process(output, i * Frame, Frame, settings);
        }

        return output;
    }

    private static short[] MakeVoice()
    {
        var samples = new short[Frames * Frame];
        for (var i = 0; i < samples.Length; i++)
        {
            var sum = 0.0;
            for (var overtone = 1; overtone <= 20; overtone++)
            {
                sum += Math.Sin(2 * Math.PI * 140 * overtone * i / VoiceCodec.SampleRate + overtone * overtone) / overtone;
            }

            samples[i] = (short) (sum * 5000);
        }

        return samples;
    }

    private static double Loudness(short[] samples)
    {
        return Math.Sqrt(samples.Average(sample => (double) sample * sample));
    }
}
