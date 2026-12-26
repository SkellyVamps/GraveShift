// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT

using System.Diagnostics.CodeAnalysis;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Shared.ActionBlocker;
using Content.Shared.Ghost.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Radio.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server._GraveShift.VoiceChat;

/// <summary>
/// Server side of the voice panel: activating the headset you wear opens it, and while it is open it shows how many
/// people are on each of your channels.
/// </summary>
public sealed partial class VoicePanelSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private VoiceChatManager _voice = default!;
    [Dependency] private VoiceRadioSystem _radio = default!;

    /// <summary>
    /// A client that asks more often than this is not answered.
    /// </summary>
    private static readonly TimeSpan MinRequestInterval = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Counting walks over every player, so it is done this often at most and shared by everyone who asks.
    /// </summary>
    private static readonly TimeSpan CountInterval = TimeSpan.FromSeconds(1);

    private readonly Dictionary<NetUserId, TimeSpan> _lastRequest = new();
    private readonly Dictionary<string, int> _counts = new();
    private readonly Dictionary<string, bool> _reachable = new();
    private TimeSpan? _countedAt;
    private bool _enabled;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HeadsetComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeNetworkEvent<VoiceChannelCountsRequestEvent>(OnRequestCounts);

        _player.PlayerStatusChanged += OnPlayerStatusChanged;
        Subs.CVar(_cfg, GoobCVars.VoiceChatEnabled, value => _enabled = value, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _player.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.Disconnected)
            _lastRequest.Remove(args.Session.UserId);
    }

    /// <summary>
    /// Only the headset on your ears opens the panel. One in your hand is put on instead, like any clothing, so that
    /// headsets can be swapped quickly. The use in hand key does that by itself.
    /// </summary>
    private void OnActivate(Entity<HeadsetComponent> ent, ref ActivateInWorldEvent args)
    {
        if (!_enabled || args.Handled || !args.Complex)
            return;

        // One on a table is picked up as usual, and one in a pocket is just carried.
        if (Transform(ent).ParentUid != args.User)
            return;

        if (ent.Comp.IsEquipped)
        {
            args.Handled = TryOpenMenu(args.User);
            return;
        }

        if (!_hands.IsHolding(args.User, ent.Owner) || !_blocker.CanUseHeldEntity(args.User, ent.Owner))
            return;

        // The event and not UseInHandInteraction, which comes back here when nothing handles it.
        var use = new UseInHandEvent(args.User);
        RaiseLocalEvent(ent.Owner, use, true);
        args.Handled = use.Handled;
    }

    /// <summary>
    /// Opens the voice panel on the user's screen.
    /// </summary>
    public bool TryOpenMenu(EntityUid user)
    {
        if (!_enabled || !TryComp<ActorComponent>(user, out var actor))
            return false;

        RaiseNetworkEvent(new VoiceChannelsOpenEvent(), actor.PlayerSession);
        return true;
    }

    private void OnRequestCounts(VoiceChannelCountsRequestEvent ev, EntitySessionEventArgs args)
    {
        var now = _timing.RealTime;
        var user = args.SenderSession.UserId;
        if (_lastRequest.TryGetValue(user, out var last) && now - last < MinRequestInterval)
            return;

        _lastRequest[user] = now;

        if (_countedAt is not { } counted || now - counted >= CountInterval)
        {
            _countedAt = now;
            CountListeners(_counts);
        }

        RaiseNetworkEvent(CreateAnswer(args.SenderSession), args.SenderSession);
    }

    /// <summary>
    /// The answer names only the player's own channels: it goes by their list and never copies the table of all counts,
    /// which would give away, for example, that someone is on the Syndicate's channel.
    /// </summary>
    private VoiceChannelCountsEvent CreateAnswer(ICommonSession session)
    {
        var counts = new Dictionary<string, int>();
        var unreachable = new List<string>();
        if (session.AttachedEntity is not { } uid || !TryComp<VoiceTuningComponent>(uid, out var tuning))
            return new VoiceChannelCountsEvent(counts, unreachable);

        // The living are never told that the channel of the dead is there. No server stands between a ghost and a channel.
        var ghost = HasComp<GhostComponent>(uid);
        if (ghost)
            counts[VoiceChannels.Dead] = CountDead();

        _reachable.Clear();
        AddChannels(tuning.Channels);
        AddChannels(tuning.Listen);
        return new VoiceChannelCountsEvent(counts, unreachable);

        void AddChannels(List<string> channels)
        {
            foreach (var channel in channels)
            {
                if (_counts.TryGetValue(channel, out var count))
                    counts[channel] = count;

                if (!ghost && !IsReachable(uid, channel))
                    unreachable.Add(channel);
            }
        }
    }

    // Everyone who hears the channel of the dead.
    private int CountDead()
    {
        var count = 0;
        foreach (var session in _player.Sessions)
        {
            if (session.Status == SessionStatus.InGame &&
                HasComp<GhostComponent>(session.AttachedEntity) &&
                !_voice.IsRadioChannelMuted(session.UserId, VoiceChannels.Dead))
            {
                count++;
            }
        }

        return count;
    }

    // A voice-only channel works exactly when its radio channel does.
    private bool IsReachable(EntityUid uid, string channel)
    {
        if (!VoiceChannels.TryGetRadioChannel(_prototype, channel, out var radio))
            return false;

        if (!_reachable.TryGetValue(radio.ID, out var reachable))
        {
            reachable = _radio.IsReachable(uid, radio);
            _reachable[radio.ID] = reachable;
        }

        return reachable;
    }

    /// <summary>
    /// How many players have each channel as primary or secondary, also if they have turned that ear off. Ghosts do not
    /// count.
    /// </summary>
    public void CountListeners(Dictionary<string, int> counts)
    {
        counts.Clear();
        foreach (var session in _player.Sessions)
        {
            if (session.Status != SessionStatus.InGame ||
                session.AttachedEntity is not { } uid ||
                !TryGetTuning(uid, out var tuning))
            {
                continue;
            }

            // Whoever took the radio off keeps their channels for the next one, but is on none of them.
            if (tuning.Primary is { } primary && tuning.CanPick(primary))
                counts[primary] = counts.GetValueOrDefault(primary) + 1;

            if (tuning.Secondary is { } secondary && secondary != tuning.Primary && tuning.CanPick(secondary))
                counts[secondary] = counts.GetValueOrDefault(secondary) + 1;

            // The station AI hears its own channel without a slot.
            if (HasComp<StationAiHeldComponent>(uid) && tuning.GetSlot(VoiceChannels.Silicon) == null)
                counts[VoiceChannels.Silicon] = counts.GetValueOrDefault(VoiceChannels.Silicon) + 1;
        }
    }

    private bool TryGetTuning(EntityUid uid, [NotNullWhen(true)] out VoiceTuningComponent? tuning)
    {
        tuning = null;
        return !HasComp<GhostComponent>(uid) && TryComp(uid, out tuning);
    }
}
