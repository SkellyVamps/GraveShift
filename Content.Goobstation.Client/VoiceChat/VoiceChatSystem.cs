using System.Diagnostics.CodeAnalysis; // GraveShift
using System.Numerics;
using Content.Goobstation.Client._GraveShift.VoiceChat; // GraveShift
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Shared._GraveShift.VoiceChat; // GraveShift
using Content.Goobstation.Shared.VoiceChat;
using Content.Shared.Construction;
using Content.Shared.Doors.Components;
using Content.Shared.GameTicking;
using Content.Shared.Input;
using Content.Shared.Physics;
using Content.Shared.Verbs;
using Robust.Client.Audio;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player; // GraveShift
using Robust.Shared.Configuration;
using Robust.Shared.Input.Binding;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Goobstation.Client.VoiceChat;

public readonly record struct VoiceSpeakerInfo(string Name, string? Channel); // GraveShift - Channel can be a voice-only one

public sealed partial class VoiceSelfState
{
    public ushort Speaker;
    public VoiceSelfFlags Flags;
    public VoiceLevels Levels;
    public VoiceLevels Target;
    public float Activity;
    public TimeSpan LastReceived;

    /// <summary>
    /// GraveShift: when there was last something other than silence, null if never. <see cref="Target"/> can come and go
    /// between two frames.
    /// </summary>
    public TimeSpan? LastHeard;
}

public sealed partial class VoiceChatSystem : EntitySystem
{
    [Dependency] private VoiceChatManager _manager = default!;
    [Dependency] private IAudioManager _audioManager = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!; // GraveShift
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private VoiceRadioDeviceSystem _devices = default!; // GraveShift

    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(10);
    private static readonly float[] VolumeLevels = { 0.25f, 0.5f, 1f, 1.5f, 2f };
    private static readonly SpriteSpecifier VoiceIcon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/settings.svg.192dpi.png"));
    private static readonly SpriteSpecifier MuteIcon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/close.svg.192dpi.png"));

    private static readonly Color TelephoneColor = Color.FromHex("#9FED58");
    private static readonly Color HolopadColor = Color.FromHex("#5CE1E6");
    private static readonly Color CameraColor = Color.FromHex("#7FB2FF");
    private static readonly Color BroadcastColor = Color.FromHex("#FFC844");
    private static readonly Color RadioColor = Color.FromHex("#2CDB2C");
    private static readonly Color BlockedColor = Color.FromHex("#E04545");
    private static readonly Color GodColor = Color.FromHex("#FFE9A8");
    private static readonly TimeSpan SelfTimeout = TimeSpan.FromMilliseconds(150);

    private const float ObstructionVisibility = 0.5f;
    private const float ObstructionGain = 0.3f;
    private const float AirlockWeight = 0.8f;
    private const float WallWeight = 1f;
    private const float WindowWeight = 0.25f;
    // GraveShift - the server's muffling runs from 0 to 1; ours adds up obstacle weights, where a door is 0.8
    private const float AcousticMuffleWeight = 1.15f;
    private static readonly TimeSpan ObstructionInterval = TimeSpan.FromMilliseconds(100);
    private const float SelfActivityRelease = 0.3f;

    private readonly Dictionary<ushort, VoicePlaybackStream> _streams = new();
    private readonly List<ushort> _removeQueue = new();
    private readonly Dictionary<EntityUid, ushort> _knownSpeakers = new();
    private readonly Dictionary<ushort, VoiceSpeakerInfo> _speakerInfo = new();
    private readonly Dictionary<ushort, string> _realNames = new(); // GraveShift - only filled for active admins
    private readonly HashSet<ushort> _muted = new();
    private readonly Dictionary<ushort, float> _speakerVolume = new();
    private readonly HashSet<EntityUid> _obstructions = new();

    private float _range;
    private float _volume;
    private float _radioVolume;
    // GraveShift start
    private VoiceEar _primaryEar;
    private VoiceEar _secondaryEar;
    private float _primaryVolume;
    private float _secondaryVolume;
    // GraveShift end

    public IReadOnlyDictionary<ushort, VoicePlaybackStream> Streams => _streams;

    public VoiceSelfState Self { get; } = new();

    public override void Initialize()
    {
        base.Initialize();

        UpdatesOutsidePrediction = true;

        _manager.FrameReceived += OnFrameReceived;
        _manager.SpeakerInfoReceived += OnSpeakerInfoReceived;
        _manager.SpeakerRealReceived += OnSpeakerRealReceived; // GraveShift
        _manager.SelfReceived += OnSelfReceived;
        _manager.DeafenedChanged += OnDeafenedChanged;

        Subs.CVar(_cfg, GoobCVars.VoiceChatRange, value => _range = value, true);
        Subs.CVar(_cfg, GoobCVars.VoiceChatVolume, value => _volume = Math.Clamp(value, 0f, 2f), true);
        Subs.CVar(_cfg, GoobCVars.VoiceChatRadioVolume, value => _radioVolume = Math.Clamp(value, 0f, 2f), true);
        // GraveShift start
        Subs.CVar(_cfg, GoobCVars.VoiceChatPrimaryEar, value => _primaryEar = VoiceChannels.ToEar(value), true);
        Subs.CVar(_cfg, GoobCVars.VoiceChatSecondaryEar, value => _secondaryEar = VoiceChannels.ToEar(value), true);
        Subs.CVar(_cfg, GoobCVars.VoiceChatPrimaryVolume, value => _primaryVolume = Math.Clamp(value, 0f, 2f), true);
        Subs.CVar(_cfg, GoobCVars.VoiceChatSecondaryVolume, value => _secondaryVolume = Math.Clamp(value, 0f, 2f), true);
        // GraveShift end
        Subs.CVar(_cfg, GoobCVars.VoiceChatEnabled, enabled =>
        {
            if (!enabled)
                ClearStreams();
        });

        SubscribeNetworkEvent<RoundRestartCleanupEvent>(_ => OnRoundRestart());
        SubscribeLocalEvent<GetVerbsEvent<Verb>>(OnGetVerbs);

        _overlays.AddOverlay(new VoiceSpeakingOverlay(EntityManager, this));
        _overlays.AddOverlay(new VoiceRangeCircleOverlay(this)); // GraveShift

        _input.SetInputCommand(ContentKeyFunctions.VoicePushToTalk,
            InputCmdHandler.FromDelegate(
                _ => HoldLocalKey(true), // GraveShift
                _ => HoldLocalKey(false))); // GraveShift
        _input.SetInputCommand(ContentKeyFunctions.VoicePushToTalkRadio,
            InputCmdHandler.FromDelegate(
                _ => _manager.SendPushToTalk(true, true),
                _ => _manager.SendPushToTalk(false, true)));
        // GraveShift start
        _input.SetInputCommand(ContentKeyFunctions.VoicePushToTalkRadio2,
            InputCmdHandler.FromDelegate(
                _ => _manager.SendPushToTalk(true, true, true),
                _ => _manager.SendPushToTalk(false, true, true)));
        // GraveShift end
        _input.SetInputCommand(ContentKeyFunctions.VoiceCycleMode, // GraveShift
            InputCmdHandler.FromDelegate(_ => _manager.CycleTalkMode()));
    }

    // GraveShift - a radio in the hand hears what is said around it, so it needs no key of its own
    private void HoldLocalKey(bool held)
    {
        _manager.SendPushToTalk(held, false);
        _devices.HoldLocalKey(held);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _manager.FrameReceived -= OnFrameReceived;
        _manager.SpeakerInfoReceived -= OnSpeakerInfoReceived;
        _manager.SpeakerRealReceived -= OnSpeakerRealReceived; // GraveShift
        _manager.SelfReceived -= OnSelfReceived;
        _manager.DeafenedChanged -= OnDeafenedChanged;
        _overlays.RemoveOverlay<VoiceSpeakingOverlay>();
        _overlays.RemoveOverlay<VoiceRangeCircleOverlay>(); // GraveShift
        _input.SetInputCommand(ContentKeyFunctions.VoicePushToTalk, null);
        _input.SetInputCommand(ContentKeyFunctions.VoicePushToTalkRadio, null);
        _input.SetInputCommand(ContentKeyFunctions.VoicePushToTalkRadio2, null); // GraveShift
        _input.SetInputCommand(ContentKeyFunctions.VoiceCycleMode, null); // GraveShift
        ClearStreams();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var now = _timing.RealTime;
        UpdateSelf(now, frameTime);

        if (_streams.Count == 0)
            return;

        var listener = _audio.GetListenerCoordinates();

        foreach (var (id, stream) in _streams)
        {
            stream.Update(now, GetParams(stream, listener));
            stream.UpdateLevels(frameTime);
            stream.UpdateContributorLevels(now, frameTime);

            if (stream.IsIdle && now - stream.LastActivity > IdleTimeout)
                _removeQueue.Add(id);
        }

        foreach (var id in _removeQueue)
        {
            if (_streams.Remove(id, out var stream))
                stream.Dispose();
        }

        _removeQueue.Clear();
    }

    public bool IsSelf(ushort speaker)
    {
        return Self.Speaker != 0 && Self.Speaker == speaker;
    }

    public Color GetSelfColor()
    {
        if ((Self.Flags & VoiceSelfFlags.God) != 0)
            return GodColor;

        if ((Self.Flags & VoiceSelfFlags.Blocked) != 0)
            return BlockedColor;

        if ((Self.Flags & VoiceSelfFlags.Broadcast) != 0)
            return BroadcastColor;

        if ((Self.Flags & VoiceSelfFlags.Radio) != 0)
            return TryGetRadioChannel(Self.Speaker, out var channel) ? channel.Color : RadioColor;

        if ((Self.Flags & (VoiceSelfFlags.Shout | VoiceSelfFlags.Megaphone)) != 0)
            return VoiceTalkModes.ShoutColor; // GraveShift

        if ((Self.Flags & VoiceSelfFlags.Whisper) != 0)
            return VoiceTalkModes.WhisperColor; // GraveShift

        return VoiceTalkModes.TalkColor; // GraveShift
    }

    public string? GetSelfLabel()
    {
        if ((Self.Flags & VoiceSelfFlags.God) != 0)
            return Loc.GetString("voice-self-god");

        if ((Self.Flags & VoiceSelfFlags.Blocked) != 0)
            return Loc.GetString("voice-self-blocked");

        if ((Self.Flags & VoiceSelfFlags.Broadcast) != 0)
            return Loc.GetString("voice-route-broadcast");

        if ((Self.Flags & VoiceSelfFlags.Radio) != 0)
        {
            // GraveShift - both of them with both keys held
            return _speakerInfo.TryGetValue(Self.Speaker, out var info) &&
                   VoiceChannels.TryGetNames(_prototype, info.Channel, out var names)
                ? names
                : Loc.GetString("voice-route-radio");
        }

        if ((Self.Flags & VoiceSelfFlags.Megaphone) != 0)
            return Loc.GetString("voice-loudness-megaphone");

        if ((Self.Flags & VoiceSelfFlags.Shout) != 0)
            return Loc.GetString("voice-loudness-shout");

        if ((Self.Flags & VoiceSelfFlags.Whisper) != 0)
            return Loc.GetString("voice-loudness-whisper");

        return null;
    }

    public bool TryGetSpeakerInfo(ushort speaker, out VoiceSpeakerInfo info)
    {
        return _speakerInfo.TryGetValue(speaker, out info);
    }

    /// <summary>
    /// GraveShift: who really speaks under this id. The server tells only active admins, and only if the shown name is
    /// another one.
    /// </summary>
    public bool TryGetRealName(ushort speaker, [NotNullWhen(true)] out string? name)
    {
        return _realNames.TryGetValue(speaker, out name);
    }

    public Color GetRouteColor(VoicePlaybackStream stream)
    {
        return stream.Route switch
        {
            VoiceRoute.Radio or VoiceRoute.RadioSpeaker => TryGetRadioChannel(stream.Speaker, out var channel) ? channel.Color : RadioColor,
            VoiceRoute.Telephone or VoiceRoute.Call => TelephoneColor, // GraveShift - call
            VoiceRoute.Holopad => HolopadColor,
            VoiceRoute.Camera => CameraColor,
            VoiceRoute.Broadcast => BroadcastColor,
            VoiceRoute.God => GodColor,
            _ => GetLoudness(stream) switch
            {
                > 0 => VoiceTalkModes.ShoutColor, // GraveShift
                < 0 => VoiceTalkModes.WhisperColor, // GraveShift
                _ => VoiceTalkModes.TalkColor, // GraveShift
            },
        };
    }

    public string? GetRouteLabel(VoicePlaybackStream stream)
    {
        return stream.Route switch
        {
            VoiceRoute.Radio or VoiceRoute.RadioSpeaker => TryGetRadioChannel(stream.Speaker, out var channel)
                ? channel.Name // GraveShift
                : Loc.GetString("voice-route-radio"),
            VoiceRoute.Telephone => Loc.GetString("voice-route-telephone"),
            VoiceRoute.Call => Loc.GetString("voice-route-call"), // GraveShift
            VoiceRoute.Holopad => Loc.GetString("voice-route-holopad"),
            VoiceRoute.Camera => Loc.GetString("voice-route-camera"),
            VoiceRoute.Broadcast => Loc.GetString("voice-route-broadcast"),
            VoiceRoute.God => Loc.GetString("voice-route-god"),
            _ => GetLoudness(stream) switch
            {
                > 0 => Loc.GetString("voice-loudness-shout"),
                < 0 => Loc.GetString("voice-loudness-whisper"),
                _ => null,
            },
        };
    }

    private int GetLoudness(VoicePlaybackStream stream)
    {
        if (stream.Range > _range + 0.01f)
            return 1;

        return stream.Range < _range - 0.01f ? -1 : 0;
    }

    private bool TryGetRadioChannel(ushort speaker, out VoiceChannelInfo channel) // GraveShift - or a voice-only one
    {
        channel = default;
        return _speakerInfo.TryGetValue(speaker, out var info) &&
               VoiceChannels.TryGetInfo(_prototype, VoiceChannels.GetFirst(info.Channel), out channel);
    }

    // GraveShift start: the primary and secondary channel
    /// <summary>
    /// The ear a stream is heard in. Only voice over one of the player's own two channels can be in one ear.
    /// </summary>
    public VoiceEar GetEar(VoicePlaybackStream stream)
    {
        if (TryComp<VoiceTuningComponent>(_player.LocalEntity, out var tuning) && !tuning.HasEars)
            return VoiceEar.Both;

        return GetSlot(stream) switch
        {
            VoiceRadioSlot.Primary => _primaryEar,
            VoiceRadioSlot.Secondary => _secondaryEar,
            _ => VoiceEar.Both,
        };
    }

    private VoiceRadioSlot? GetSlot(VoicePlaybackStream stream)
    {
        if (stream.Route != VoiceRoute.Radio ||
            !_speakerInfo.TryGetValue(stream.Speaker, out var info) ||
            info.Channel is not { } channel ||
            !TryComp<VoiceTuningComponent>(_player.LocalEntity, out var tuning))
        {
            return null;
        }

        return tuning.GetSlot(channel, _primaryEar == VoiceEar.Off);
    }
    // GraveShift end

    private void OnDeafenedChanged(bool deafened)
    {
        if (deafened)
            ClearStreams();
    }

    private void OnRoundRestart()
    {
        ClearStreams();
        _knownSpeakers.Clear();
        _manager.ResetTalkMode(); // GraveShift
    }

    private void OnGetVerbs(GetVerbsEvent<Verb> args)
    {
        if (args.User == args.Target ||
            !_cfg.GetCVar(GoobCVars.VoiceChatEnabled) ||
            !_knownSpeakers.TryGetValue(args.Target, out var speaker))
        {
            return;
        }

        var category = new VerbCategory("voice-verb-category", "/Textures/Interface/VerbIcons/settings.svg.192dpi.png");
        var muted = _muted.Contains(speaker);

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString(muted ? "voice-verb-unmute" : "voice-verb-mute"),
            Icon = muted ? VoiceIcon : MuteIcon,
            Category = category,
            Priority = 10,
            ClientExclusive = true,
            Act = () => SetMuted(speaker, !muted),
        });

        var current = _speakerVolume.GetValueOrDefault(speaker, 1f);
        for (var i = 0; i < VolumeLevels.Length; i++)
        {
            var level = VolumeLevels[i];
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("voice-verb-volume", ("percent", (int) MathF.Round(level * 100f))),
                Category = category,
                Priority = -i,
                Disabled = MathHelper.CloseTo(level, current),
                ClientExclusive = true,
                Act = () => SetSpeakerVolume(speaker, level),
            });
        }
    }

    private void SetMuted(ushort speaker, bool muted)
    {
        if (!muted)
        {
            _muted.Remove(speaker);
            _manager.SetMutedSpeakers(_muted);
            return;
        }

        _muted.Add(speaker);
        _manager.SetMutedSpeakers(_muted);
        if (_streams.Remove(speaker, out var stream))
            stream.Dispose();
    }

    private void SetSpeakerVolume(ushort speaker, float volume)
    {
        if (MathHelper.CloseTo(volume, 1f))
            _speakerVolume.Remove(speaker);
        else
            _speakerVolume[speaker] = volume;
    }

    private void OnSelfReceived(MsgVoiceSelf message)
    {
        Self.Speaker = message.Speaker;
        Self.Flags = message.Flags;
        Self.Target = message.Levels;
        Self.LastReceived = _timing.RealTime;
        // GraveShift
        if (message.Levels.Overall > 0f)
            Self.LastHeard = Self.LastReceived;
    }

    private void UpdateSelf(TimeSpan now, float frameTime)
    {
        var active = Self.LastReceived != TimeSpan.Zero && now - Self.LastReceived < SelfTimeout;
        if (!active)
            Self.Target = default;

        VoiceLevelSmoothing.Apply(ref Self.Levels, Self.Target, frameTime);
        Self.Activity = active
            ? 1f
            : MathF.Max(0f, Self.Activity - frameTime / SelfActivityRelease);
    }

    private void OnSpeakerInfoReceived(MsgVoiceSpeakerInfo message)
    {
        var channel = string.IsNullOrEmpty(message.Channel) ? null : message.Channel; // GraveShift
        _speakerInfo[message.Speaker] = new VoiceSpeakerInfo(message.Name, channel);
    }

    // GraveShift
    private void OnSpeakerRealReceived(MsgVoiceSpeakerReal message)
    {
        if (message.Name.Length > 0)
            _realNames[message.Speaker] = message.Name;
        else if (message.Speaker == MsgVoiceSpeakerReal.Everyone)
            ForgetRealNames();
        else
            _realNames.Remove(message.Speaker);
    }

    // GraveShift
    public void ForgetRealNames()
    {
        _realNames.Clear();
    }

    private void OnFrameReceived(MsgVoiceFrame message)
    {
        if (_manager.Deafened)
            return;

        if (_muted.Contains(message.Speaker))
            return;

        if (!_streams.TryGetValue(message.Speaker, out var stream))
        {
            stream = new VoicePlaybackStream(_audioManager);
            _streams[message.Speaker] = stream;
        }

        var pcm = new short[VoiceCodec.FrameSamples];
        if (!stream.Decoder.Decode(message.Payload, message.Format, pcm))
            return;

        stream.UpdateContributors(message.Contributors, _timing.RealTime);

        if (message.Route is VoiceRoute.Direct or VoiceRoute.Camera && TryGetEntity(message.Source, out var source))
            _knownSpeakers[source.Value] = message.Speaker;

        stream.Speaker = message.Speaker;
        stream.Source = message.Source;
        stream.Route = message.Route;
        stream.Global = message.Global;
        stream.Range = message.Range > 0f ? message.Range : _range;
        stream.FallbackPosition = message.FallbackPosition; // GraveShift
        stream.Acoustic = message.Acoustic; // GraveShift
        stream.SpeakerVolume = message.Volume; // GraveShift
        stream.AddFrame(message.Sequence, message.Flags, pcm, _timing.RealTime);
    }

    private VoicePlaybackParams GetParams(VoicePlaybackStream stream, MapCoordinates listener)
    {
        var referenceDistance = _audio.GetAudioDistance(1f);
        var maxDistance = _audio.GetAudioDistance(stream.Range);
        var volume = _volume * _speakerVolume.GetValueOrDefault(stream.Speaker, 1f);
        if (stream.Route is VoiceRoute.Radio or VoiceRoute.RadioSpeaker)
            volume *= _radioVolume;

        // GraveShift start
        volume *= GetSlot(stream) switch
        {
            VoiceRadioSlot.Primary => _primaryVolume,
            VoiceRadioSlot.Secondary => _secondaryVolume,
            _ => 1f,
        };

        var ear = GetEar(stream);
        if (ear == VoiceEar.Off)
            volume = 0f;
        // GraveShift end

        volume = Math.Clamp(volume, 0f, 4f);
        var gain = MathF.Min(volume, 1f);
        var boost = MathF.Max(volume, 1f);

        // GraveShift start: when the server judged walls and air, apply that and do not judge them again here
        var acousticGain = (stream.Acoustic?.GainFactor ?? 1f) * stream.SpeakerVolume;
        var acousticMuffle = (stream.Acoustic?.MuffleFactor ?? 0f) * AcousticMuffleWeight;
        gain *= acousticGain;
        stream.Muffle = acousticMuffle;
        // GraveShift end
        if (stream.Global)
            return new VoicePlaybackParams(Vector2.Zero, gain, 0f, referenceDistance, maxDistance, boost, true, 1f, ear); // GraveShift - ear

        // GraveShift start: a shout can carry further than entities are sent to us, so use the frame's position then.
        EntityUid? source = null;
        var coordinates = MapCoordinates.Nullspace;
        if (TryGetEntity(stream.Source, out var uid) && !TerminatingOrDeleted(uid.Value))
        {
            source = uid;
            coordinates = _transform.GetMapCoordinates(uid.Value);
        }

        if (coordinates.MapId == MapId.Nullspace && stream.FallbackPosition is { } fallback)
            coordinates = new MapCoordinates(fallback, listener.MapId);
        // GraveShift end

        if (coordinates.MapId != listener.MapId)
            return new VoicePlaybackParams(listener.Position, 0f, 0f, referenceDistance, maxDistance, boost, false, 0f);

        var delta = coordinates.Position - listener.Position;
        var distance = delta.Length();
        var audioDistance = _audio.GetAudioDistance(distance);
        if (audioDistance > maxDistance)
            return new VoicePlaybackParams(coordinates.Position, 0f, 0f, referenceDistance, maxDistance, boost, false, 0f);

        // GraveShift start
        var obstruction = stream.Acoustic != null
            ? 0f
            : GetObstruction(stream, listener, delta, distance, source); // the source may be unknown
        stream.Muffle = stream.Acoustic != null ? acousticMuffle : obstruction;

        var audibility = GetAudibility(audioDistance, referenceDistance, maxDistance, stream.Muffle) * acousticGain;
        // GraveShift end
        var obstructedGain = gain * MathF.Exp(-obstruction * ObstructionGain);
        return new VoicePlaybackParams(coordinates.Position, obstructedGain, 0f, referenceDistance, maxDistance, boost, false, audibility);
    }

    private float GetObstruction(VoicePlaybackStream stream, MapCoordinates listener, Vector2 delta, float distance, EntityUid? source) // GraveShift: nullable
    {
        var now = _timing.RealTime;
        if (now < stream.NextObstructionCheck)
            return stream.Obstruction;

        stream.NextObstructionCheck = now + ObstructionInterval;
        if (distance < 0.1f)
            return stream.Obstruction = 0f;

        var ray = new CollisionRay(listener.Position, delta / distance, (int) CollisionGroup.HighImpassable);
        var total = 0f;
        _obstructions.Clear();
        foreach (var hit in _physics.IntersectRay(listener.MapId, ray, distance, source, false))
        {
            if (_obstructions.Add(hit.HitEntity))
                total += GetObstructionWeight(hit.HitEntity);
        }

        return stream.Obstruction = total;
    }

    private float GetObstructionWeight(EntityUid uid)
    {
        if (HasComp<SharedCanBuildWindowOnTopComponent>(uid))
            return 0f;

        if (HasComp<DoorComponent>(uid))
            return AirlockWeight;

        return TryComp<OccluderComponent>(uid, out var occluder) && occluder.Enabled ? WallWeight : WindowWeight;
    }

    private static float GetAudibility(float distance, float referenceDistance, float maxDistance, float obstruction)
    {
        var attenuation = maxDistance > referenceDistance
            ? 1f - (Math.Clamp(distance, referenceDistance, maxDistance) - referenceDistance) / (maxDistance - referenceDistance)
            : 1f;

        return attenuation * MathF.Exp(-obstruction * ObstructionVisibility);
    }

    private void ClearStreams()
    {
        foreach (var stream in _streams.Values)
        {
            stream.Dispose();
        }

        _streams.Clear();
    }
}
