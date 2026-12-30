// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Reflection;
using Content.Goobstation.Client.VoiceChat;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Robust.Shared.Map;
using Robust.Shared.Player;
using ClientVoiceSystem = Content.Goobstation.Client.VoiceChat.VoiceChatSystem;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The ear and the volume that the client plays the primary and the secondary channel with.
/// </summary>
[TestOf(typeof(ClientVoiceSystem))]
public sealed class VoiceEarClientTest : VoiceTuningGameTest
{
    [SidedDependency(Side.Client)] private ClientVoiceSystem _clientSystem = default!;

    public override async Task DoSetup()
    {
        await base.DoSetup();
        await OverrideCVar(Side.Client, GoobCVars.VoiceChatPrimaryEar, (int) VoiceEar.Left);
        await OverrideCVar(Side.Client, GoobCVars.VoiceChatSecondaryEar, (int) VoiceEar.Right);
        await OverrideCVar(Side.Client, GoobCVars.VoiceChatPrimaryVolume, 1f);
        await OverrideCVar(Side.Client, GoobCVars.VoiceChatSecondaryVolume, 1f);
        await OverrideCVar(Side.Client, GoobCVars.VoiceChatVolume, 1f);
        await OverrideCVar(Side.Client, GoobCVars.VoiceChatRadioVolume, 1f);
    }

    [Test]
    public async Task TheChannelsSlotDecidesTheEar()
    {
        var stream = await HearRadio();
        var client = ServerSession!;
        await AssertEar(stream, VoiceEar.Left, "on the primary channel");

        await Pick(client, VoiceRadioSlot.Secondary, Channel);
        await AssertEar(stream, VoiceEar.Left, "on both");
        await OverrideCVar(Side.Client, GoobCVars.VoiceChatPrimaryEar, (int) VoiceEar.Off);
        await AssertEar(stream, VoiceEar.Right, "on both, with the primary ear off");
        await OverrideCVar(Side.Client, GoobCVars.VoiceChatPrimaryEar, (int) VoiceEar.Left);

        await Pick(client, VoiceRadioSlot.Primary, SubChannel);
        await AssertEar(stream, VoiceEar.Right, "on the secondary channel");

        await OverrideCVar(Side.Client, GoobCVars.VoiceChatSecondaryEar, (int) VoiceEar.Both);
        await AssertEar(stream, VoiceEar.Both, "after changing the setting");

        await OverrideCVar(Side.Client, GoobCVars.VoiceChatSecondaryEar, (int) VoiceEar.Right);
        await Pick(client, VoiceRadioSlot.Secondary, null);
        await AssertEar(stream, VoiceEar.Both, "on neither");
    }

    [Test]
    public async Task OnlyTheOwnRadioIsInOneEar()
    {
        var stream = await HearRadio();
        await AssertEar(stream, VoiceEar.Left, "by radio");

        foreach (var route in new[] { VoiceRoute.RadioSpeaker, VoiceRoute.Direct, VoiceRoute.Call, VoiceRoute.Telephone, VoiceRoute.Broadcast })
        {
            await Client.WaitPost(() => stream.Route = route);
            await AssertEar(stream, VoiceEar.Both, $"by {route}");
        }
    }

    [Test]
    public async Task EachSlotHasItsVolume()
    {
        var stream = await HearRadio();
        var parameters = await GetParams(stream);
        Assert.That(parameters.Ear, Is.EqualTo(VoiceEar.Left));
        Assert.That(parameters.Gain * parameters.Boost, Is.EqualTo(1f).Within(0.001f));

        await OverrideCVar(Side.Client, GoobCVars.VoiceChatPrimaryVolume, 0.5f);
        await AssertVolume(0.5f, "turned down");
        await OverrideCVar(Side.Client, GoobCVars.VoiceChatPrimaryVolume, 2f);
        await AssertVolume(2f, "turned up");
        await OverrideCVar(Side.Client, GoobCVars.VoiceChatSecondaryVolume, 0f);
        await AssertVolume(2f, "with the other channel turned down");

        // The rest of a sound that is still playing.
        await OverrideCVar(Side.Client, GoobCVars.VoiceChatPrimaryEar, (int) VoiceEar.Off);
        await AssertVolume(0f, "turned off");

        async Task AssertVolume(float expected, string when)
        {
            var now = await GetParams(stream);
            Assert.That(now.Gain * now.Boost, Is.EqualTo(expected).Within(0.001f), when);
        }
    }

    [Test]
    public async Task AnOrdinaryGhostHearsTheDeadInBothEars()
    {
        // As left behind by the living: this ear is off.
        await OverrideCVar(Side.Client, GoobCVars.VoiceChatPrimaryEar, (int) VoiceEar.Off);
        await Server.WaitPost(() =>
        {
            var ghost = SEntMan.Spawn(Ghost, new MapCoordinates(Far, 0f, Map));
            Players.SetAttachedEntity(ServerSession!, ghost, true);
        });
        await RunTicksSync(10);
        var (speaker, _) = await AddPlayer(0f, 0f, Ghost);
        await AlwaysOn(speaker, VoiceChannels.Dead);

        var stream = await Hear(speaker, VoiceChannels.Dead);
        await AssertEar(stream, VoiceEar.Both, "as an ordinary ghost");
        var parameters = await GetParams(stream);
        Assert.That(parameters.Gain * parameters.Boost, Is.EqualTo(1f).Within(0.001f));
    }

    /// <summary>
    /// Lets the client hear someone on its primary channel from far away.
    /// </summary>
    private async Task<VoicePlaybackStream> HearRadio()
    {
        var body = await EmbodyClient(Far);
        await Wear(body, Headset);
        var (speaker, _) = await AddWearer(0f);
        await AlwaysOn(speaker, Channel);
        return await Hear(speaker, Channel);
    }

    private async Task<VoicePlaybackStream> Hear(ICommonSession speaker, string channel)
    {
        VoicePlaybackStream? found = null;
        // Radio voices are mixed on the server in real time, a few frames behind.
        for (var i = 0; i < 100 && found == null; i++)
        {
            await Server.WaitPost(() => HandleFrame(speaker));
            await RunTicksSync(2);
            await Task.Delay(20);
            await Client.WaitPost(() =>
            {
                var name = VoiceChannels.GetInfo(CProtoMan, channel).Name;
                foreach (var stream in _clientSystem.Streams.Values)
                {
                    if (stream.Route == VoiceRoute.Radio && _clientSystem.GetRouteLabel(stream) == name)
                        found = stream;
                }
            });
        }

        Assert.That(found, Is.Not.Null, "The client does not hear the radio.");
        return found!;
    }

    private async Task AssertEar(VoicePlaybackStream stream, VoiceEar ear, string when)
    {
        await Client.WaitAssertion(() => Assert.That(_clientSystem.GetEar(stream), Is.EqualTo(ear), when));
    }

    private async Task<VoicePlaybackParams> GetParams(VoicePlaybackStream stream)
    {
        var parameters = default(VoicePlaybackParams);
        await Client.WaitAssertion(() =>
        {
            var method = typeof(ClientVoiceSystem).GetMethod("GetParams", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);
            parameters = (VoicePlaybackParams) method!.Invoke(_clientSystem, [stream, MapCoordinates.Nullspace])!;
        });
        return parameters;
    }
}
