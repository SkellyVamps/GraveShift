using System.Linq; // GraveShift
using System.Numerics;
using Content.Goobstation.Common._GraveShift.VoiceChat; // GraveShift
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Server._GraveShift.NanoChat; // GraveShift
using Content.Goobstation.Server._GraveShift.VoiceChat; // GraveShift
using Content.Goobstation.Server._GraveShift.VoiceChat.Acoustics; // GraveShift
using Content.Goobstation.Shared._GraveShift.NanoChat; // GraveShift
using Content.Goobstation.Shared._GraveShift.VoiceChat; // GraveShift
using Content.Goobstation.Shared.Loudspeaker.Components;
using Content.Goobstation.Shared.VoiceChat;
using Content.Server.Atmos.Components;
using Content.Server.GameTicking;
using Content.Server.Power.EntitySystems;
using Content.Server.Telephone;
using Content.Shared.ActionBlocker;
using Content.Shared.Chat;
using Content.Shared.Clothing.Components;
using Content.Shared.Ghost;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Holopad;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Speech;
using Content.Shared.Speech.Components;
using Content.Shared.Speech.Muting;
using Content.Shared.StationAi;
using Content.Shared.SurveillanceCamera.Components;
using Content.Shared.Tag;
using Content.Shared.Telephone;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Content.Shared.Ghost.Components;

namespace Content.Goobstation.Server.VoiceChat;

// GraveShift - one listener in GetAudience. Range is 0 where the frame carries none (headset radio, broadcast).
// Acoustic is null when nothing was judged: headset radio, broadcast, or acoustics switched off. Volume is that of a
// radio's speaker.
public readonly record struct VoiceAudienceEntry(NetUserId Listener, VoiceRoute Route, float Range, VoiceAcoustic? Acoustic = null, float Volume = 1f);

public sealed partial class VoiceChatSystem : EntitySystem
{
    [Dependency] private VoiceChatManager _voice = default!;
    [Dependency] private VoiceAudibilitySystem _acoustics = default!; // GraveShift
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IServerNetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private TelephoneSystem _telephone = default!;
    [Dependency] private VoiceBroadcastSystem _broadcast = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private VoiceRadioSystem _radioVoice = default!;
    [Dependency] private ServerGameTicker _gameTicker = default!;
    [Dependency] private VoiceLogSystem _voiceLog = default!;
    [Dependency] private NanoChatCallSystem _calls = default!; // GraveShift
    [Dependency] private VoiceDisguiseSystem _disguise = default!; // GraveShift
    [Dependency] private CharacterVoiceSystem _characterVoice = default!; // GraveShift
    [Dependency] private VoiceRadioDeviceSystem _devices = default!; // GraveShift
    [Dependency] private VoiceGhostSystem _ghosts = default!; // GraveShift
    [Dependency] private Content.Shared.StatusEffectNew.StatusEffectsSystem _statusEffects = default!;

    /// <summary>
    /// GraveShift - a voice fades towards the end of its range. The other person in a call hears the speaker in person
    /// only within this share of the range, and through the call beyond it.
    /// </summary>
    private const float CallInPersonShare = 0.5f;

    private static readonly TimeSpan TransmissionGap = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan PermissionRecheck = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan RefusalDisplay = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan StateRefreshInterval = TimeSpan.FromMilliseconds(500);
    private const float ListenerMargin = 0.5f; // GraveShift - was 2, which sent whispers to clients well out of earshot
    private const float WhisperRange = 3f;
    // GraveShift - when thin air would cut in-person voice below this share of its volume (under about 40 kPa with
    // both people in the same air), someone on the channel gets the radio copy instead
    private const float ClearPressure = 0.25f;
    private static readonly ProtoId<TagPrototype> MuzzleTag = "Muzzle";

    private readonly Dictionary<NetUserId, Speaker> _speakers = new();
    private readonly HashSet<NetUserId> _adminMuted = new();
    private readonly Dictionary<NetUserId, Route> _routes = new();
    private readonly List<Relay> _relays = new();
    private readonly HashSet<ICommonSession> _broadcastRecipients = new();
    private readonly List<EntityUid> _radioReceivers = new();
    private readonly List<VoiceTransmissionSource> _transmissions = new(); // GraveShift
    private readonly List<RadioChannelPrototype> _deviceChannels = new(); // GraveShift
    // GraveShift start - one mix for each frequency of a channel
    private readonly Dictionary<(string Channel, int Frequency), VoiceRadioMixer> _mixers = new();
    private readonly List<(string Channel, int Frequency)> _idleMixers = new();
    private readonly List<PickedUp> _microphones = new();
    // GraveShift end
    private readonly HashSet<ushort> _speakerIds = new();
    private readonly HashSet<Entity<StationAiVisionComponent>> _cameras = new();
    private readonly List<ICommonSession> _lobbySessions = new();
    private readonly List<INetChannel> _lobbyChannels = new();
    private bool _lobbyCollected;

    private EntityQuery<GhostComponent> _ghostQuery;
    private EntityQuery<VoiceTuningComponent> _tuningQuery; // GraveShift
    private EntityQuery<EyeComponent> _eyeQuery;
    private EntityQuery<SpeechComponent> _speechQuery;
    private EntityQuery<StationAiHeldComponent> _aiHeldQuery;
    private EntityQuery<SurveillanceCameraComponent> _cameraQuery;
    private EntityQuery<HolopadComponent> _holopadQuery;
    private ICommonSession[]? _sessions;
    private float _range;
    private bool _lobby;
    private bool _dynamicRange;
    private float _shoutRange;
    private float _whisperRange;
    private float _shoutThreshold;
    private float _whisperThreshold;
    private VoiceFormat _format;
    private TimeSpan _nextStateRefresh;

    public override void Initialize()
    {
        base.Initialize();

        _ghostQuery = GetEntityQuery<GhostComponent>();
        _tuningQuery = GetEntityQuery<VoiceTuningComponent>(); // GraveShift
        _eyeQuery = GetEntityQuery<EyeComponent>();
        _speechQuery = GetEntityQuery<SpeechComponent>();
        _aiHeldQuery = GetEntityQuery<StationAiHeldComponent>();
        _cameraQuery = GetEntityQuery<SurveillanceCameraComponent>();
        _holopadQuery = GetEntityQuery<HolopadComponent>();

        Subs.CVar(_cfg, GoobCVars.VoiceChatRange, value => _range = value, true);
        Subs.CVar(_cfg, GoobCVars.VoiceChatLobby, value => _lobby = value, true);
        Subs.CVar(_cfg, GoobCVars.VoiceChatDynamicRange, value => _dynamicRange = value, true);
        Subs.CVar(_cfg, GoobCVars.VoiceChatShoutRange, value => _shoutRange = value, true);
        Subs.CVar(_cfg, GoobCVars.VoiceChatWhisperRange, value => _whisperRange = value, true);
        Subs.CVar(_cfg, GoobCVars.VoiceChatShoutThreshold, value => _shoutThreshold = value, true);
        Subs.CVar(_cfg, GoobCVars.VoiceChatWhisperThreshold, value => _whisperThreshold = value, true);
        Subs.CVar(_cfg, GoobCVars.VoiceChatBitrate, value => _format = VoiceFormats.FromBitrate(value), true);

        _voice.PushToTalkReceived += OnPushToTalk;
        _voice.SecondaryPushToTalkReceived += OnSecondaryPushToTalk; // GraveShift
        _voice.MicMuteReceived += OnMicMute;
        _voice.TalkModeReceived += SetTalkMode; // GraveShift
        InitializeGod();
        InitializeIdentities(); // GraveShift
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _voice.PushToTalkReceived -= OnPushToTalk;
        _voice.SecondaryPushToTalkReceived -= OnSecondaryPushToTalk; // GraveShift
        _voice.MicMuteReceived -= OnMicMute;
        _voice.TalkModeReceived -= SetTalkMode; // GraveShift
        ShutdownGod();
        ShutdownIdentities(); // GraveShift
    }

    private void OnPushToTalk(NetUserId user, bool pressed, bool radio)
    {
        if (_player.TryGetSessionById(user, out var session))
            SetPushToTalk(session, pressed, radio);
    }

    // GraveShift - the key of the secondary channel
    private void OnSecondaryPushToTalk(NetUserId user, bool pressed)
    {
        if (!_player.TryGetSessionById(user, out _))
            return;

        var speaker = GetSpeaker(user);
        if (speaker.PushToTalkSecondary == pressed)
            return;

        speaker.PushToTalkSecondary = pressed;
        SendState(user, false);
    }

    /// <summary>
    /// GraveShift - the player starts talking into a handheld radio or intercom, or with null lets go of it.
    /// </summary>
    public void HoldDevice(ICommonSession session, EntityUid? device)
    {
        var speaker = GetSpeaker(session.UserId);
        _acoustics.ResetPositions();
        if (device is { } uid && !(session.AttachedEntity is { } body && _devices.TryGetHeldChannels(body, uid, _deviceChannels)))
            device = null;

        if (speaker.HeldDevice == device)
            return;

        speaker.HeldDevice = device;
        SendState(session.UserId, false);
    }

    // GraveShift - a radio that was dropped, or an intercom that was closed, is let go of even if the client never says so
    private void ReleaseLostDevice(Speaker speaker)
    {
        if (speaker.HeldDevice is not { } device)
            return;

        if (!_player.TryGetSessionById(speaker.User, out var session) ||
            session.AttachedEntity is not { } uid ||
            !_devices.TryGetHeldChannels(uid, device, _deviceChannels))
        {
            speaker.HeldDevice = null;
        }
    }

    private void OnMicMute(NetUserId user, bool muted)
    {
        var speaker = GetSpeaker(user);
        if (speaker.SelfMuted == muted)
            return;

        speaker.SelfMuted = muted;
        SendState(user, false);
    }

    // GraveShift - talking modes. The choice is kept per user; the client resets it on joining and at round start.
    public void SetTalkMode(NetUserId user, VoiceTalkMode mode)
    {
        // Talk is the default, so there is nothing to remember for a player who has never spoken or switched.
        if (mode == VoiceTalkMode.Talk && !_speakers.ContainsKey(user))
            return;

        GetSpeaker(user).TalkMode = mode;
    }

    public VoiceTalkMode GetTalkMode(NetUserId user)
    {
        return _speakers.TryGetValue(user, out var speaker) ? speaker.TalkMode : VoiceTalkMode.Talk;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.RealTime;
        _routes.Clear();
        _acoustics.ResetPositions(); // GraveShift
        _sessions = null;
        _lobbyCollected = false;

        while (_voice.TryDequeueEvent(out var ev))
        {
            switch (ev)
            {
                case VoiceWebFrame frame:
                    HandleFrame(frame, now);
                    break;
                case VoiceWebConnectionChanged changed:
                    _voice.SendStatus(changed.User);
                    SendState(changed.User, true);
                    UpdateEffect(changed.User, true); // GraveShift - a web server that was restarted knows no effects
                    break;
            }
        }

        ProcessMixers(now);
        UpdateGod(now);

        if (now < _nextStateRefresh)
            return;

        _nextStateRefresh = now + StateRefreshInterval;
        foreach (var (user, speaker) in _speakers) // GraveShift - speaker
        {
            ReleaseLostDevice(speaker); // GraveShift
            SendState(user, false);
            UpdateEffect(user);
        }
    }

    public bool ToggleAdminMute(NetUserId user)
    {
        var muted = _adminMuted.Add(user);
        if (!muted)
            _adminMuted.Remove(user);

        SendState(user, false);
        return muted;
    }

    public void HandleFrame(VoiceWebFrame frame, TimeSpan now) // GraveShift - public so tests can feed frames
    {
        if (!_player.TryGetSessionById(frame.User, out var session) ||
            session.Status != SessionStatus.InGame)
        {
            return;
        }

        if (_speakers.TryGetValue(frame.User, out var existing) && existing.SelfMuted)
            return;

        // GraveShift - nobody else hears someone who listens to their character's voice
        if (_characterVoice.IsPreviewing(session))
        {
            HandlePreviewFrame(session, frame, now);
            return;
        }

        // GraveShift - said while they listened to themselves, and only handled now: neither for others nor for the recordings
        if (frame.Applied.Preview || (frame.Flags & VoiceCodec.FlagPreview) != 0)
            return;

        if (TryHandleGodFrame(session, frame, now))
            return;

        if (IsInLobby(session))
        {
            HandleLobbyFrame(session, frame, now);
            return;
        }

        if (session.AttachedEntity is not { } uid)
            return;

        var speaker = GetSpeaker(frame.User);
        var levels = speaker.Measure(frame.Payload, out var db);

        if (_adminMuted.Contains(frame.User))
        {
            SendSelf(session, speaker, levels, VoiceSelfFlags.Blocked);
            _voiceLog.Record(session, frame, VoiceLogFlags.Blocked, Name(uid), string.Empty);
            return;
        }

        var newTransmission = now - speaker.LastAttempt > TransmissionGap;
        speaker.LastAttempt = now;

        if (!CanTransmit(speaker, uid, now, newTransmission))
        {
            SendSelf(session, speaker, levels, VoiceSelfFlags.Blocked);
            _voiceLog.Record(session, frame, VoiceLogFlags.Blocked, Name(uid), string.Empty);
            return;
        }

        if (newTransmission)
        {
            speaker.ForgetInfo(); // GraveShift
            speaker.Loudness.Reset();
        }

        // GraveShift - nobody else hears someone who listens to their own disguised voice
        if (_disguise.IsTesting(uid))
        {
            HandleTestFrame(session, uid, speaker, frame, levels);
            return;
        }

        // GraveShift - the player's chosen mode sets the range; loudness detection only counts on Talk
        var detected = _dynamicRange
            ? ToTalkMode(speaker.Loudness.Update(db, _shoutThreshold, _whisperThreshold))
            : VoiceTalkMode.Talk;
        var megaphone = HasActiveMegaphone(uid);
        var mode = VoiceTalkModes.Resolve(speaker.TalkMode, detected, megaphone);
        var directRange = GetDirectRange(mode);

        if (!_routes.TryGetValue(frame.User, out var route))
        {
            // GraveShift start - the shown name and the voice are settled together, before the listeners: they mute
            // the person they know, not the one behind the name
            ResolveIdentity(speaker, uid);
            // GraveShift end
            route = BuildRoute(session, uid, speaker, directRange);
            _routes[frame.User] = route;
            SendSpeakerInfo(speaker, route, session.Channel); // GraveShift

            foreach (var telephone in route.Telephones)
            {
                _telephone.KeepCallAlive(telephone);
            }
        }

        var selfFlags = VoiceSelfFlags.None;
        if (route.Radio.Count > 0)
            selfFlags |= VoiceSelfFlags.Radio;
        if (route.Broadcasting)
            selfFlags |= VoiceSelfFlags.Broadcast;
        if (megaphone)
            selfFlags |= VoiceSelfFlags.Megaphone;
        else if (mode == VoiceTalkMode.Shout) // GraveShift
            selfFlags |= VoiceSelfFlags.Shout;
        else if (mode == VoiceTalkMode.Whisper) // GraveShift
            selfFlags |= VoiceSelfFlags.Whisper;

        SendSelf(session, speaker, levels, selfFlags);
        _voiceLog.Record(session, frame, ToLogFlags(selfFlags), Name(uid), GetLogChannel(route), speaker.Shown); // GraveShift

        // GraveShift - just after a switch, frames still come with the voice from before it
        if (!HasRequiredVoice(speaker, frame) || !speaker.Decoded)
            return;

        foreach (var transmission in route.Radio)
        {
            if (transmission.Targets.Count > 0)
                GetMixer(transmission.Channel, transmission.Frequency).Push(speaker.Id, speaker.CopyPcm(), ToLevelByte(levels.Overall), transmission.Targets, now, transmission.Pickup); // GraveShift - frequency, pickup
        }

        if (route.Groups.Count == 0 || speaker.Outgoing(frame.Payload, _format) is not { } payload)
            return;

        var (sequence, flags) = speaker.NextFrame(frame); // GraveShift
        foreach (var group in route.Groups)
        {
            _net.ServerSendToMany(new MsgVoiceFrame
            {
                Source = group.Source,
                Speaker = speaker.Id,
                Sequence = sequence, // GraveShift
                Flags = flags, // GraveShift
                Route = group.Route,
                Format = _format,
                Global = group.Global,
                Range = group.Range,
                FallbackPosition = group.Position, // GraveShift
                Acoustic = group.Acoustic, // GraveShift
                Payload = payload,
            }, group.Channels);
        }
    }

    private void ProcessMixers(TimeSpan now)
    {
        _idleMixers.Clear();
        foreach (var (channel, mixer) in _mixers)
        {
            mixer.Process(now, _format);
            if (mixer.Idle)
                _idleMixers.Add(channel);
        }

        foreach (var channel in _idleMixers)
        {
            _mixers.Remove(channel);
        }
    }

    private VoiceRadioMixer GetMixer(string channel, int frequency) // GraveShift - frequency
    {
        if (!_mixers.TryGetValue((channel, frequency), out var mixer))
        {
            mixer = new VoiceRadioMixer(channel, _net, AllocateTransientId); // GraveShift
            _mixers[(channel, frequency)] = mixer; // GraveShift
        }

        return mixer;
    }

    private static byte ToLevelByte(float level)
    {
        return (byte) Math.Clamp(MathF.Round(level * 255f), 0f, 255f);
    }

    private bool HasActiveMegaphone(EntityUid uid)
    {
        if (!TryComp<LoudspeakerHolderComponent>(uid, out var holder))
            return false;

        foreach (var item in holder.Loudspeakers)
        {
            if (TryComp<LoudspeakerComponent>(item, out var loudspeaker) && loudspeaker.IsActive && loudspeaker.AffectChat)
                return true;
        }

        return false;
    }

    public bool IsInLobby(ICommonSession session) // GraveShift - public
    {
        return session.AttachedEntity == null && !_gameTicker.UserHasJoinedGame(session);
    }

    private void HandleLobbyFrame(ICommonSession session, VoiceWebFrame frame, TimeSpan now)
    {
        var speaker = GetSpeaker(frame.User);
        var levels = speaker.Measure(frame.Payload, out _);

        if (!_lobby || _adminMuted.Contains(frame.User))
        {
            SendSelf(session, speaker, levels, VoiceSelfFlags.Blocked);
            _voiceLog.Record(session, frame, VoiceLogFlags.Lobby | VoiceLogFlags.Blocked, string.Empty, string.Empty);
            return;
        }

        if (now - speaker.LastAttempt > TransmissionGap)
            speaker.ForgetInfo(); // GraveShift

        speaker.Use(speaker.Real.Get(session.Name)); // GraveShift - the account's name is not the character's
        speaker.LastAttempt = now;
        SendSelf(session, speaker, levels, VoiceSelfFlags.None);
        _voiceLog.Record(session, frame, VoiceLogFlags.Lobby, string.Empty, string.Empty);

        // GraveShift - the last frames of a preview, or of a disguise from the round, are not for the lobby
        UpdateEffect(frame.User);
        if (!HasRequiredVoice(speaker, frame))
            return;

        CollectLobby();
        _lobbyChannels.Clear();
        foreach (var listener in _lobbySessions)
        {
            if (listener == session && !_voice.HearsSelf(listener.UserId) ||
                _voice.IsSpeakerMuted(listener.UserId, speaker.Id))
            {
                continue;
            }

            _lobbyChannels.Add(listener.Channel);
        }

        if (_lobbyChannels.Count == 0 || speaker.Outgoing(frame.Payload, _format) is not { } payload)
            return;

        // GraveShift start
        UpdateSpeakerChannel(speaker, string.Empty, session.Channel);
        var (sequence, flags) = speaker.NextFrame(frame);
        // GraveShift end
        foreach (var channel in _lobbyChannels)
        {
            SendSpeakerInfoTo(speaker, channel, session.Channel); // GraveShift
        }

        _net.ServerSendToMany(new MsgVoiceFrame
        {
            Source = NetEntity.Invalid,
            Speaker = speaker.Id,
            Sequence = sequence, // GraveShift
            Flags = flags, // GraveShift
            Route = VoiceRoute.Lobby,
            Format = _format,
            Global = true,
            Range = 0f,
            Payload = payload,
        }, _lobbyChannels);
    }

    private void CollectLobby()
    {
        if (_lobbyCollected)
            return;

        _lobbyCollected = true;
        _lobbySessions.Clear();

        _sessions ??= _player.Sessions;
        foreach (var session in _sessions)
        {
            if (session.Status == SessionStatus.InGame &&
                _voice.Receives(session.UserId) &&
                IsInLobby(session))
            {
                _lobbySessions.Add(session);
            }
        }
    }

    // GraveShift - only the speaker is told the channel. Anyone else may just stand next to them, and it could be the
    // Syndicate's. Radio listeners get it from the mixer. So a new channel is news to the speaker alone.
    private static void UpdateSpeakerChannel(Speaker speaker, string channel, INetChannel self)
    {
        if (channel == speaker.Current.Channel)
            return;

        speaker.Current.Channel = channel;
        speaker.Current.InfoSent.Remove(self);
    }

    private void SendSpeakerInfoTo(Speaker speaker, INetChannel recipient, INetChannel self) // GraveShift
    {
        if (!speaker.Current.InfoSent.Add(recipient))
            return;

        _net.ServerSendMessage(CreateSpeakerInfo(speaker, recipient == self), recipient);
        SendRealName(speaker.Current, recipient);
    }

    private static VoiceLogFlags ToLogFlags(VoiceSelfFlags flags)
    {
        var result = VoiceLogFlags.None;
        if ((flags & VoiceSelfFlags.Radio) != 0)
            result |= VoiceLogFlags.Radio;
        if ((flags & VoiceSelfFlags.Broadcast) != 0)
            result |= VoiceLogFlags.Broadcast;
        if ((flags & VoiceSelfFlags.Megaphone) != 0)
            result |= VoiceLogFlags.Megaphone;
        if ((flags & VoiceSelfFlags.Shout) != 0)
            result |= VoiceLogFlags.Shout;
        if ((flags & VoiceSelfFlags.Whisper) != 0)
            result |= VoiceLogFlags.Whisper;
        return result;
    }

    private void SendSelf(ICommonSession session, Speaker speaker, VoiceLevels levels, VoiceSelfFlags flags)
    {
        _net.ServerSendMessage(new MsgVoiceSelf
        {
            Speaker = speaker.Id,
            Flags = flags,
            Levels = levels,
        }, session.Channel);
    }

    private void SendSpeakerInfo(Speaker speaker, Route route, INetChannel self) // GraveShift
    {
        UpdateSpeakerChannel(speaker, route.RadioChannel ?? string.Empty, self); // GraveShift

        foreach (var group in route.Groups)
        {
            foreach (var recipient in group.Channels)
            {
                SendSpeakerInfoTo(speaker, recipient, self); // GraveShift
            }
        }

        foreach (var transmission in route.Radio)
        {
            foreach (var recipient in transmission.Targets.Keys)
            {
                SendSpeakerInfoTo(speaker, recipient, self); // GraveShift
            }
        }

        SendSpeakerInfoTo(speaker, self, self); // GraveShift
    }

    private static MsgVoiceSpeakerInfo CreateSpeakerInfo(Speaker speaker, bool withChannel) // GraveShift
    {
        return new MsgVoiceSpeakerInfo
        {
            Speaker = speaker.Id,
            Name = speaker.Current.Name, // GraveShift
            Channel = withChannel ? speaker.Current.Channel : string.Empty, // GraveShift
        };
    }

    // GraveShift - talking modes
    private float GetDirectRange(VoiceTalkMode mode)
    {
        return VoiceTalkModes.GetRange(mode, _whisperRange, _range, _shoutRange);
    }

    private static VoiceTalkMode ToTalkMode(VoiceLoudness loudness)
    {
        return loudness switch
        {
            VoiceLoudness.Shout => VoiceTalkMode.Shout,
            VoiceLoudness.Whisper => VoiceTalkMode.Whisper,
            _ => VoiceTalkMode.Talk,
        };
    }

    /// <summary>
    /// GraveShift - for tests: who the next frame from this player would reach, and by which path.
    /// Routing only: it does not check whether the speaker is able to speak, admin muted or in the lobby.
    /// </summary>
    public List<VoiceAudienceEntry> GetAudience(ICommonSession speakerSession)
    {
        var audience = new List<VoiceAudienceEntry>();
        if (speakerSession.AttachedEntity is not { } uid)
            return audience;

        var speaker = GetSpeaker(speakerSession.UserId);
        var detected = _dynamicRange ? ToTalkMode(speaker.Loudness.Mode) : VoiceTalkMode.Talk;
        var mode = VoiceTalkModes.Resolve(speaker.TalkMode, detected, HasActiveMegaphone(uid));

        _sessions = null;
        _acoustics.ResetPositions();
        ResolveIdentity(speaker, uid);
        var route = BuildRoute(speakerSession, uid, speaker, GetDirectRange(mode));

        foreach (var group in route.Groups)
        {
            foreach (var channel in group.Channels)
            {
                audience.Add(new VoiceAudienceEntry(channel.UserId, group.Route, group.Range, group.Acoustic));
            }
        }

        foreach (var transmission in route.Radio)
        {
            foreach (var (channel, target) in transmission.Targets)
            {
                audience.Add(new VoiceAudienceEntry(channel.UserId, target.Route, target.Range, target.Acoustic, target.Volume));
            }
        }

        return audience;
    }

    /// <summary>
    /// GraveShift - for tests: the channels and the call that the voice log would note with the next frame.
    /// </summary>
    public string GetLogChannel(ICommonSession speakerSession)
    {
        if (speakerSession.AttachedEntity is not { } uid)
            return string.Empty;

        _sessions = null;
        _acoustics.ResetPositions();
        return GetLogChannel(BuildRoute(speakerSession, uid, GetSpeaker(speakerSession.UserId), _range));
    }

    // GraveShift - every channel the voice goes out on, whoever's radio sends it
    private static string GetLogChannel(Route route)
    {
        return NanoChatCallLog.Join(VoiceChannels.Join(route.Radio.Select(transmission => transmission.Channel).Distinct()), route.CallPartner);
    }

    private Route BuildRoute(ICommonSession speakerSession, EntityUid speakerUid, Speaker speaker, float directRange)
    {
        var route = new Route();
        var ghostSpeaker = _ghostQuery.HasComp(speakerUid);

        var direct = GetDirectEmitter(speakerUid);
        var directOrigin = MapCoordinates.Nullspace;
        if (direct is { } directUid)
        {
            directOrigin = _transform.GetMapCoordinates(directUid);
            if (directOrigin.MapId == MapId.Nullspace)
                direct = null;
        }

        var broadcastSource = NetEntity.Invalid;

        _relays.Clear();
        _broadcastRecipients.Clear();

        // GraveShift - only what a ghost says on a channel: no phone and no microphone hears it
        if (ghostSpeaker)
            CollectOwnRadio(speakerUid, route, speaker);

        if (!ghostSpeaker)
        {
            CollectRelays(speakerUid, route);

            if (_broadcast.TryGetBroadcastConsole(speakerUid, out var console))
            {
                route.Broadcasting = true;
                broadcastSource = GetNetEntity(console);
                _broadcast.GetRecipients(console, _broadcastRecipients);
            }

            CollectRadio(speakerUid, route, speaker, directRange); // GraveShift - range
        }

        // GraveShift - the other person in a NanoChat call. What is said with a radio key held is for the radio only,
        // like a typed radio message. A channel that is always on does not silence the call.
        EntityUid? callPartner = null;
        if (!ghostSpeaker && !speaker.RadioKeyHeld && _calls.TryGetPartner(speakerUid, out var partner))
        {
            callPartner = partner;
            route.CallPartner = Name(partner);
        }

        // GraveShift - in person only within the mode's distance and never past the talking range, so that someone on
        // the speaker's channel who is further off gets the radio copy instead of losing it to a distant shout
        var nearRange = MathF.Min(directRange, _range);
        // The client may not know a source that is past the talking range, so tell it where that is
        Vector2? fallbackPosition = direct != null && directRange > _range ? directOrigin.Position : null;

        _sessions ??= _player.Sessions;
        foreach (var session in _sessions)
        {
            if (session.Status != SessionStatus.InGame ||
                session.AttachedEntity is not { } listener ||
                !_voice.Receives(session.UserId))
            {
                continue;
            }

            if (session == speakerSession && !_voice.HearsSelf(session.UserId))
                continue;

            var ghostListener = _ghostQuery.HasComp(listener); // GraveShift
            if (_voice.IsSpeakerMuted(session.UserId, speaker.Id)) // GraveShift - ghosts are sorted out below
                continue;

            var primary = GetListenerCoordinates(listener);
            MapCoordinates? secondary = _aiHeldQuery.HasComp(listener) ? _transform.GetMapCoordinates(listener) : null;

            // GraveShift start - walls and air. Ghosts, and hearing yourself, go by distance alone. A station
            // broadcast is heard clearly by all its recipients, so a muffled voice does not take its place.
            var plain = session == speakerSession || ghostListener;
            var ear = new Ear(listener, primary, secondary, plain);

            // The living hear a ghost over the radio or not at all. So do ghosts when an admin ghost goes by another
            // name: a voice from where a named ghost stands would give the real one away.
            if (ghostSpeaker && (!ghostListener || speaker.Shown.ByAdminGhost && session != speakerSession))
            {
                AssignRadio(session, ear, route);
                continue;
            }

            var broadcast = _broadcastRecipients.Contains(session);
            var called = callPartner == listener;
            var inPersonRange = called ? MathF.Min(nearRange, directRange * CallInPersonShare) : nearRange;
            VoiceAcoustic? acoustic;

            if (direct is { } emitter &&
                HearsInPerson(emitter, directOrigin, directRange, inPersonRange, ClearPressure, ear, out var global, out acoustic) &&
                (!broadcast && !called || IsClean(acoustic)))
            {
                route.Add(GetNetEntity(emitter), VoiceRoute.Direct, global, directRange, session.Channel, fallbackPosition, acoustic);
            }
            else if (!called && TryHearRelay(_relays, ear, out var relay, out global, out acoustic) && (!broadcast || IsClean(acoustic)))
            {
                route.Add(GetNetEntity(relay.Emitter), relay.Route, global, relay.Range, session.Channel, acoustic: acoustic);
            }
            else if (broadcast)
            {
                route.Add(broadcastSource, VoiceRoute.Broadcast, true, 0f, session.Channel);
            }
            else if (called)
            {
                route.Add(NetEntity.Invalid, VoiceRoute.Call, true, 0f, session.Channel);
            }
            // Radio comes before the rest of a shout, so nobody gets both and no channel member gets neither
            else if (AssignRadio(session, ear, route))
            {
            }
            else if (direct is { } far &&
                     HearsInPerson(far, directOrigin, directRange, directRange + ListenerMargin, 0f, ear, out global, out acoustic))
            {
                route.Add(GetNetEntity(far), VoiceRoute.Direct, global, directRange, session.Channel, fallbackPosition, acoustic);
            }
            // GraveShift end
        }

        return route;
    }

    private bool AssignRadio(ICommonSession session, Ear ear, Route route) // GraveShift
    {
        var ghost = _ghostQuery.HasComp(ear.Listener);
        foreach (var transmission in route.Radio)
        {
            // Ghosts hear every channel the server lets them, but not those they mute. The living hear what is in their
            // two slots, and for them the mute list is about loudspeakers.
            var muted = _voice.IsRadioChannelMuted(session.UserId, transmission.Radio);
            if (transmission.Recipients.Contains(session) &&
                (ghost ? !muted && HearsAsGhost(session, ear.Listener, transmission.Channel) : IsTuned(session.UserId, ear.Listener, transmission.Channel)))
            {
                transmission.Targets[session.Channel] = new VoiceMixTarget(NetEntity.Invalid, VoiceRoute.Radio, true, 0f);
                return true; // GraveShift
            }

            if (!muted && TryHearRelay(transmission.Relays, ear, out var relay, out var global, out var acoustic)) // GraveShift
            {
                transmission.Targets[session.Channel] = new VoiceMixTarget(GetNetEntity(relay.Emitter), VoiceRoute.RadioSpeaker, global, relay.Range, acoustic, relay.Gain);
                return true; // GraveShift
            }
        }

        return false; // GraveShift
    }

    // GraveShift - whether a living player hears this channel over their own radio
    private bool IsTuned(NetUserId user, EntityUid listener, string channel)
    {
        if (channel == VoiceChannels.Dead)
            return false;

        // The station AI always hears the channel it talks on without a key.
        if (channel == VoiceChannels.Silicon && _aiHeldQuery.HasComp(listener))
            return true;

        return _tuningQuery.TryComp(listener, out var tuning) &&
               tuning.CanPick(channel) &&
               tuning.GetSlot(channel, !_voice.HearsSlot(user, VoiceRadioSlot.Primary)) is { } slot &&
               _voice.HearsSlot(user, slot);
    }

    // GraveShift - a ghost needs no slot, but a channel in one of an admin ghost is silent while that ear is off
    private bool HearsAsGhost(ICommonSession session, EntityUid listener, string channel)
    {
        return _ghosts.Hears(session, channel) &&
               !(_tuningQuery.TryComp(listener, out var tuning) &&
                 tuning.HasEars &&
                 tuning.GetSlot(channel, !_voice.HearsSlot(session.UserId, VoiceRadioSlot.Primary)) is { } slot &&
                 !_voice.HearsSlot(session.UserId, slot));
    }

    private EntityUid? GetDirectEmitter(EntityUid speaker)
    {
        // GraveShift - nobody hears the station AI in person, not even beside the camera it looks through. What it says
        // goes out on its own channel, see GetTransmissions.
        return _aiHeldQuery.HasComp(speaker) ? null : speaker;
    }

    private EntityUid? FindCamera(EntityUid eye)
    {
        var origin = _transform.GetMapCoordinates(eye);
        if (origin.MapId == MapId.Nullspace)
            return null;

        _cameras.Clear();
        _lookup.GetEntitiesInRange(origin, _range, _cameras);

        EntityUid? best = null;
        var bestDistance = float.MaxValue;
        foreach (var camera in _cameras)
        {
            if (!camera.Comp.Enabled ||
                !_cameraQuery.TryComp(camera, out var surveillance) ||
                !surveillance.Active ||
                camera.Comp.NeedsPower && !_power.IsPowered(camera))
            {
                continue;
            }

            var xform = Transform(camera);
            if (camera.Comp.NeedsAnchoring && !xform.Anchored)
                continue;

            var distance = Vector2.DistanceSquared(_transform.GetWorldPosition(xform), origin.Position);
            if (distance >= bestDistance)
                continue;

            bestDistance = distance;
            best = camera;
        }

        return best;
    }

    private void CollectRelays(EntityUid speaker, Route route)
    {
        var speakerXform = Transform(speaker);
        var origin = _transform.GetMapCoordinates(speaker, speakerXform);
        if (origin.MapId == MapId.Nullspace)
            return;

        var query = EntityQueryEnumerator<TelephoneComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var telephone, out var xform))
        {
            if (telephone.LinkedTelephones.Count == 0 || telephone.Muted || telephone.CurrentState != TelephoneState.InCall || xform.MapID != origin.MapId)
                continue;

            var entity = new Entity<TelephoneComponent>(uid, telephone);
            if (!_telephone.IsTelephonePowered(entity))
                continue;

            var range = telephone.ListeningRange;
            if (Vector2.DistanceSquared(_transform.GetWorldPosition(xform), origin.Position) > range * range)
                continue;

            if (speakerXform.ParentUid != uid && !_interaction.InRangeUnobstructed(speaker, uid, range))
                continue;

            // GraveShift - a phone is not a radio: it picks nothing up through vacuum
            if (_acoustics.Enabled && speakerXform.ParentUid != uid && (!_acoustics.HasAir(speaker) || !_acoustics.HasAir(uid)))
                continue;

            route.Telephones.Add(entity);

            foreach (var linkedUid in telephone.LinkedTelephones)
            {
                // GraveShift - official now stores linked telephones as plain EntityUids
                if (!TryComp<TelephoneComponent>(linkedUid, out var linkedComp))
                    continue;

                Entity<TelephoneComponent> linked = (linkedUid, linkedComp);
                if (linked.Owner == uid || TerminatingOrDeleted(linked) || linked.Comp.CurrentState != TelephoneState.InCall || !_telephone.IsTelephonePowered(linked))
                    continue;

                var emitter = GetRelayEmitter(linked);
                if (TerminatingOrDeleted(emitter))
                    continue;

                var emitterOrigin = _transform.GetMapCoordinates(emitter);
                if (emitterOrigin.MapId == MapId.Nullspace)
                    continue;

                var relayRange = linked.Comp.SpeakerVolume == TelephoneVolume.Speak ? _range : WhisperRange;
                var relayRoute = _holopadQuery.HasComp(linked) ? VoiceRoute.Holopad : VoiceRoute.Telephone;
                _relays.Add(new Relay(emitter, emitterOrigin, relayRange, relayRoute));
                route.Telephones.Add(linked);
            }
        }
    }

    private EntityUid GetRelayEmitter(Entity<TelephoneComponent> telephone)
    {
        if (_holopadQuery.TryComp(telephone, out var holopad) &&
            holopad.Hologram is { } hologram &&
            !TerminatingOrDeleted(hologram))
        {
            return hologram;
        }

        if (telephone.Comp.Speaker is { } speaker && !TerminatingOrDeleted(speaker))
            return speaker;

        return telephone.Owner;
    }

    private void CollectRadio(EntityUid uid, Route route, Speaker speaker, float directRange) // GraveShift - range
    {
        CollectOwnRadio(uid, route, speaker); // GraveShift
        CollectMicrophones(uid, route, directRange); // GraveShift - range
        // GraveShift - the speaker is told every channel of their own radio, but not what else picks them up
        route.RadioChannel ??= route.Radio.Count > 0 ? route.Radio[0].Channel : null;
    }

    // GraveShift
    private void CollectOwnRadio(EntityUid uid, Route route, Speaker speaker)
    {
        GetTransmissions(uid, speaker);
        foreach (var transmission in _transmissions)
        {
            if (transmission.Radio is { } radio)
                AddTransmission(route, transmission.Id, radio, transmission.Source);
            else
                AddDeadTransmission(route);
        }

        if (_transmissions.Count > 0)
            route.RadioChannel = VoiceChannels.Join(_transmissions.Select(transmission => transmission.Id).Distinct());
    }

    // GraveShift - to every ghost, wherever they are. It is no radio, so nothing can get in its way.
    private void AddDeadTransmission(Route route)
    {
        var transmission = new RadioTransmission(VoiceChannels.Dead, VoiceChannels.Dead);
        _sessions ??= _player.Sessions;
        foreach (var session in _sessions)
        {
            if (_ghostQuery.HasComp(session.AttachedEntity))
                transmission.Recipients.Add(session);
        }

        route.Radio.Add(transmission);
    }

    /// <summary>
    /// GraveShift - fills <see cref="_transmissions"/> with what the player's own radio sends with the keys they hold.
    /// The local key alone keeps the voice off the channel that is always on, and so does a handheld radio or intercom
    /// they talk into, which is added last. What the station AI says without any of these goes to its own channel.
    /// </summary>
    private void GetTransmissions(EntityUid uid, Speaker speaker)
    {
        _radioVoice.GetTransmissions(uid, speaker.PushToTalkRadio, speaker.PushToTalkSecondary, !speaker.PushToTalk && speaker.HeldDevice == null, _transmissions);
        if (speaker.HeldDevice is { } device && _devices.TryGetHeldChannels(uid, device, _deviceChannels))
        {
            foreach (var channel in _deviceChannels)
            {
                _transmissions.Add(new VoiceTransmissionSource(channel.ID, channel, device));
            }
        }

        if (_transmissions.Count == 0 && !speaker.PushToTalkRadio && !speaker.PushToTalkSecondary && speaker.HeldDevice == null &&
            _aiHeldQuery.HasComp(uid))
        {
            _radioVoice.AddTransmission(uid, VoiceChannels.Silicon, _transmissions);
        }
    }

    /// <summary>
    /// Finds the switched-on microphones that hear this voice. GraveShift - by the same rules as ears, but never past
    /// a microphone's own range. A door in between takes from how far the voice carries, not from that range.
    /// </summary>
    private void CollectMicrophones(EntityUid speaker, Route route, float directRange)
    {
        var speakerXform = Transform(speaker);
        var position = _transform.GetWorldPosition(speakerXform);
        _microphones.Clear(); // GraveShift

        var query = EntityQueryEnumerator<RadioMicrophoneComponent, ActiveListenerComponent, TransformComponent>();
        while (query.MoveNext(out var microphone, out var microphoneComp, out var listener, out var xform))
        {
            // GraveShift start
            if (!microphoneComp.Enabled || xform.MapID != speakerXform.MapID)
                continue;

            var limit = MathF.Min(directRange, listener.Range);
            var distance = (_transform.GetWorldPosition(xform) - position).LengthSquared();
            if (distance > limit * limit)
                continue;
            // GraveShift end

            var attempt = new ListenAttemptEvent(speaker);
            RaiseLocalEvent(microphone, attempt);
            if (attempt.Cancelled)
                continue;

            // GraveShift start
            _devices.GetMicrophoneChannels((microphone, microphoneComp), _deviceChannels);
            if (_deviceChannels.Count == 0)
                continue;

            var pickup = VoiceAcoustic.Clean;
            if (_acoustics.Enabled && !_acoustics.TryGetAcoustic(speaker, microphone, directRange, directRange, out pickup, out _))
                continue;

            foreach (var channel in _deviceChannels)
            {
                _microphones.Add(new PickedUp(microphone, channel, pickup, distance));
            }
        }

        // Several microphones can be on one frequency. The one that hears the voice best sends it.
        _microphones.Sort(static (a, b) =>
        {
            var order = b.Pickup.Gain.CompareTo(a.Pickup.Gain);
            if (order == 0)
                order = a.Pickup.Muffle.CompareTo(b.Pickup.Muffle);
            return order != 0 ? order : a.Distance.CompareTo(b.Distance);
        });

        foreach (var picked in _microphones)
        {
            AddTransmission(route, picked.Channel.ID, picked.Channel, picked.Microphone, picked.Pickup);
        }
        // GraveShift end
    }

    // GraveShift - the id is the radio channel's, or that of a voice-only channel sent over it
    private void AddTransmission(Route route, string id, RadioChannelPrototype channel, EntityUid radioSource, VoiceAcoustic? pickup = null)
    {
        var frequency = _radioVoice.GetFrequency(radioSource, channel); // GraveShift
        // GraveShift start - a radio that cannot send, such as near a jammer, leaves the frequency to the next one. It only
        // stays in the route, and so in the log, if there is no other.
        var index = route.Radio.FindIndex(existing => existing.Channel == id && existing.Frequency == frequency);
        if (index >= 0 && !route.Radio[index].Refused)
            return;
        // GraveShift end

        var transmission = new RadioTransmission(id, channel.ID) { Frequency = frequency, Pickup = pickup }; // GraveShift
        _radioReceivers.Clear();
        transmission.Refused = !_radioVoice.GetReceivers(radioSource, channel, _radioReceivers); // GraveShift

        foreach (var receiver in _radioReceivers)
        {
            if (receiver == radioSource)
                continue;

            if (TryComp<ActorComponent>(receiver, out var actor))
            {
                transmission.Recipients.Add(actor.PlayerSession);
                continue;
            }

            if (TryComp<HeadsetComponent>(receiver, out var headset))
            {
                if (headset.IsEquipped && TryComp<ActorComponent>(Transform(receiver).ParentUid, out var wearer))
                    transmission.Recipients.Add(wearer.PlayerSession);
                continue;
            }

            // GraveShift - loudspeakers only play real radio channels
            if (id == channel.ID && TryComp<RadioSpeakerComponent>(receiver, out var radioSpeaker) && radioSpeaker.Enabled &&
                _devices.TryGetLoudspeaker((receiver, radioSpeaker), WhisperRange, _range, out var speakerRange, out var speakerGain))
            {
                var origin = _transform.GetMapCoordinates(receiver);
                if (origin.MapId != MapId.Nullspace)
                    transmission.Relays.Add(new Relay(receiver, origin, speakerRange, VoiceRoute.RadioSpeaker, speakerGain)); // GraveShift - volume
            }
        }

        // GraveShift start
        if (index < 0)
            route.Radio.Add(transmission);
        else if (!transmission.Refused)
            route.Radio[index] = transmission;
        // GraveShift end
    }

    private bool TryHearRelay(List<Relay> relays, Ear ear, out Relay relay, out bool global, out VoiceAcoustic? acoustic) // GraveShift
    {
        relay = default;
        global = false;
        acoustic = null;

        var bestDistance = float.MaxValue;
        var bestLoudness = 0f; // GraveShift
        foreach (var candidate in relays)
        {
            // GraveShift - no margin: the client is silent past the range, and a silent loudspeaker or phone copy
            // must not take the place of the radio or a shout the listener could hear
            if (!HearsInPerson(candidate.Emitter, candidate.Origin, candidate.Range, candidate.Range, 0f, ear, out var candidateGlobal, out var candidateAcoustic))
                continue;

            var position = candidateGlobal && ear.Secondary is { } fallback ? fallback : ear.Primary;
            // GraveShift start - the loudest one, and the nearest of equally loud ones: a radio that is turned down
            // must not take the place of a loud one a little further off
            var distance = Vector2.Distance(candidate.Origin.Position, position.Position);
            var loudness = candidate.Gain * (candidateAcoustic?.GainFactor ?? 1f) * AcousticMath.Falloff(distance, 1f, candidate.Range, 1f);
            if (bestDistance < float.MaxValue && (loudness < bestLoudness || loudness.Equals(bestLoudness) && distance >= bestDistance))
                continue;

            bestDistance = distance;
            bestLoudness = loudness;
            relay = candidate;
            global = candidateGlobal;
            acoustic = candidateAcoustic;
            // GraveShift end
        }

        return bestDistance < float.MaxValue;
    }

    // GraveShift start - voice acoustics
    /// <summary>
    /// Whether a listener hears a voice source in person: in range of their eyes or, for the AI, its core, and with
    /// nothing in the way that stops it.
    /// </summary>
    /// <param name="range">How far the voice carries in open air.</param>
    /// <param name="limit">How far it has to reach to count here.</param>
    /// <param name="minPressure">How well the air has to carry it, from 0 to 1.</param>
    private bool HearsInPerson(
        EntityUid source,
        MapCoordinates origin,
        float range,
        float limit,
        float minPressure,
        Ear ear,
        out bool global,
        out VoiceAcoustic? acoustic)
    {
        acoustic = null;

        if (!_acoustics.Enabled || ear.Plain)
        {
            if (_acoustics.Enabled)
                acoustic = VoiceAcoustic.Clean;

            return CanHear(origin, limit, 0f, ear.Primary, ear.Secondary, out global);
        }

        global = false;
        if (CanHear(origin, limit, 0f, ear.Primary, null, out _) &&
            _acoustics.TryGetAcoustic(source, GetEarEntity(ear.Listener), range, limit, out var heard, out var pressure) &&
            pressure >= minPressure)
        {
            acoustic = heard;
            return true;
        }

        global = true;
        if (ear.Secondary is not { } secondary ||
            !CanHear(origin, limit, 0f, secondary, null, out _) ||
            !_acoustics.TryGetAcoustic(source, ear.Listener, range, limit, out heard, out pressure) ||
            pressure < minPressure)
        {
            return false;
        }

        acoustic = heard;
        return true;
    }

    private EntityUid GetEarEntity(EntityUid listener)
    {
        if (!_eyeQuery.TryComp(listener, out var eye) || eye.Target is not { } target || !Exists(target))
            return listener;

        // The AI's eye can hover inside a wall, where nothing is heard; it listens through the camera there instead.
        if (_aiHeldQuery.HasComp(listener) && !_acoustics.IsOpenAir(target))
            return FindCamera(target) ?? target;

        return target;
    }

    private static bool IsClean(VoiceAcoustic? acoustic)
    {
        return acoustic is not { } value || value == VoiceAcoustic.Clean;
    }

    private readonly record struct Ear(EntityUid Listener, MapCoordinates Primary, MapCoordinates? Secondary, bool Plain);
    // GraveShift end

    private static bool CanHear(MapCoordinates origin, float range, float margin, MapCoordinates primary, MapCoordinates? secondary, out bool global)
    {
        var maxDistance = range + margin; // GraveShift
        var maxDistanceSquared = maxDistance * maxDistance;

        global = false;
        if (primary.MapId == origin.MapId && Vector2.DistanceSquared(primary.Position, origin.Position) <= maxDistanceSquared)
            return true;

        global = true;
        return secondary is { } other &&
               other.MapId == origin.MapId &&
               Vector2.DistanceSquared(other.Position, origin.Position) <= maxDistanceSquared;
    }

    private void UpdateEffect(NetUserId user, bool force = false) // GraveShift - force
    {
        var speaker = GetSpeaker(user);
        var settings = default(VoiceEffectSettings);

        // GraveShift start
        if (_player.TryGetSessionById(user, out var session) && !_characterVoice.TryGetPreview(session, out settings) &&
            session.AttachedEntity is { } uid && !_ghostQuery.HasComp(uid))
        {
            var voice = _disguise.GetVoice(uid);
            var character = _disguise.KeepsCharacterVoice(uid) ? _characterVoice.GetVoice(uid, user) : default;
            settings = new VoiceEffectSettings(voice, GetMuffle(uid), HasActiveMegaphone(uid), character with { Covering = GetCovering(uid, voice) });
            if (settings != default)
                settings = settings with { Body = uid };
        }
        // GraveShift end

        if (settings == speaker.AppliedEffect && !force) // GraveShift
            return;

        speaker.AppliedEffect = settings;
        _voice.SetEffect(user, settings);
    }

    private VoiceMuffle GetMuffle(EntityUid uid)
    {
        if (_container.TryGetContainingContainer((uid, null, null), out var container) &&
            !HasComp<StationAiHolderComponent>(container.Owner) &&
            !_hands.IsHolding(container.Owner, uid))
        {
            return VoiceMuffle.Heavy;
        }

        return VoiceMuffle.None; // GraveShift - see GetCovering
    }

    /// <summary>
    /// GraveShift - what muffles the voice from close by: a mask that covers the mouth, or else a closed helmet. A mask
    /// that changes the voice itself adds nothing else.
    /// </summary>
    private VoiceCovering GetCovering(EntityUid uid, VoiceEffect voice)
    {
        if (_inventory.TryGetSlotEntity(uid, "mask", out var mask) && CoversMouth(mask.Value))
        {
            return voice != VoiceEffect.None && _disguise.IsVoiceFromMask(uid, mask.Value)
                ? VoiceCovering.None
                : GetCoveringKind(mask.Value, VoiceCovering.Cloth);
        }

        if (_inventory.TryGetSlotEntity(uid, "head", out var head) &&
            (HasComp<PressureProtectionComponent>(head) || CoversMouth(head.Value)))
        {
            return GetCoveringKind(head.Value, VoiceCovering.Helmet);
        }

        return VoiceCovering.None;
    }

    // GraveShift
    private VoiceCovering GetCoveringKind(EntityUid item, VoiceCovering otherwise)
    {
        return TryComp<VoiceCoveringComponent>(item, out var covering) ? covering.Kind : otherwise;
    }

    private bool CoversMouth(EntityUid item)
    {
        return TryComp<IngestionBlockerComponent>(item, out var blocker) &&
               blocker.Enabled &&
               !(TryComp<MaskComponent>(item, out var mask) && mask.IsToggled);
    }

    private bool IsMuzzled(EntityUid uid)
    {
        return _inventory.TryGetSlotEntity(uid, "mask", out var mask) &&
               _tag.HasTag(mask.Value, MuzzleTag) &&
               !(TryComp<MaskComponent>(mask, out var toggle) && toggle.IsToggled);
    }

    private bool CanTransmit(Speaker speaker, EntityUid uid, TimeSpan now, bool recheck)
    {
        if (!recheck && speaker.CheckedEntity == uid && now - speaker.CheckedAt < PermissionRecheck)
            return speaker.Allowed;

        var allowed = CanSpeak(uid);
        var changed = allowed != speaker.Allowed || speaker.CheckedEntity != uid;

        speaker.CheckedEntity = uid;
        speaker.CheckedAt = now;
        speaker.Allowed = allowed;

        if (changed)
            SendState(speaker.User, false);

        return allowed;
    }

    private bool CanSpeak(EntityUid uid)
    {
        if (_ghostQuery.HasComp(uid))
            return true;

        if (!CanSpeakPassive(uid))
            return false;

        return _actionBlocker.CanSpeak(uid);
    }

    private bool CanSpeakPassive(EntityUid uid)
    {
        if (_ghostQuery.HasComp(uid))
            return true;

        if (_mobState.IsIncapacitated(uid) || _statusEffects.HasEffectComp<MutedStatusEffectComponent>(uid) || HasComp<TonguelessComponent>(uid) || IsMuzzled(uid))
            return false;

        return _speechQuery.TryComp(uid, out var speech) && speech.Enabled;
    }

    private MapCoordinates GetListenerCoordinates(EntityUid listener)
    {
        if (_eyeQuery.TryComp(listener, out var eye) && eye.Target is { } target && Exists(target))
            return _transform.GetMapCoordinates(target);

        return _transform.GetMapCoordinates(listener);
    }

    private void SetPushToTalk(ICommonSession? session, bool active, bool radio)
    {
        if (session == null)
            return;

        var speaker = GetSpeaker(session.UserId);
        if (radio)
        {
            if (speaker.PushToTalkRadio == active)
                return;

            speaker.PushToTalkRadio = active;
        }
        else
        {
            if (speaker.PushToTalk == active)
                return;

            speaker.PushToTalk = active;
        }

        SendState(session.UserId, false);
    }

    private void SendState(NetUserId user, bool force)
    {
        if (!_voice.IsWebConnected(user))
            return;

        var speaker = GetSpeaker(user);
        var state = BuildState(user, speaker) with
        {
            PushToTalk = speaker.PushToTalk || speaker.RadioKeyHeld, // GraveShift
            SelfMuted = speaker.SelfMuted,
            Preview = _player.TryGetSessionById(user, out var session) && _characterVoice.IsPreviewing(session), // GraveShift
        };
        if (!force && speaker.LastState == state)
            return;

        speaker.LastState = state;
        _voice.SendState(user, state);
    }

    private VoiceWebState BuildState(NetUserId user, Speaker speaker)
    {
        if (!_player.TryGetSessionById(user, out var session))
            return new VoiceWebState(string.Empty, false, false, _adminMuted.Contains(user), false, false, null);

        if (session.Status == SessionStatus.InGame && IsInLobby(session))
            return new VoiceWebState(session.Name, false, _lobby, _adminMuted.Contains(user), speaker.PushToTalk, false, null, true);

        if (session.Status != SessionStatus.InGame || session.AttachedEntity is not { } uid)
            return new VoiceWebState(session.Name, false, false, _adminMuted.Contains(user), false, false, null);

        var refused = speaker.CheckedEntity == uid &&
                      !speaker.Allowed &&
                      _timing.RealTime - speaker.LastAttempt < RefusalDisplay;

        // GraveShift start - both channels with both keys held
        GetTransmissions(uid, speaker);
        var channels = VoiceChannels.Join(_transmissions.Select(transmission => transmission.Id).Distinct());
        // GraveShift end

        return new VoiceWebState(
            session.Name,
            true,
            !refused && CanSpeakPassive(uid),
            _adminMuted.Contains(user),
            speaker.PushToTalk,
            _broadcast.TryGetBroadcastConsole(uid, out _),
            VoiceChannels.TryGetNames(_prototypes, channels, out var names) ? names : null); // GraveShift
    }

    private Speaker GetSpeaker(NetUserId user)
    {
        if (_speakers.TryGetValue(user, out var speaker))
            return speaker;

        speaker = new Speaker(user, new VoiceIdentitySet(AllocateStreamId, RetireId), new VoiceIdentitySet(AllocateStreamId, RetireId)); // GraveShift
        _speakers[user] = speaker;
        return speaker;
    }

    private readonly record struct Relay(EntityUid Emitter, MapCoordinates Origin, float Range, VoiceRoute Route, float Gain = 1f); // GraveShift - gain

    // GraveShift - a switched-on microphone that hears the speaker. The distance is squared.
    private readonly record struct PickedUp(EntityUid Microphone, RadioChannelPrototype Channel, VoiceAcoustic Pickup, float Distance);

    private sealed partial class Route
    {
        public readonly List<RouteGroup> Groups = new();
        public readonly List<Entity<TelephoneComponent>> Telephones = new();
        public readonly List<RadioTransmission> Radio = new();
        public string? RadioChannel;
        public string? CallPartner; // GraveShift
        public bool Broadcasting;

        // GraveShift - position is the same for every listener of a source, so it does not split groups
        public void Add(NetEntity source, VoiceRoute voiceRoute, bool global, float range, INetChannel channel, Vector2? position = null, VoiceAcoustic? acoustic = null)
        {
            foreach (var group in Groups)
            {
                if (group.Source == source && group.Route == voiceRoute && group.Global == global && group.Range.Equals(range) && group.Acoustic == acoustic)
                {
                    group.Channels.Add(channel);
                    return;
                }
            }

            var created = new RouteGroup(source, voiceRoute, global, range) { Position = position, Acoustic = acoustic }; // GraveShift
            created.Channels.Add(channel);
            Groups.Add(created);
        }
    }

    private sealed partial class RadioTransmission(string channel, string radio)
    {
        public readonly string Channel = channel;
        public readonly string Radio = radio; // GraveShift - differs from Channel if that is voice-only
        public int Frequency; // GraveShift
        public bool Refused; // GraveShift - the radio could not send
        public VoiceAcoustic? Pickup; // GraveShift - how a microphone heard it; null for the speaker's own radio
        public readonly HashSet<ICommonSession> Recipients = new();
        public readonly List<Relay> Relays = new();
        public readonly Dictionary<INetChannel, VoiceMixTarget> Targets = new();
    }

    private sealed partial class RouteGroup(NetEntity source, VoiceRoute route, bool global, float range)
    {
        public readonly NetEntity Source = source;
        public readonly VoiceRoute Route = route;
        public readonly bool Global = global;
        public readonly float Range = range;
        public Vector2? Position; // GraveShift
        public VoiceAcoustic? Acoustic; // GraveShift
        public readonly List<INetChannel> Channels = new();
    }

    private sealed partial class Speaker(NetUserId user, VoiceIdentitySet real, VoiceIdentitySet other) // GraveShift - identities
    {
        public readonly NetUserId User = user;
        // GraveShift start
        /// <summary>
        /// For the character's own name, and the account's in the lobby.
        /// </summary>
        public readonly VoiceIdentitySet Real = real;

        /// <summary>
        /// For the names of disguises and masks. Apart from the real ones, so that many of them never push those out.
        /// </summary>
        public readonly VoiceIdentitySet Other = other;

        public VoiceIdentity Current = real.Get(string.Empty);
        public VoiceShownIdentity Shown = VoiceShownIdentity.None;
        public ushort Id => Current.Id;
        // GraveShift end
        public bool PushToTalk;
        public bool PushToTalkRadio;
        public bool PushToTalkSecondary; // GraveShift
        public EntityUid? HeldDevice; // GraveShift - the handheld radio or intercom they talk into
        // GraveShift - with the key for local talk, a radio in the hand only listens in: a call still gets the voice
        public bool RadioKeyHeld => PushToTalkRadio || PushToTalkSecondary || HeldDevice != null && !PushToTalk;
        public bool SelfMuted;
        public VoiceTalkMode TalkMode; // GraveShift
        public bool Allowed;
        public EntityUid? CheckedEntity;
        public TimeSpan CheckedAt;
        public TimeSpan LastAttempt;
        public VoiceWebState? LastState;
        public VoiceEffectSettings AppliedEffect;
        public readonly VoiceLoudnessTracker Loudness = new();

        private readonly VoiceLevelAnalyzer _levelAnalyzer = new();
        private readonly short[] _levelPcm = new short[VoiceCodec.FrameSamples];
        private bool _decoded;

        public bool Decoded => _decoded;

        public VoiceLevels Measure(byte[] payload, out float db)
        {
            _decoded = VoiceCodec.Decode(payload, _levelPcm);
            if (!_decoded)
            {
                db = float.NegativeInfinity;
                return default;
            }

            var levels = _levelAnalyzer.Analyze(_levelPcm);
            db = _levelAnalyzer.LastDb;
            return levels;
        }

        // GraveShift start
        public void Use(VoiceIdentity identity)
        {
            if (Current == identity)
                return;

            Current = identity;
            identity.Fresh = true;
        }

        public void ForgetInfo()
        {
            Real.ForgetInfo();
            Other.ForgetInfo();
        }

        /// <summary>
        /// The number and flags of a frame that goes out under the current identity.
        /// </summary>
        public (ushort Sequence, byte Flags) NextFrame(VoiceWebFrame frame)
        {
            var flags = Current.Fresh ? (byte) (frame.Flags | VoiceCodec.FlagTransmissionStart) : frame.Flags;
            Current.Fresh = false;
            return (unchecked((ushort) (frame.Sequence + Current.SequenceOffset)), flags);
        }
        // GraveShift end

        public short[] CopyPcm()
        {
            return (short[]) _levelPcm.Clone();
        }

        public byte[]? Outgoing(byte[] payload, VoiceFormat format)
        {
            if (!_decoded)
                return null;

            return format == VoiceFormat.Wide4 ? payload : Current.Encoder.Encode(_levelPcm, format); // GraveShift
        }
    }
}
