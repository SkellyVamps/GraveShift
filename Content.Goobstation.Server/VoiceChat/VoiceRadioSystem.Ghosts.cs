// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Shared.Chat;
using Content.Shared.Ghost.Components;
using Content.Shared.Radio;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Goobstation.Server.VoiceChat;

/// <summary>
/// GraveShift - the channels of ghosts. All of them can talk on the channel of the dead, and an admin ghost on every
/// other one too. See <see cref="VoiceGhostSystem"/> for the rules.
/// </summary>
public sealed partial class VoiceRadioSystem
{
    [Dependency] private VoiceGhostSystem _ghosts = default!;

    private readonly List<string> _ghostListen = new();

    /// <summary>
    /// Brings the channels of a ghost up to date at once. Does nothing for the living.
    /// </summary>
    public void RefreshGhost(ICommonSession session)
    {
        if (session.Status != SessionStatus.InGame ||
            session.AttachedEntity is not { } uid ||
            TerminatingOrDeleted(uid) ||
            !HasComp<GhostComponent>(uid))
        {
            return;
        }

        _tracked.Add(uid);
        RefreshEntity(uid);
    }

    /// <summary>
    /// Adds every channel that a living body's own radio has at this moment, to talk or only to listen, with the
    /// voice-only ones.
    /// </summary>
    public void CollectUsableChannels(EntityUid uid, List<string> channels)
    {
        _channels.Clear();
        _receive.Clear();
        _listen.Clear();
        CollectChannels(uid);
        CollectReceive(uid);
        VoiceChannels.AddWithVoiceOnly(_prototype, _channels, channels);
        channels.AddRange(_listen.Select(channel => channel.Id));
    }

    // An admin ghost has every channel, whatever it needs from a body.
    private void CollectGhostChannels(EntityUid uid)
    {
        if (!_ghosts.IsAdminGhost(uid))
            return;

        foreach (var channel in _prototype.EnumeratePrototypes<RadioChannelPrototype>())
        {
            if (_common || channel.ID != SharedChatSystem.CommonChannel)
                _channels.Add(channel.ID);
        }

        _channels.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
    }

    /// <summary>
    /// As <see cref="RefreshTuning"/>, for a ghost.
    /// </summary>
    private void RefreshGhostTuning(EntityUid uid)
    {
        if (!_enabled)
        {
            ClearGhostTuning(uid);
            return;
        }

        if (!TryComp<ActorComponent>(uid, out var actor))
            return;

        var tuning = EnsureComp<VoiceTuningComponent>(uid);
        var session = actor.PlayerSession;
        var admin = _ghosts.IsAdminGhost(session);

        _voiceChannels.Clear();
        _voiceChannels.Add(VoiceChannels.Dead);
        VoiceChannels.AddWithVoiceOnly(_prototype, _channels, _voiceChannels);

        _ghostListen.Clear();
        _ghostListen.AddRange(_listen.Select(channel => channel.Id).Where(channel => _ghosts.Hears(session, channel)));

        var name = admin ? _ghosts.GetName(session.UserId) : VoiceGhostName.Own;
        if (!tuning.Channels.SequenceEqual(_voiceChannels) ||
            !tuning.Listen.SequenceEqual(_ghostListen) ||
            tuning.Default != VoiceChannels.Dead ||
            tuning.AdminGhost != admin ||
            tuning.GhostName != name)
        {
            tuning.Channels = new List<string>(_voiceChannels);
            tuning.Listen = new List<string>(_ghostListen);
            tuning.Default = VoiceChannels.Dead;
            tuning.AdminGhost = admin;
            tuning.GhostName = name;
            Dirty(uid, tuning);
        }

        var chosen = tuning.PrimaryChosen && tuning.Primary is { } primary && tuning.Channels.Contains(primary);
        var secondary = tuning.Secondary is { } other && tuning.Channels.Contains(other) ? other : null;
        SetSlots(uid, tuning, chosen ? tuning.Primary : VoiceChannels.Dead, chosen, secondary, false);
    }

    // While voice over the radio is off, there are no channels. The slots are kept for when it is on again, as for the
    // living.
    private void ClearGhostTuning(EntityUid uid)
    {
        if (!TryComp<VoiceTuningComponent>(uid, out var tuning) ||
            tuning.Channels.Count == 0 && tuning.Listen.Count == 0 && !tuning.AdminGhost)
        {
            return;
        }

        tuning.Channels = new List<string>();
        tuning.Listen = new List<string>();
        tuning.AdminGhost = false;
        tuning.GhostName = VoiceGhostName.Own;
        Dirty(uid, tuning);
    }

    // A body that was a ghost itself until now keeps nothing of it.
    private void ForgetGhostTuning(EntityUid uid, VoiceTuningComponent tuning)
    {
        if (tuning.Default != VoiceChannels.Dead)
            return;

        tuning.Channels = new List<string>();
        tuning.Listen = new List<string>();
        tuning.Default = null;
        tuning.AdminGhost = false;
        tuning.GhostName = VoiceGhostName.Own;
        SetSlots(uid, tuning, null, false, null, false);
        Dirty(uid, tuning);
    }

    /// <summary>
    /// Whether the player may put a channel that their client asked for in a slot. A ghost gets only those it can talk on:
    /// it hears the others anyway.
    /// </summary>
    private bool CanPick(ICommonSession session, EntityUid uid, VoiceTuningComponent tuning, string channel)
    {
        if (!HasComp<GhostComponent>(uid))
            return channel != VoiceChannels.Dead && tuning.CanPick(channel);

        return tuning.Channels.Contains(channel) &&
               (channel == VoiceChannels.Dead || _ghosts.IsAdminGhost(session));
    }

    /// <summary>
    /// Adds what a ghost says on a channel. Only the channel of the dead is open to all of them.
    /// </summary>
    private void AddGhostTransmission(EntityUid ghost, string id, List<VoiceTransmissionSource> transmissions)
    {
        if (id == VoiceChannels.Dead)
        {
            transmissions.Add(new VoiceTransmissionSource(id, null, ghost));
            return;
        }

        if (_ghosts.IsAdminGhost(ghost) &&
            VoiceChannels.TryGetRadioChannel(_prototype, id, out var radio) &&
            (_common || radio.ID != SharedChatSystem.CommonChannel))
        {
            transmissions.Add(new VoiceTransmissionSource(id, radio, ghost));
        }
    }
}
