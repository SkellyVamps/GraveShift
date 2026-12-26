using System.Linq;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Server._GraveShift.VoiceChat; // GraveShift
using Content.Goobstation.Shared.VoiceChat;
using Content.Server.Radio.EntitySystems;
using Content.Shared.Chat;
using Content.Shared.Ghost.Components; // GraveShift
using Content.Shared.Inventory;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Whitelist;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server.VoiceChat;

public sealed partial class VoiceRadioSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private VoiceDisguiseSystem _disguise = default!; // GraveShift

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(1);

    private readonly List<ProtoId<RadioChannelPrototype>> _channels = new();
    private readonly List<ProtoId<RadioChannelPrototype>> _receive = new();
    private readonly HashSet<EntityUid> _tracked = new();
    private readonly HashSet<EntityUid> _current = new();
    private bool _enabled;
    private bool _common;
    private TimeSpan _nextRefresh;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<VoiceRadioSelectEvent>(OnSelect);
        InitializeTuning(); // GraveShift

        Subs.CVar(_cfg, GoobCVars.VoiceChatEnabled, _ => Refresh(), true);
        Subs.CVar(_cfg, GoobCVars.VoiceChatRadioEnabled, _ => Refresh(), true);
        Subs.CVar(_cfg, GoobCVars.VoiceChatRadioCommon, _ => Refresh(), true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextRefresh)
            return;

        _nextRefresh = _timing.CurTime + RefreshInterval;
        Refresh();
    }

    public bool TryGetMicrophoneChannel(ProtoId<RadioChannelPrototype> id, out RadioChannelPrototype channel)
    {
        channel = default!;
        if (!_enabled ||
            !_common && id == SharedChatSystem.CommonChannel ||
            !_prototype.TryIndex(id, out var prototype))
        {
            return false;
        }

        channel = prototype;
        return true;
    }

    public bool GetReceivers(EntityUid radioSource, RadioChannelPrototype channel, List<EntityUid> receivers) // GraveShift - false if it cannot send
    {
        return _radio.GetVoiceReceivers(radioSource, channel, receivers, _ghosts.IsAdminGhost(radioSource)); // GraveShift - admin ghosts reach everyone
    }

    // GraveShift - the frequency this radio sends and receives a channel on
    public int GetFrequency(EntityUid radio, RadioChannelPrototype channel)
    {
        return _radio.GetFrequency(radio, channel);
    }

    private void Refresh()
    {
        _enabled = _cfg.GetCVar(GoobCVars.VoiceChatEnabled) && _cfg.GetCVar(GoobCVars.VoiceChatRadioEnabled);
        _common = _cfg.GetCVar(GoobCVars.VoiceChatRadioCommon);

        _current.Clear();
        foreach (var session in _player.Sessions)
        {
            if (session.Status != SessionStatus.InGame || session.AttachedEntity is not { } uid)
                continue;

            _current.Add(uid);
            RefreshEntity(uid);
            if (_enabled) // GraveShift
                _ghosts.RememberChannels(session, uid);
        }

        foreach (var uid in _tracked)
        {
            if (!_current.Contains(uid) && !TerminatingOrDeleted(uid))
                RemComp<VoiceRadioComponent>(uid);
        }

        _tracked.Clear();
        _tracked.UnionWith(_current);
    }

    private void RefreshEntity(EntityUid uid)
    {
        _channels.Clear();
        _receive.Clear();
        _listen.Clear(); // GraveShift
        // GraveShift start
        var ghost = HasComp<GhostComponent>(uid);
        if (_enabled)
        {
            if (ghost)
                CollectGhostChannels(uid);
            else
                CollectChannels(uid);
            CollectReceive(uid);
        }

        if (ghost)
        {
            RefreshGhostTuning(uid);
        }
        else
        {
            RefreshTuning(uid); // also keeps the active channel in a slot
        }
        // GraveShift end
        _disguise.Refresh(uid); // GraveShift

        if (_channels.Count == 0 && _receive.Count == 0 && !(_enabled && ghost)) // GraveShift - ghosts have the channel of the dead
        {
            RemComp<VoiceRadioComponent>(uid);
            return;
        }

        var voiceRadio = EnsureComp<VoiceRadioComponent>(uid);
        if (voiceRadio.Channels.SequenceEqual(_channels) &&
            voiceRadio.Receive.SequenceEqual(_receive)) // GraveShift - Active is up to RefreshTuning
        {
            return;
        }

        voiceRadio.Channels = new List<ProtoId<RadioChannelPrototype>>(_channels);
        voiceRadio.Receive = new List<ProtoId<RadioChannelPrototype>>(_receive);
        Dirty(uid, voiceRadio);
    }

    private void CollectChannels(EntityUid uid)
    {
        if (TryComp<WearingHeadsetComponent>(uid, out var wearing) &&
            TryComp<HeadsetComponent>(wearing.Headset, out var headset) &&
            headset.Enabled &&
            TryComp<EncryptionKeyHolderComponent>(wearing.Headset, out var keys))
        {
            AddChannels(uid, keys.Channels);
        }

        if (TryComp<IntrinsicRadioTransmitterComponent>(uid, out var intrinsic))
            AddChannels(uid, intrinsic.Channels);

        _channels.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
    }

    private void AddChannels(EntityUid uid, IEnumerable<ProtoId<RadioChannelPrototype>> channels)
    {
        foreach (var id in channels)
        {
            if (!_common && id == SharedChatSystem.CommonChannel)
                continue;

            if (!_prototype.TryIndex(id, out var channel) ||
                !_whitelist.IsWhitelistPassOrNull(channel.SendWhitelist, uid))
            {
                continue;
            }

            if (!_channels.Contains(id))
                _channels.Add(id);
        }
    }

    private void CollectReceive(EntityUid uid)
    {
        if (TryComp<WearingHeadsetComponent>(uid, out var wearing) &&
            TryComp<ActiveRadioComponent>(wearing.Headset, out var headsetRadio))
        {
            AddReceive(uid, headsetRadio);
        }

        if (TryComp<ActiveRadioComponent>(uid, out var intrinsic))
            AddReceive(uid, intrinsic);

        // GraveShift - what the player's own radio only receives, without the loudspeakers they carry
        _listen.AddRange(_receive.Except(_channels));
        _listen.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));

        foreach (var item in _inventory.GetHandOrInventoryEntities(uid))
        {
            if (TryComp<RadioSpeakerComponent>(item, out var speaker) && speaker.Enabled)
                AddReceive(uid, speaker.Channels);
        }

        _receive.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
    }

    private void AddReceive(EntityUid uid, ActiveRadioComponent radio)
    {
        if (!radio.ReceiveAllChannels)
        {
            AddReceive(uid, radio.Channels);
            return;
        }

        foreach (var channel in _prototype.EnumeratePrototypes<RadioChannelPrototype>())
        {
            AddReceive(uid, new[] { new ProtoId<RadioChannelPrototype>(channel.ID) });
        }
    }

    private void AddReceive(EntityUid uid, IEnumerable<ProtoId<RadioChannelPrototype>> channels)
    {
        foreach (var id in channels)
        {
            if (!_common && id == SharedChatSystem.CommonChannel)
                continue;

            if (!_prototype.TryIndex(id, out var channel) ||
                !_whitelist.IsWhitelistPassOrNull(channel.ReceiveWhitelist, uid))
            {
                continue;
            }

            if (!_receive.Contains(id))
                _receive.Add(id);
        }
    }

    private bool CanTransmit(EntityUid uid, RadioChannelPrototype channel, out EntityUid radioSource)
    {
        radioSource = default;
        if (!_whitelist.IsWhitelistPassOrNull(channel.SendWhitelist, uid))
            return false;

        if (TryComp<WearingHeadsetComponent>(uid, out var wearing) &&
            TryComp<HeadsetComponent>(wearing.Headset, out var headset) &&
            headset.Enabled &&
            TryComp<EncryptionKeyHolderComponent>(wearing.Headset, out var keys) &&
            keys.Channels.Contains(channel.ID))
        {
            radioSource = wearing.Headset;
            return true;
        }

        if (TryComp<IntrinsicRadioTransmitterComponent>(uid, out var intrinsic) &&
            intrinsic.Channels.Contains(channel.ID))
        {
            radioSource = uid;
            return true;
        }

        return false;
    }
}
