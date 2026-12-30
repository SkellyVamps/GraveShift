// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Numerics;
using System.Reflection;
using Content.Goobstation.Client.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.GameTicking;
using Content.Shared.Input;
using Robust.Client.Input;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Network;
using ClientVoiceSystem = Content.Goobstation.Client.VoiceChat.VoiceChatSystem;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The talking modes from the client's side: the key, telling the server, and hearing a far shout.
/// </summary>
[TestOf(typeof(ClientVoiceSystem))]
public sealed class VoiceTalkModeClientTest : VoiceGameTest
{
    private static PoolSettings Reconnecting => new() { Connected = true, Dirty = true };

    [SidedDependency(Side.Client)] private IInputManager _input = default!;
    [SidedDependency(Side.Client)] private ILocalizationManager _loc = default!;
    [SidedDependency(Side.Client)] private IClientNetManager _clientNet = default!;
    [SidedDependency(Side.Client)] private ClientVoiceSystem _clientSystem = default!;
    [SidedDependency(Side.Client)] private SharedTransformSystem _clientTransforms = default!;

    private async Task AssertMode(VoiceTalkMode client, VoiceTalkMode server, string when)
    {
        await RunTicksSync(5);
        await Client.WaitAssertion(() => Assert.That(ClientVoice.TalkMode, Is.EqualTo(client), $"Client, {when}."));
        await Server.WaitAssertion(() =>
            Assert.That(Voice.GetTalkMode(ServerSession!.UserId), Is.EqualTo(server), $"Server, {when}."));
    }

    [Test]
    public async Task TheKeyCyclesTheModeAndTellsTheServer()
    {
        await EmbodyClient(0f);
        await Client.WaitAssertion(() =>
        {
            Assert.That(_input.TryGetKeyBinding(ContentKeyFunctions.VoiceCycleMode, out var binding), Is.True);
            Assert.That(binding!.BaseKey, Is.EqualTo(Keyboard.Key.J));
            Assert.That(_loc.HasString("ui-options-function-voice-cycle-mode"), Is.True);
        });

        foreach (var expected in new[] { VoiceTalkMode.Shout, VoiceTalkMode.Whisper, VoiceTalkMode.Talk })
        {
            await Client.WaitPost(() => _input.KeyDown(new KeyEventArgs(Keyboard.Key.J, false, false, false, false, false, 0)));
            await RunTicksSync(2);
            await Client.WaitPost(() => _input.KeyUp(new KeyEventArgs(Keyboard.Key.J, false, false, false, false, false, 0)));
            await AssertMode(expected, expected, "after pressing the key");
        }

        // A value the server does not know is ignored.
        await Client.WaitPost(() => ClientVoice.SetTalkMode(VoiceTalkMode.Shout));
        await RunTicksSync(5);
        await Client.WaitPost(() => _clientNet.ClientSendMessage(new MsgVoiceTalkMode { Mode = (VoiceTalkMode) 7 }));
        await AssertMode(VoiceTalkMode.Shout, VoiceTalkMode.Shout, "after an unknown value");
    }

    [Test]
    [PairConfig(nameof(Reconnecting))]
    public async Task ReconnectingAndANewRoundReturnToTalk()
    {
        await Client.WaitPost(() => ClientVoice.CycleTalkMode());
        await AssertMode(VoiceTalkMode.Shout, VoiceTalkMode.Shout, "after switching");

        await Server.WaitPost(() =>
            SEntMan.EntityNetManager!.SendSystemNetworkMessage(new RoundRestartCleanupEvent(), ServerSession!.Channel));
        await AssertMode(VoiceTalkMode.Talk, VoiceTalkMode.Talk, "after a round restart");

        await Client.WaitPost(() => ClientVoice.CycleTalkMode());
        await AssertMode(VoiceTalkMode.Shout, VoiceTalkMode.Shout, "after switching again");

        var user = ServerSession!.UserId;
        var name = ServerSession.Name;
        await Client.WaitPost(() => _clientNet.ClientDisconnect("For testing"));
        await RunTicksSync(20);
        // The server keeps the choice, so it is the client that has to reset it.
        await Server.WaitAssertion(() => Assert.That(Voice.GetTalkMode(user), Is.EqualTo(VoiceTalkMode.Shout)));

        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => _clientNet.ClientConnect(null!, 0, name));
        await RunTicksSync(20);
        await Server.WaitAssertion(() => Assert.That(ServerSession!.UserId, Is.EqualTo(user)));
        await AssertMode(VoiceTalkMode.Talk, VoiceTalkMode.Talk, "after reconnecting");
    }

    [Test]
    public async Task AFarShoutFromAnUnknownSpeakerIsHeard()
    {
        // The test pool sends everything to everyone. Turn that off and keep the view small, so that the
        // speaker, 15 tiles off, is never sent to the client.
        await OverrideCVar(Side.Server, CVars.NetPVS, true);
        await OverrideCVar(Side.Server, CVars.NetMaxUpdateRange, 10f);
        await EmbodyClient(1f);
        await RunTicksSync(20);
        var (speaker, body) = await AddPlayer(16f);
        await SetMode(speaker, VoiceTalkMode.Shout);

        var netBody = NetEntity.Invalid;
        await Server.WaitPost(() => netBody = SEntMan.GetNetEntity(body));

        var frames = await Speak(speaker);
        Assert.That(frames, Has.Count.EqualTo(1));
        var frame = frames[0];
        Assert.That(frame.Range, Is.EqualTo(16f));
        Assert.That(frame.FallbackPosition, Is.Not.Null);
        Assert.That(Vector2.Distance(frame.FallbackPosition!.Value, new Vector2(16f, 0f)), Is.LessThan(0.5f));

        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.TryGetEntity(netBody, out _), Is.False, "The client knows the speaker, so this proves nothing.");

            var listener = _clientTransforms.GetMapCoordinates(Client.AttachedEntity!.Value);
            var getParams = typeof(ClientVoiceSystem).GetMethod("GetParams", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(getParams, Is.Not.Null);
            var parameters = (VoicePlaybackParams) getParams!.Invoke(_clientSystem, [_clientSystem.Streams[frame.Speaker], listener])!;

            Assert.That(parameters.Gain, Is.GreaterThan(0f));
            Assert.That(parameters.Audibility, Is.GreaterThan(0f));
        });
    }
}
