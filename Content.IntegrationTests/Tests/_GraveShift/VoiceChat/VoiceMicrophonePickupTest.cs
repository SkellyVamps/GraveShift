// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.Shared.Radio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// A switched-on microphone hears as ears do, but no further than its own range, which is 4 tiles for a handheld radio
/// and 2 for an intercom.
/// </summary>
[TestOf(typeof(VoiceChatSystem))]
public sealed class VoiceMicrophonePickupTest : VoiceRadioDeviceGameTest
{
    [TestCase(null, true)]
    [TestCase("WallSolid", false)]
    [TestCase("Airlock", true)]
    [TestCase("Window", true)]
    public async Task ThroughWhatIsInTheWay(string? obstacle, bool heard)
    {
        await BuildCorridor();
        var (speaker, _) = await AddPlayer(Obstacle - 0.5f, 0.5f);
        await AddHandheld(Obstacle + 1.5f, 0.5f, microphone: true);
        var (listener, _) = await AddPlayer(Far);
        await AddHandheld(Far + 1f, speaker: true);
        if (obstacle != null)
            await BuildAcross(obstacle);

        Assert.That(await Routes(speaker, listener), Has.Count.EqualTo(heard ? 1 : 0));

        // A whisper does not get through anything.
        await SetMode(speaker, VoiceTalkMode.Whisper);
        Assert.That(await Routes(speaker, listener), Has.Count.EqualTo(obstacle == null ? 1 : 0), "Whispered.");
    }

    [Test]
    public async Task AClosedDoorIsSilentForAnIntercom()
    {
        await BuildCorridor();
        var (speaker, _) = await AddPlayer(Obstacle - 0.5f, 0.5f);
        await AddIntercom(Obstacle + 1, Common, microphone: true);
        Assert.That(await SentOn(speaker), Is.EqualTo(Common));

        // It needs a clear way to the speaker, also for typed speech.
        await BuildAcross("Airlock");
        Assert.That(await SentOn(speaker), Is.Empty);
    }

    [Test]
    public async Task VacuumIsSilent()
    {
        await BuildCorridor();
        var (speaker, _) = await AddPlayer(0.5f, 0.5f);
        await AddHandheld(1.5f, 0.5f, microphone: true);
        Assert.That(await SentOn(speaker), Is.EqualTo(HandheldChannel));

        await Server.WaitPost(() => SetVacuum(Map));
        await RunTicksSync(60);
        Assert.That(await SentOn(speaker), Is.Empty);
    }

    [Test]
    public async Task HowLoudTheySpeakCountsWithinTheRangeOfTheMicrophone()
    {
        var (speaker, body) = await AddPlayer(0f);
        await AddHandheld(3.5f, microphone: true);
        var (listener, _) = await AddPlayer(Far);
        await AddHandheld(Far + 1f, speaker: true);

        foreach (var (mode, distance, heard) in new[]
                 {
                     (VoiceTalkMode.Whisper, 3.5f, false),
                     (VoiceTalkMode.Talk, 3.5f, true),
                     (VoiceTalkMode.Whisper, 2f, true),
                     (VoiceTalkMode.Talk, 5f, false),
                     (VoiceTalkMode.Shout, 5f, false),
                 })
        {
            await Move(body, 3.5f - distance);
            await SetMode(speaker, mode);
            Assert.That(await Routes(speaker, listener), Has.Count.EqualTo(heard ? 1 : 0), $"{mode} at {distance} tiles.");
        }
    }

    /// <summary>
    /// The nearest microphone sends the voice, unless its radio is jammed.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task AJammedRadioLeavesTheVoiceToTheNextOne(bool held)
    {
        var (speaker, body) = await AddPlayer(0f);
        var own = await AddHandheld(0f, microphone: true);
        await Give(body, own);
        var (listener, _) = await AddPlayer(Far);
        await AddHandheld(Far + 1f, speaker: true);
        if (held)
            await Talk(speaker, own);
        Assert.That(await Routes(speaker, listener), Has.Count.EqualTo(1));

        // It reaches a tile past the speaker, and so not to the second radio.
        await Server.WaitPost(() =>
        {
            var jammer = SEntMan.Spawn("RadioJammer", new MapCoordinates(0f, 0f, Map));
            SEntMan.EnsureComponent<ActiveRadioJammerComponent>(jammer);
            var settings = SEntMan.GetComponent<RadioJammerComponent>(jammer);
            var range = settings.Settings[settings.SelectedPowerLevel].Range;
            Transforms.SetMapCoordinates(jammer, new MapCoordinates(1f - range, 0f, Map));
        });
        Assert.That(await Routes(speaker, listener), Is.Empty, "Jammed.");
        Assert.That(await SentOn(speaker), Is.EqualTo(HandheldChannel), "The log keeps the attempt.");

        await AddHandheld(2f, microphone: true);
        Assert.That(await Routes(speaker, listener), Has.Count.EqualTo(1), "The other radio works.");
        Assert.That(await SentOn(speaker), Is.EqualTo(HandheldChannel));
    }

    /// <summary>
    /// Several people speak on one frequency, and only some of them stand behind a door.
    /// </summary>
    [Test]
    public async Task WhatIsInTheWayChangesOnlyThatVoice()
    {
        await EmbodyClient(0f);
        var alone = await Mix((400, null));
        var softened = await Mix((400, VoiceAcoustic.From(0.5f, 0f)));
        Assert.That(softened / alone, Is.EqualTo(0.5).Within(0.1), "Half the volume.");

        var high = await Mix((3000, null));
        Assert.That(await Mix((3000, VoiceAcoustic.From(1f, 0.55f))), Is.LessThan(high * 0.7), "Light.");
        Assert.That(await Mix((3000, VoiceAcoustic.From(1f, 0.7f))), Is.LessThan(high * 0.2), "Heavy.");

        var together = await Mix((400, null), (3000, VoiceAcoustic.From(0f, 1f)));
        Assert.That(together / alone, Is.EqualTo(1).Within(0.1), "The clear voice suffered for the other one.");
    }

    /// <summary>
    /// Sends tones as different speakers through a mixer, and returns how loud the test client hears them together.
    /// </summary>
    private async Task<double> Mix(params (int Frequency, VoiceAcoustic? Pickup)[] tones)
    {
        const int frames = 6;
        await ForgetFrames();
        await Server.WaitPost(() =>
        {
            var channel = ServerSession!.Channel;
            var mixer = new VoiceRadioMixer(HandheldChannel, Server.ResolveDependency<IServerNetManager>(), () => 60000);
            var targets = new Dictionary<INetChannel, VoiceMixTarget> { [channel] = new(NetEntity.Invalid, VoiceRoute.Radio, true, 0f) };
            for (var frame = 0; frame < frames; frame++)
            {
                var speaker = (ushort) 50000;
                foreach (var (frequency, pickup) in tones)
                {
                    var pcm = new short[VoiceCodec.FrameSamples];
                    for (var i = 0; i < pcm.Length; i++)
                    {
                        var time = (frame * pcm.Length + i) / (double) VoiceCodec.SampleRate;
                        pcm[i] = (short) (8000 * Math.Sin(2 * Math.PI * frequency * time));
                    }

                    mixer.Push(speaker++, pcm, 0, targets, TimeSpan.Zero, pickup);
                }
            }

            for (var time = 0; time < 300; time += 20)
            {
                mixer.Process(TimeSpan.FromMilliseconds(time), VoiceFormat.Wide4);
            }
        });
        await RunTicksSync(10);

        var received = await Frames();
        Assert.That(received, Has.Count.AtLeast(frames));
        var decoder = new VoiceDecoder();
        var buffer = new short[VoiceCodec.FrameSamples];
        var sum = 0.0;
        for (var frame = 0; frame < frames; frame++)
        {
            Assert.That(decoder.Decode(received[frame].Payload, received[frame].Format, buffer), Is.True);
            // The filters need a moment to settle.
            if (frame >= 2)
                sum += buffer.Sum(sample => (double) sample * sample);
        }

        return Math.Sqrt(sum);
    }
}
