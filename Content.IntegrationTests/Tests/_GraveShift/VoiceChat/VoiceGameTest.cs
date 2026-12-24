// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;
using ClientVoiceManager = Content.Goobstation.Client.VoiceChat.VoiceChatManager;
using ServerVoiceSystem = Content.Goobstation.Server.VoiceChat.VoiceChatSystem;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// Players standing at known distances on an empty map. Extra players are dummy sessions, whose messages the
/// server drops, so anything that has to be received is received by the test client.
/// </summary>
public abstract class VoiceGameTest : GameTest
{
    protected const string Human = "MobHuman";

    [SidedDependency(Side.Server)] protected ServerVoiceSystem Voice = default!;
    [SidedDependency(Side.Server)] protected IPlayerManager Players = default!;
    [SidedDependency(Side.Server)] protected SharedTransformSystem Transforms = default!;
    [SidedDependency(Side.Client)] protected ClientVoiceManager ClientVoice = default!;

    private readonly List<MsgVoiceFrame> _frames = new();
    private Action<MsgVoiceFrame>? _onFrame;
    private ushort _sequence;
    protected MapId Map;

    public override async Task DoSetup()
    {
        await base.DoSetup();

        // The recordings of test frames are of no use to anyone.
        await OverrideCVar(Side.Server, GoobCVars.VoiceLogEnabled, false);

        Map = (await Pair.CreateTestMap()).MapId;
        _onFrame = frame => _frames.Add(frame);
        await Client.WaitPost(() => ClientVoice.FrameReceived += _onFrame);
    }

    [TearDown]
    public async Task StopListening()
    {
        if (_onFrame == null)
            return;

        await Client.WaitPost(() => ClientVoice.FrameReceived -= _onFrame);

        // Stop the web server before the settings are put back one by one.
        await Server.WaitPost(() => Server.CfgMan.SetCVar(GoobCVars.VoiceChatEnabled, false));
    }

    /// <summary>
    /// A body that stays healthy on an airless map for as long as a test needs it. Server thread.
    /// </summary>
    protected EntityUid SpawnBody(string prototype, float x, float y = 0f, MapId? map = null)
    {
        var uid = SEntMan.SpawnEntity(prototype, new MapCoordinates(new Vector2(x, y), map ?? Map));
        SEntMan.RemoveComponent<BarotraumaComponent>(uid);
        SEntMan.RemoveComponent<RespiratorComponent>(uid);
        return uid;
    }

    protected async Task<(ICommonSession Session, EntityUid Body)> AddPlayer(float x, float y = 0f, string prototype = Human)
    {
        var session = await Server.AddDummySession();
        await RunTicksSync(5);
        return (session, await Embody(session, x, y, prototype));
    }

    /// <summary>
    /// Puts the test client into a body, so that it can listen.
    /// </summary>
    protected Task<EntityUid> EmbodyClient(float x, float y = 0f)
    {
        return Embody(ServerSession!, x, y, Human);
    }

    private async Task<EntityUid> Embody(ICommonSession session, float x, float y, string prototype)
    {
        var body = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            if (session.Status != SessionStatus.InGame)
                Players.JoinGame(session);

            body = SpawnBody(prototype, x, y);
            Assert.That(Players.SetAttachedEntity(session, body, true), Is.True);
        });
        await RunTicksSync(5);
        return body;
    }

    protected async Task Move(EntityUid uid, float x, float y = 0f, MapId? map = null)
    {
        await Server.WaitPost(() => Transforms.SetMapCoordinates(uid, new MapCoordinates(new Vector2(x, y), map ?? Map)));
        await RunTicksSync(5);
    }

    protected async Task SetMode(ICommonSession session, VoiceTalkMode mode)
    {
        await Server.WaitPost(() => Voice.SetTalkMode(session.UserId, mode));
    }

    /// <summary>
    /// Who the speaker's voice would reach, as far as one listener is concerned.
    /// </summary>
    protected async Task<List<VoiceAudienceEntry>> Audience(ICommonSession speaker, ICommonSession listener)
    {
        var entries = new List<VoiceAudienceEntry>();
        await Server.WaitPost(() => entries = Voice.GetAudience(speaker).Where(entry => entry.Listener == listener.UserId).ToList());
        return entries;
    }

    /// <summary>
    /// Sends one frame of the speaker's microphone through the server. Server thread.
    /// </summary>
    protected void HandleFrame(ICommonSession speaker)
    {
        // Silence in the microphone's format is a valid frame.
        var frame = new VoiceWebFrame(speaker.UserId,
            _sequence++,
            VoiceCodec.FlagTransmissionStart,
            new byte[VoiceCodec.FrameBytes],
            Array.Empty<byte>());
        Voice.HandleFrame(frame, SGameTiming.RealTime);
    }

    /// <summary>
    /// Speaks one frame and returns what reached the test client.
    /// </summary>
    protected async Task<List<MsgVoiceFrame>> Speak(ICommonSession speaker)
    {
        await ForgetFrames();
        await Server.WaitPost(() => HandleFrame(speaker));
        await RunTicksSync(5);
        return await Frames();
    }

    protected async Task ForgetFrames()
    {
        await Client.WaitPost(() => _frames.Clear());
    }

    protected async Task<List<MsgVoiceFrame>> Frames()
    {
        var frames = new List<MsgVoiceFrame>();
        await Client.WaitPost(() => frames = _frames.ToList());
        return frames;
    }
}
