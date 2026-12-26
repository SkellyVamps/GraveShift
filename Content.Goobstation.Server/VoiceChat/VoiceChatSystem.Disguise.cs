// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Security.Cryptography;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.Server.Administration;
using Content.Shared.Chat;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Goobstation.Server.VoiceChat;

/// <summary>
/// GraveShift - who a voice seems to belong to. A voice under another name gets a speaker id of its own, so that nothing a
/// listener receives links it to the person.
/// </summary>
public sealed partial class VoiceChatSystem
{
    /// <summary>
    /// Ids that are no longer in use stay reserved until this many others have followed, because listeners may still have
    /// muted them.
    /// </summary>
    private const int ReservedIds = 4096;

    private readonly Queue<ushort> _retiredIds = new();

    private void InitializeIdentities()
    {
        _adminManager.OnPermsChanged += OnPermsChanged;
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
    }

    private void ShutdownIdentities()
    {
        _adminManager.OnPermsChanged -= OnPermsChanged;
    }

    /// <summary>
    /// Call this when the disguise of a body has changed: the next frame has to be right already.
    /// </summary>
    public void OnDisguiseChanged(EntityUid uid)
    {
        if (!TryComp<ActorComponent>(uid, out var actor))
            return;

        var user = actor.PlayerSession.UserId;
        _routes.Remove(user);

        // Someone who has not spoken yet gets their effect when the web page connects.
        if (_speakers.ContainsKey(user))
            UpdateEffect(user);
    }

    /// <summary>
    /// What the player's voice has to be changed with now.
    /// </summary>
    public VoiceEffectSettings GetEffect(NetUserId user)
    {
        UpdateEffect(user);
        return GetSpeaker(user).AppliedEffect;
    }

    /// <summary>
    /// Call this when a preview starts, changes or ends. The page opens and closes the microphone with it.
    /// </summary>
    public void OnPreviewChanged(NetUserId user)
    {
        UpdateEffect(user);
        SendState(user, false);
    }

    /// <summary>
    /// The effect is applied on the threads of the web server, so frames from before a switch can arrive after it.
    /// Muffling, coverings and megaphones do not count: they hide nobody. In a preview the voice does not count either,
    /// or it would be silent while a slider moves.
    /// </summary>
    private bool HasRequiredVoice(Speaker speaker, VoiceWebFrame frame)
    {
        var applied = frame.Applied;
        var required = speaker.AppliedEffect;
        if (applied.Preview == required.Preview &&
            (required.Preview ||
             applied.Effect == required.Effect &&
             applied.Character.Voice == required.Character.Voice &&
             applied.Character.Species == required.Character.Species))
        {
            return true;
        }

        _voice.SetEffect(speaker.User, speaker.AppliedEffect);
        return false;
    }

    /// <summary>
    /// Settles with which voice and under which identity the character speaks.
    /// </summary>
    private void ResolveIdentity(Speaker speaker, EntityUid uid)
    {
        UpdateEffect(speaker.User);

        var own = Name(uid);
        if (_ghostQuery.HasComp(uid))
        {
            ResolveGhostIdentity(speaker, uid, own);
            return;
        }

        var nameEv = new TransformSpeakerNameEvent(uid, own);
        RaiseLocalEvent(uid, nameEv);

        var name = nameEv.VoiceName;
        var real = !nameEv.Disguised && name == own;

        if (!nameEv.Disguised && _aiHeldQuery.HasComp(uid) && name == Prototype(uid)?.Name)
            name = Loc.GetString("job-name-station-ai");

        speaker.Use(real ? speaker.Real.Get(name) : speaker.Other.Get(name, own));
        speaker.Shown = new VoiceShownIdentity(!real, nameEv.Disguised, speaker.AppliedEffect.Effect, real ? string.Empty : name)
        {
            Character = speaker.AppliedEffect.Character with { Covering = VoiceCovering.None },
        };
    }

    /// <summary>
    /// Ghosts have no disguise. The name that an admin ghost picked is for channels alone: whatever else they say comes
    /// from the ghost that others see.
    /// </summary>
    private void ResolveGhostIdentity(Speaker speaker, EntityUid uid, string own)
    {
        var name = own;
        if (_player.TryGetSessionById(speaker.User, out var session) && _ghosts.GetShownName(session) is { } picked)
        {
            GetTransmissions(uid, speaker);
            if (_transmissions.Count > 0)
                name = picked;
        }

        var real = name == own;
        speaker.Use(real ? speaker.Real.Get(name) : speaker.Other.Get(name, own));
        speaker.Shown = new VoiceShownIdentity(!real, false, VoiceEffect.None, real ? string.Empty : name) { ByAdminGhost = !real };
    }

    // The end of what was said on a channel is not for the body the player is in now.
    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        foreach (var mixer in _mixers.Values)
        {
            mixer.Forget(args.Player.Channel);
        }
    }

    /// <summary>
    /// Plays the changed voice back to the speaker alone. It is not recorded, since nobody else heard it.
    /// </summary>
    private void HandleTestFrame(ICommonSession session, EntityUid uid, Speaker speaker, VoiceWebFrame frame, VoiceLevels levels)
    {
        ResolveIdentity(speaker, uid);
        SendSelf(session, speaker, levels, VoiceSelfFlags.None);
        SendBack(session, speaker, frame, VoiceRoute.Direct);
    }

    /// <summary>
    /// Plays the voice of a character back to the player alone. It is not recorded either.
    /// </summary>
    private void HandlePreviewFrame(ICommonSession session, VoiceWebFrame frame, TimeSpan now)
    {
        var speaker = GetSpeaker(frame.User);
        var levels = speaker.Measure(frame.Payload, out _);
        if (now - speaker.LastAttempt > TransmissionGap)
            speaker.ForgetInfo();

        speaker.LastAttempt = now;
        speaker.Use(speaker.Real.Get(session.Name));
        UpdateEffect(frame.User);
        SendSelf(session, speaker, levels, VoiceSelfFlags.None);
        SendBack(session, speaker, frame, VoiceRoute.Lobby);
    }

    private void SendBack(ICommonSession session, Speaker speaker, VoiceWebFrame frame, VoiceRoute route)
    {
        if (!HasRequiredVoice(speaker, frame) || speaker.Outgoing(frame.Payload, _format) is not { } payload)
            return;

        UpdateSpeakerChannel(speaker, string.Empty, session.Channel);
        SendSpeakerInfoTo(speaker, session.Channel, session.Channel);

        var (sequence, flags) = speaker.NextFrame(frame);
        _net.ServerSendMessage(new MsgVoiceFrame
        {
            Source = NetEntity.Invalid,
            Speaker = speaker.Id,
            Sequence = sequence,
            Flags = flags,
            Route = route,
            Format = _format,
            Global = true,
            Range = 0f,
            Payload = payload,
        }, session.Channel);
    }

    #region Real names for admins

    private void SendRealName(VoiceIdentity identity, INetChannel recipient)
    {
        if (identity.RealName is not { } name ||
            !_player.TryGetSessionByChannel(recipient, out var session) ||
            !_adminManager.IsAdmin(session))
        {
            return;
        }

        _net.ServerSendMessage(new MsgVoiceSpeakerReal { Speaker = identity.Id, Name = name }, recipient);
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (args.Player.Status is not (SessionStatus.Connected or SessionStatus.InGame))
            return;

        var channel = args.Player.Channel;
        if (!args.IsAdmin)
        {
            _net.ServerSendMessage(new MsgVoiceSpeakerReal { Speaker = MsgVoiceSpeakerReal.Everyone }, channel);
            return;
        }

        foreach (var speaker in _speakers.Values)
        {
            // Anyone the admin does not know yet comes with their next transmission.
            if (speaker.Other.Last is { } other && other.InfoSent.Contains(channel))
                SendRealName(other, channel);
        }
    }

    #endregion

    #region Speaker ids

    /// <summary>
    /// A free id, drawn at random. Ids that count up would tell the order in which they were given out, and so which of
    /// them belong to a disguise. Zero stands for nobody.
    /// </summary>
    private ushort AllocateStreamId()
    {
        var start = RandomNumberGenerator.GetInt32(ushort.MaxValue);
        for (var step = 0; step < ushort.MaxValue; step++)
        {
            // Most ids are free, so the first draw nearly always counts.
            var id = (ushort) ((start + step) % ushort.MaxValue + 1);
            if (_speakerIds.Add(id))
                return id;
        }

        return (ushort) (start + 1);
    }

    /// <summary>
    /// An id for something short-lived. It is given out again much later.
    /// </summary>
    private ushort AllocateTransientId()
    {
        var id = AllocateStreamId();
        RetireId(id);
        return id;
    }

    private void RetireId(ushort id)
    {
        _retiredIds.Enqueue(id);
        while (_retiredIds.Count > ReservedIds)
        {
            _speakerIds.Remove(_retiredIds.Dequeue());
        }
    }

    #endregion
}
