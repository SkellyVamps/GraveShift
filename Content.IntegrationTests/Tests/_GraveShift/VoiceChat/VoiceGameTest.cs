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
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Inventory;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Client.Input;
using Robust.Client.UserInterface;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using ClientVoiceManager = Content.Goobstation.Client.VoiceChat.VoiceChatManager;
using ServerVoiceSystem = Content.Goobstation.Server.VoiceChat.VoiceChatSystem;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// Players standing at known distances on an empty map filled with air, since voice does not carry in vacuum. Extra players are dummy sessions, whose messages the
/// server drops, so anything that has to be received is received by the test client.
/// </summary>
public abstract class VoiceGameTest : GameTest
{
    protected const string Human = "MobHuman";
    protected const string Ghost = "MobObserver";
    protected const string Headset = "ClothingHeadsetEngineering";
    protected const string Channel = "Engineering";

    /// <summary>
    /// The tile of the corridor that <see cref="BuildAcross"/> closes.
    /// </summary>
    protected const int Obstacle = 3;

    [SidedDependency(Side.Server)] protected ServerVoiceSystem Voice = default!;
    [SidedDependency(Side.Server)] protected IPlayerManager Players = default!;
    [SidedDependency(Side.Server)] protected SharedTransformSystem Transforms = default!;
    [SidedDependency(Side.Client)] protected ClientVoiceManager ClientVoice = default!;
    [SidedDependency(Side.Server)] private AtmosphereSystem _atmosphere = default!;
    [SidedDependency(Side.Server)] private InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private SharedMapSystem _maps = default!;
    [SidedDependency(Side.Client)] private IInputManager _input = default!;

    private readonly List<MsgVoiceFrame> _frames = new();
    private Action<MsgVoiceFrame>? _onFrame;
    private ushort _sequence;
    private bool _radioStarted;
    protected MapId Map;

    public override async Task DoSetup()
    {
        await base.DoSetup();

        // The recordings of test frames are of no use to anyone.
        await OverrideCVar(Side.Server, GoobCVars.VoiceLogEnabled, false);

        Map = (await Pair.CreateTestMap()).MapId;
        await Server.WaitPost(() => SetAir(Map));
        _onFrame = frame => _frames.Add(frame);
        await Client.WaitPost(() => ClientVoice.FrameReceived += _onFrame);
    }

    [TearDown]
    public async Task StopListening()
    {
        if (_onFrame == null)
            return;

        await Client.WaitPost(() => ClientVoice.FrameReceived -= _onFrame);

        // The radio mixer runs on real time and goes on sending to its last listeners for 250 ms. Let it finish,
        // or the next test on this pair hears the end of this one.
        if (_radioStarted)
        {
            _radioStarted = false;
            await Task.Delay(300);
            await RunTicksSync(2);
        }

        // Stop the web server before the settings are put back one by one.
        await Server.WaitPost(() => Server.CfgMan.SetCVar(GoobCVars.VoiceChatEnabled, false));
    }

    /// <summary>
    /// Fills the map with breathable air, or with a fraction of it. Server thread.
    /// </summary>
    protected void SetAir(MapId map, float fraction = 1f)
    {
        var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
        air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard * fraction);
        air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard * fraction);
        _atmosphere.SetMapAtmosphere(SEntMan.System<SharedMapSystem>().GetMap(map), false, air);
    }

    /// <summary>
    /// Takes all the air off the map. Server thread.
    /// </summary>
    protected void SetVacuum(MapId map)
    {
        _atmosphere.SetMapAtmosphere(SEntMan.System<SharedMapSystem>().GetMap(map), true, GasMixture.SpaceGas);
    }

    /// <summary>
    /// A body that stays healthy, air or no air, for as long as a test needs it. Server thread.
    /// </summary>
    protected EntityUid SpawnBody(string prototype, float x, float y = 0f, MapId? map = null)
    {
        var uid = SEntMan.Spawn(prototype, new MapCoordinates(new Vector2(x, y), map ?? Map));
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
    /// <param name="applied">What the web server has changed the voice with. By default what the speaker needs now.</param>
    /// <param name="payload">By default silence, which is a valid frame in the microphone's format.</param>
    protected void HandleFrame(
        ICommonSession speaker,
        VoiceEffectSettings? applied = null,
        byte flags = VoiceCodec.FlagTransmissionStart,
        byte[]? payload = null)
    {
        payload ??= new byte[VoiceCodec.FrameBytes];
        var frame = new VoiceWebFrame(speaker.UserId,
            _sequence++,
            flags,
            payload,
            payload,
            applied ?? Voice.GetEffect(speaker.UserId));
        Voice.HandleFrame(frame, SGameTiming.RealTime);
    }

    /// <summary>
    /// Speaks one frame and returns what reached the test client.
    /// </summary>
    protected async Task<List<MsgVoiceFrame>> Speak(
        ICommonSession speaker,
        VoiceEffectSettings? applied = null,
        byte flags = VoiceCodec.FlagTransmissionStart,
        byte[]? payload = null)
    {
        await ForgetFrames();
        await Server.WaitPost(() => HandleFrame(speaker, applied, flags, payload));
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

    protected async Task StartVoiceRadio()
    {
        _radioStarted = true;
        // Any free port: other test servers may be running beside this one.
        await OverrideCVar(Side.Server, GoobCVars.VoiceChatWebSocketBind, "127.0.0.1:0");
        await OverrideCVar(Side.Server, GoobCVars.VoiceChatEnabled, true);
    }

    protected async Task WearHeadsets(EntityUid speaker, EntityUid listener)
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var body in new[] { speaker, listener })
            {
                var headset = SpawnBody(Headset, 0f);
                // The map has no telecommunications server.
                SEntMan.EnsureComponent<TelecomExemptComponent>(headset);
                Assert.That(_inventory.TryEquip(body, headset, "ears", silent: true, force: true), Is.True);
            }
        });
    }

    /// <summary>
    /// Selects the headset channel once the server has noticed the headset, which it does once a second.
    /// </summary>
    protected async Task Tune(EntityUid speaker)
    {
        await RunTicksSync(90);
        await Server.WaitAssertion(() =>
        {
            var radio = SEntMan.GetComponent<VoiceRadioComponent>(speaker);
            Assert.That(radio.Channels, Does.Contain((ProtoId<RadioChannelPrototype>) Channel));
            radio.Active = Channel;
        });
        await RunTicksSync(5);
    }

    /// <summary>
    /// Floor from tile -1 to 14, three wide. It has no atmosphere of its own, so the air on it is the map's.
    /// </summary>
    protected async Task BuildCorridor()
    {
        var grid = Pair.TestMap!.Grid;
        var tile = Pair.TestMap.Tile.Tile;
        await Server.WaitPost(() =>
        {
            for (var x = -1; x <= 14; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    _maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), tile);
                }
            }
        });
        await RunTicksSync(5);

        // A grid of this size is given an atmosphere, which would start out without any air.
        await Server.WaitPost(() => SEntMan.RemoveComponent<GridAtmosphereComponent>(grid.Owner));
        await RunTicksSync(5);
    }

    protected async Task<EntityUid> Place(string prototype, int x, int y, bool anchored = true)
    {
        var uid = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            var coordinates = new EntityCoordinates(Pair.TestMap!.Grid.Owner, new Vector2(x + 0.5f, y + 0.5f));
            uid = SEntMan.SpawnAttachedTo(prototype, coordinates);
            if (anchored)
                Assert.That(SEntMan.GetComponent<TransformComponent>(uid).Anchored, Is.True, prototype);
        });
        await RunTicksSync(5);
        return uid;
    }

    /// <summary>
    /// Closes the corridor with walls at the sides and the given structure in the middle, which is returned.
    /// </summary>
    protected async Task<EntityUid> BuildAcross(string middle)
    {
        await Place("WallSolid", Obstacle, -1);
        await Place("WallSolid", Obstacle, 1);
        return await Place(middle, Obstacle, 0);
    }

    /// <summary>
    /// Clicks a control, in the middle or at another part of its height.
    /// </summary>
    protected async Task Press(Control control, float height = 0.5f)
    {
        await Click(control, BoundKeyState.Down, height);
        await Click(control, BoundKeyState.Up, height);
    }

    protected async Task Click(Control control, BoundKeyState state, float height = 0.5f)
    {
        var position = new Vector2(control.PixelSize.X * 0.5f, control.PixelSize.Y * height);
        var args = new GUIBoundKeyEventArgs(
            EngineKeyFunctions.UIClick,
            state,
            new ScreenCoordinates(control.GlobalPixelPosition + position, control.Window?.Id ?? default),
            false,
            position / control.UIScale,
            position);

        await Client.DoGuiEvent(control, args);
        await RunTicksSync(1);
    }

    protected async Task PressKey(Keyboard.Key key, bool down)
    {
        await Client.WaitPost(() =>
        {
            var args = new KeyEventArgs(key, false, false, false, false, false, 0);
            if (down)
                _input.KeyDown(args);
            else
                _input.KeyUp(args);
        });
        await RunTicksSync(5);
    }
}
