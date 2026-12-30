// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.Shared.Chat;
using Content.Shared.Ghost.Components;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server.VoiceChat;

/// <summary>
/// A channel someone is talking on. <paramref name="Id"/> is the channel itself, which may be voice-only;
/// <paramref name="Radio"/> is the radio channel it is sent over, or null for the channel of the dead, and
/// <paramref name="Source"/> the radio that sends it.
/// </summary>
public readonly record struct VoiceTransmissionSource(string Id, RadioChannelPrototype? Radio, EntityUid Source);

/// <summary>
/// GraveShift - the primary and secondary channel. See <see cref="VoiceTuningComponent"/>.
/// </summary>
public sealed partial class VoiceRadioSystem
{
    /// <summary>
    /// How many channel changes one player can make in a second. More are ignored.
    /// </summary>
    public const int MaxChangesPerSecond = 10;

    private static readonly TimeSpan ChangeWindow = TimeSpan.FromSeconds(1);

    private readonly List<string> _voiceChannels = new();
    private readonly List<ProtoId<RadioChannelPrototype>> _listen = new();
    private readonly Dictionary<NetUserId, (TimeSpan Start, int Count)> _changes = new();

    private void InitializeTuning()
    {
        SubscribeNetworkEvent<VoiceTuneEvent>(OnTune);
        _player.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _player.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.Disconnected)
            _changes.Remove(args.Session.UserId);
    }

    private void OnTune(VoiceTuneEvent ev, EntitySessionEventArgs args)
    {
        TryTune(args.SenderSession, ev.Slot, ev.Channel);
    }

    private void OnSelect(VoiceRadioSelectEvent ev, EntitySessionEventArgs args)
    {
        TrySelect(args.SenderSession, ev.Channel);
    }

    /// <summary>
    /// Puts a channel in a slot of the player's radio, or clears the slot. Everything here comes from the client.
    /// </summary>
    public bool TryTune(ICommonSession session, VoiceRadioSlot slot, string? channel)
    {
        if (!Enum.IsDefined(slot) ||
            !TryGetTuning(session, out var uid, out var tuning) ||
            channel != null && (!IsValidId(channel) || !CanPick(session, uid, tuning, channel)) ||
            !TryCountChange(session.UserId))
        {
            return false;
        }

        if (slot == VoiceRadioSlot.Secondary)
        {
            tuning.KeptSecondary = null;
            tuning.SecondaryChosen = true;
            SetSlots(uid, tuning, tuning.Primary, tuning.PrimaryChosen, channel, true);
        }
        else
        {
            tuning.KeptPrimary = null;
            SetSlots(uid, tuning, channel ?? tuning.Default, channel != null, tuning.Secondary, true);
        }

        // The radio may have changed since the last look at it.
        RefreshEntity(uid);
        return true;
    }

    /// <summary>
    /// Keeps a channel always on, or with null none. A channel in neither slot becomes the primary one.
    /// </summary>
    public bool TrySelect(ICommonSession session, string? channel)
    {
        if (!TryGetTuning(session, out var uid, out var tuning) ||
            !TryComp<VoiceRadioComponent>(uid, out var voiceRadio) ||
            channel != null && (!IsValidId(channel) || !tuning.Channels.Contains(channel) || !CanPick(session, uid, tuning, channel)) ||
            !TryCountChange(session.UserId))
        {
            return false;
        }

        if (channel != null && tuning.GetSlot(channel) == null)
        {
            tuning.KeptPrimary = null;
            SetSlots(uid, tuning, channel, true, tuning.Secondary, true);
        }

        if (voiceRadio.Active != channel)
        {
            voiceRadio.Active = channel;
            Dirty(uid, voiceRadio);
        }

        RefreshEntity(uid);
        return true;
    }

    /// <summary>
    /// The channels someone talks on with these keys held. A held key replaces the channel that is always on. Channels
    /// their radio cannot use at this moment are left out.
    /// </summary>
    public void GetTransmissions(EntityUid speaker, bool primary, bool secondary, bool alwaysOn, List<VoiceTransmissionSource> transmissions)
    {
        transmissions.Clear();
        if (!_enabled || !TryComp<VoiceTuningComponent>(speaker, out var tuning))
            return;

        if (primary)
            AddTransmission(speaker, tuning, tuning.Primary, transmissions);

        if (secondary)
            AddTransmission(speaker, tuning, tuning.Secondary, transmissions);

        if (!primary && !secondary && alwaysOn && TryComp<VoiceRadioComponent>(speaker, out var voiceRadio))
            AddTransmission(speaker, tuning, voiceRadio.Active, transmissions);
    }

    /// <summary>
    /// Whether the player's radio has working telecommunications for a radio channel.
    /// </summary>
    public bool IsReachable(EntityUid uid, RadioChannelPrototype channel)
    {
        if (!CanTransmit(uid, channel, out var radio))
        {
            // A channel they can only listen to.
            radio = TryComp<WearingHeadsetComponent>(uid, out var wearing) &&
                    TryComp<ActiveRadioComponent>(wearing.Headset, out var headset) &&
                    (headset.ReceiveAllChannels || headset.Channels.Contains(channel.ID))
                ? wearing.Headset
                : uid;
        }

        return _radio.HasVoiceServer(radio, channel);
    }

    /// <summary>
    /// Adds a channel of the speaker's own radio, whether or not it is in a slot.
    /// </summary>
    public void AddTransmission(EntityUid speaker, string id, List<VoiceTransmissionSource> transmissions)
    {
        if (_enabled && TryComp<VoiceTuningComponent>(speaker, out var tuning))
            AddTransmission(speaker, tuning, id, transmissions);
    }

    private void AddTransmission(EntityUid speaker, VoiceTuningComponent tuning, string? id, List<VoiceTransmissionSource> transmissions)
    {
        if (id == null || !tuning.Channels.Contains(id))
            return;

        foreach (var existing in transmissions)
        {
            if (existing.Id == id)
                return;
        }

        if (HasComp<GhostComponent>(speaker))
        {
            AddGhostTransmission(speaker, id, transmissions);
            return;
        }

        if (!VoiceChannels.TryGetRadioChannel(_prototype, id, out var radio) ||
            !_common && radio.ID == SharedChatSystem.CommonChannel.Id ||
            !CanTransmit(speaker, radio, out var source))
        {
            return;
        }

        transmissions.Add(new VoiceTransmissionSource(id, radio, source));
    }

    private bool TryGetTuning(ICommonSession session, out EntityUid uid, [NotNullWhen(true)] out VoiceTuningComponent? tuning)
    {
        uid = session.AttachedEntity ?? EntityUid.Invalid;
        tuning = null;
        return session.Status == SessionStatus.InGame &&
               uid.IsValid() &&
               TryComp(uid, out tuning);
    }

    private static bool IsValidId(string channel)
    {
        return channel.Length is > 0 and <= VoiceChannels.MaxIdLength;
    }

    /// <summary>
    /// Counts something the player changed about their channels. False if it was too much in the last second.
    /// </summary>
    public bool TryCountChange(NetUserId user)
    {
        // Real time: the game may be paused.
        var now = _timing.RealTime;
        if (!_changes.TryGetValue(user, out var changes) || now - changes.Start >= ChangeWindow)
            changes = (now, 0);

        if (changes.Count >= MaxChangesPerSecond)
            return false;

        _changes[user] = (changes.Start, changes.Count + 1);
        return true;
    }

    /// <summary>
    /// Brings the component in line with the radio, whose channels are in <see cref="_channels"/> and <see cref="_listen"/>.
    /// </summary>
    private void RefreshTuning(EntityUid uid)
    {
        var hasRadio = _channels.Count > 0 || _listen.Count > 0;
        if (!TryComp<VoiceTuningComponent>(uid, out var tuning))
        {
            if (!hasRadio)
                return;

            tuning = EnsureComp<VoiceTuningComponent>(uid);
        }

        ForgetGhostTuning(uid, tuning);

        _voiceChannels.Clear();
        VoiceChannels.AddWithVoiceOnly(_prototype, _channels, _voiceChannels);
        var defaultChannel = GetDefaultChannel(uid);

        if (!tuning.Channels.SequenceEqual(_voiceChannels) ||
            !tuning.Listen.SequenceEqual(_listen.Select(channel => channel.Id)) ||
            tuning.Default != defaultChannel)
        {
            tuning.Channels = new List<string>(_voiceChannels);
            tuning.Listen = _listen.Select(channel => channel.Id).ToList();
            tuning.Default = defaultChannel;
            Dirty(uid, tuning);
        }

        // Without a radio the choices are kept for the next one.
        var primary = tuning.Primary;
        var secondary = tuning.Secondary;
        var chosen = tuning.PrimaryChosen;
        if (hasRadio)
        {
            // Another radio, such as an implant, may still work while the headset is off. The slots go by that one, and
            // the choices it does not have come back with the next headset.
            if (!TryGetWornHeadset(uid, out _))
            {
                if (chosen && primary != null && !tuning.CanPick(primary))
                    tuning.KeptPrimary = primary;

                if (secondary != null && !tuning.CanPick(secondary))
                    tuning.KeptSecondary = secondary;
            }
            else
            {
                if (tuning.KeptPrimary is { } keptPrimary && tuning.CanPick(keptPrimary))
                {
                    primary = keptPrimary;
                    chosen = true;
                }

                if (tuning.KeptSecondary is { } keptSecondary && tuning.CanPick(keptSecondary))
                    secondary = keptSecondary;

                tuning.KeptPrimary = null;
                tuning.KeptSecondary = null;
            }

            // A channel that is always on was picked too, so it does not give way to another default.
            if (primary != defaultChannel && primary != null && tuning.Channels.Contains(primary) &&
                TryComp<VoiceRadioComponent>(uid, out var voiceRadio) && voiceRadio.Active == primary)
            {
                chosen = true;
            }

            chosen &= primary != null && tuning.CanPick(primary);
            if (secondary != null && !tuning.CanPick(secondary))
                secondary = null;

            // Cyborgs start with the channel of the station AI as their second one, until they pick another or none.
            if (!tuning.SecondaryChosen && defaultChannel != VoiceChannels.Silicon &&
                HasComp<BorgChassisComponent>(uid) && tuning.Channels.Contains(VoiceChannels.Silicon))
            {
                secondary = VoiceChannels.Silicon;
            }
        }

        SetSlots(uid, tuning, chosen ? primary : defaultChannel, chosen, secondary, false);
    }

    /// <summary>
    /// Changes the slots. If the player did it, the channel that is always on moves along with the slot it was in.
    /// Otherwise it is switched off when it is gone: nobody is put live on a channel they did not pick.
    /// </summary>
    private void SetSlots(EntityUid uid, VoiceTuningComponent tuning, string? primary, bool chosen, string? secondary, bool byPlayer)
    {
        var oldPrimary = tuning.Primary;
        var oldSecondary = tuning.Secondary;
        if (oldPrimary != primary || tuning.PrimaryChosen != chosen || oldSecondary != secondary)
        {
            tuning.Primary = primary;
            tuning.PrimaryChosen = chosen;
            tuning.Secondary = secondary;
            Dirty(uid, tuning);
        }

        if (!TryComp<VoiceRadioComponent>(uid, out var voiceRadio) || voiceRadio.Active is not { } active)
            return;

        string? moved = null;
        if (active == primary || active == secondary)
            moved = active;
        else if (byPlayer && active == oldPrimary)
            moved = primary;
        else if (byPlayer && active == oldSecondary)
            moved = secondary;

        if (moved != null && !tuning.Channels.Contains(moved))
            moved = null;

        if (moved == active)
            return;

        voiceRadio.Active = moved;
        Dirty(uid, voiceRadio);
    }

    private string? GetDefaultChannel(EntityUid uid)
    {
        if (TryGetWornHeadset(uid, out var headset))
        {
            if (TryComp<EncryptionKeyHolderComponent>(headset, out var keys) &&
                keys.DefaultChannel is { } channel &&
                _channels.Contains(channel))
            {
                return channel;
            }
        }
        else if (_channels.Contains(SharedChatSystem.CommonChannel))
        {
            return SharedChatSystem.CommonChannel.Id;
        }

        // For a cyborg without Common, such as the Syndicate's, the channel of its own side comes first.
        if (HasComp<BorgChassisComponent>(uid))
        {
            foreach (var own in _channels)
            {
                if (own != VoiceChannels.Silicon)
                    return own.Id;
            }
        }

        if (_channels.Count > 0)
            return _channels[0].Id;

        // Some bodies can only listen.
        return _listen.Count > 0 ? _listen[0].Id : null;
    }

    private bool TryGetWornHeadset(EntityUid uid, out EntityUid headset)
    {
        headset = EntityUid.Invalid;
        if (!TryComp<WearingHeadsetComponent>(uid, out var wearing) ||
            !TryComp<HeadsetComponent>(wearing.Headset, out var headsetComp) ||
            !headsetComp.Enabled)
        {
            return false;
        }

        headset = wearing.Headset;
        return true;
    }
}
