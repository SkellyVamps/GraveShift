// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Wires;
using ClientVoiceSystem = Content.Goobstation.Client.VoiceChat.VoiceChatSystem;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The volume of a handheld radio's or intercom's speaker.
/// </summary>
[TestOf(typeof(VoiceRadioDeviceSystem))]
public sealed class VoiceLoudspeakerTest : VoiceRadioDeviceGameTest
{
    [Test]
    public async Task VolumeSetsHowFarAndHowLoud()
    {
        var (speaker, _) = await AddPlayer(0f);
        await AddHandheld(0.5f, microphone: true);
        var radio = await AddHandheld(Far, speaker: true);
        var (near, _) = await AddPlayer(Far + 2f);
        var (far, _) = await AddPlayer(Far + 5f);
        var (tooFar, _) = await AddPlayer(Far + 11f);

        Assert.That(await Gain(near), Is.GreaterThan(0.7f), "As it leaves the factory.");
        Assert.That(await Routes(speaker, far), Is.EqualTo(new[] { VoiceRoute.RadioSpeaker }), "As it leaves the factory.");
        Assert.That(await Routes(speaker, tooFar), Is.Empty, "As it leaves the factory.");

        await SetVolume(radio, VoiceRadioVolume.Quiet);
        Assert.That(await Gain(near), Is.GreaterThan(0.9f), "The highest quiet volume.");
        Assert.That(await Routes(speaker, far), Is.Empty);

        await SetVolume(radio, 0.1f);
        Assert.That(await Gain(near), Is.EqualTo(0.5f).Within(0.1f), "Half of quiet.");
        Assert.That(await Routes(speaker, far), Is.Empty);

        await SetVolume(radio, 0.3f);
        var low = await Gain(far);
        await SetVolume(radio, 1f);
        Assert.That(await Gain(far), Is.GreaterThan(low));
        Assert.That(await Routes(speaker, tooFar), Is.Empty);

        await SetVolume(radio, 0f);
        Assert.That(await Routes(speaker, near), Is.Empty, "Volume 0.");

        // The volume counts as well when walls and air do not.
        await OverrideCVar(Side.Server, GoobCVars.VoiceChatAcoustics, false);
        Assert.That(await Routes(speaker, near), Is.Empty, "Volume 0 without acoustics.");
        await SetVolume(radio, 0.1f);
        Assert.That(await Gain(near), Is.EqualTo(0.5f).Within(0.1f), "Without acoustics.");

        async Task<float> Gain(Robust.Shared.Player.ICommonSession listener)
        {
            var entry = (await Audience(speaker, listener)).Single();
            Assert.That(entry.Route, Is.EqualTo(VoiceRoute.RadioSpeaker));
            return entry.Volume * (entry.Acoustic?.GainFactor ?? 1f);
        }
    }

    /// <summary>
    /// With acoustics off the client judges walls itself, whatever the volume.
    /// </summary>
    [Test]
    public async Task WallsStillMuffleAQuieterSpeakerWithoutAcoustics()
    {
        await StartVoiceRadio();
        await OverrideCVar(Side.Server, GoobCVars.VoiceChatAcoustics, false);
        await BuildCorridor();
        await EmbodyClient(Obstacle - 0.5f, 0.5f);
        var (speaker, _) = await AddPlayer(Far);
        await AddHandheld(Far + 0.5f, microphone: true);
        var radio = await AddHandheld(Obstacle + 1.5f, 0.5f, speaker: true);
        await SetVolume(radio, 0.3f);
        await BuildAcross("WallSolid");

        await ForgetFrames();
        // The radio mixer waits for a second frame and a short real delay before it sends.
        await Server.WaitPost(() =>
        {
            for (var i = 0; i < 4; i++)
                HandleFrame(speaker);
        });
        var frames = await Frames();
        for (var i = 0; i < 100 && frames.Count == 0; i++)
        {
            await Task.Delay(20);
            await RunTicksSync(2);
            frames = await Frames();
        }

        Assert.That(frames, Is.Not.Empty);
        Assert.That(frames[0].Acoustic, Is.Null);
        Assert.That(frames[0].Volume, Is.EqualTo(VoiceRadioVolume.GetGain(0.3f)).Within(0.001f));
        await Client.WaitAssertion(() =>
        {
            var stream = CEntMan.System<ClientVoiceSystem>().Streams[frames[0].Speaker];
            Assert.That(stream.Muffle, Is.GreaterThan(0.5f), "The wall did not muffle it.");
        });
    }

    [Test]
    public async Task ALoudRadioIsNotReplacedByAQuietOneCloserBy()
    {
        var (speaker, _) = await AddPlayer(0f);
        await AddHandheld(0.5f, microphone: true);
        var (listener, _) = await AddPlayer(Far);
        var quiet = await AddHandheld(Far + 1f, speaker: true);
        var loud = await AddHandheld(Far - 3f, speaker: true);
        await SetVolume(quiet, 0.02f);
        await SetVolume(loud, 1f);

        Assert.That((await Audience(speaker, listener)).Single().Range, Is.GreaterThan(5f));
    }

    [Test]
    public async Task AnIntercomWithoutPowerIsSilent()
    {
        await BuildCorridor();
        var (speaker, _) = await AddPlayer(Far);
        await AddHandheld(Far + 0.5f, microphone: true, prototype: "RadioHandheldSecurity");
        var (listener, _) = await AddPlayer(0.5f, 0.5f);
        var intercom = await AddIntercom(1, SecurityChannel, speaker: true);
        Assert.That(await Routes(speaker, listener), Is.EqualTo(new[] { VoiceRoute.RadioSpeaker }));

        await SetPower(intercom, false);
        Assert.That(await Routes(speaker, listener), Is.Empty);
        await SetPower(intercom, true);
        Assert.That(await Routes(speaker, listener), Is.EqualTo(new[] { VoiceRoute.RadioSpeaker }), "It has power again.");
    }

    [Test]
    public async Task OnlySensibleVolumesAreTaken()
    {
        var radio = await AddHandheld(0f);
        Assert.That(await SetVolume(radio, 0.5f), Is.EqualTo(0.5f));
        Assert.That(await SetVolume(radio, float.NaN), Is.EqualTo(0.5f));
        Assert.That(await SetVolume(radio, float.PositiveInfinity), Is.EqualTo(0.5f));
        Assert.That(await SetVolume(radio, 0.7f, WiresUiKey.Key), Is.EqualTo(0.5f), "From another window.");
        Assert.That(await SetVolume(radio, 7f), Is.EqualTo(1f));
        Assert.That(await SetVolume(radio, -7f), Is.EqualTo(0f));

        await BuildCorridor();
        var intercom = await AddIntercom(1, Common);
        Assert.That(await SetVolume(intercom, 0.5f), Is.EqualTo(0.5f));
        await SetPower(intercom, false);
        Assert.That(await SetVolume(intercom, 0.9f), Is.EqualTo(0.5f), "Without power.");
    }
}
