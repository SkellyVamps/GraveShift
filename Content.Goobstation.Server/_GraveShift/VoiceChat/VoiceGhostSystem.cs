// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.GameTicking;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared.Body.Components;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Goobstation.Server._GraveShift.VoiceChat;

/// <summary>
/// The rules of voice channels for ghosts: which channels of the living an ordinary ghost hears, who counts as an admin
/// ghost, and the name an admin ghost has on a channel.
/// </summary>
public sealed partial class VoiceGhostSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private VoiceRadioSystem _radio = default!;

    /// <summary>
    /// The channels each player's radio had when they were last alive, voice-only ones too. Followed while they live and
    /// left alone once they are dead or out of the body. Only for this round.
    /// </summary>
    private readonly Dictionary<NetUserId, HashSet<string>> _aliveChannels = new();

    /// <summary>
    /// Names that admins picked, until they disconnect.
    /// </summary>
    private readonly Dictionary<NetUserId, VoiceGhostName> _names = new();

    private readonly List<string> _collected = new();
    private GhostChannels _channels;

    private enum GhostChannels : byte
    {
        All,
        Alive,
        None,
    }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<VoiceGhostNameEvent>((ev, args) => TrySetName(args.SenderSession, ev.Name));
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnPlayerDetached);
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _aliveChannels.Clear());

        _admin.OnPermsChanged += OnPermsChanged;
        _player.PlayerStatusChanged += OnPlayerStatusChanged;
        Subs.CVar(_cfg, GhostVoiceCVars.Channels, OnChannelsChanged, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _admin.OnPermsChanged -= OnPermsChanged;
        _player.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    private void OnChannelsChanged(string value)
    {
        switch (value.Trim().ToLowerInvariant())
        {
            case "all":
                _channels = GhostChannels.All;
                break;
            case "alive":
                _channels = GhostChannels.Alive;
                break;
            case "none":
                _channels = GhostChannels.None;
                break;
            default:
                _channels = GhostChannels.All;
                Log.Warning($"Unknown value '{value}' for {GhostVoiceCVars.Channels.Name}: expected all, alive or none. Ghosts hear all channels.");
                break;
        }

        foreach (var session in _player.Sessions)
        {
            _radio.RefreshGhost(session);
        }
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.Disconnected)
            _names.Remove(args.Session.UserId);
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        _radio.RefreshGhost(args.Player);
    }

    #region Channels

    /// <summary>
    /// Whether the player is in the ghost of the aghost command and an active admin at this moment.
    /// </summary>
    public bool IsAdminGhost(ICommonSession session)
    {
        return session.AttachedEntity is { } uid &&
               HasComp<GhostComponent>(uid) &&
               Prototype(uid)?.ID == ServerGameTicker.AdminObserverPrototypeName.Id &&
               _admin.IsAdmin(session);
    }

    /// <inheritdoc cref="IsAdminGhost(ICommonSession)"/>
    public bool IsAdminGhost(EntityUid uid)
    {
        return TryComp<ActorComponent>(uid, out var actor) && IsAdminGhost(actor.PlayerSession);
    }

    /// <summary>
    /// Whether this ghost may hear a channel over the radio, apart from what they muted.
    /// </summary>
    public bool Hears(ICommonSession ghost, string channel)
    {
        return channel == VoiceChannels.Dead ||
               _channels == GhostChannels.All ||
               _channels == GhostChannels.Alive &&
               _aliveChannels.TryGetValue(ghost.UserId, out var alive) && alive.Contains(channel) ||
               IsAdminGhost(ghost);
    }

    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        _radio.RefreshGhost(args.Player);
    }

    private void OnPlayerDetached(PlayerDetachedEvent args)
    {
        // What was in the ears is gone already if the body is being deleted, or if the player goes along with the brain:
        // a head loses its headset before it comes off. The last look is recent enough.
        if (!TerminatingOrDeleted(args.Entity) && !HasComp<DebrainedComponent>(args.Entity))
            RememberChannels(args.Player, args.Entity);
    }

    private void OnMobStateChanged(MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead && args.OldMobState != MobState.Dead &&
            TryComp<ActorComponent>(args.Target, out var actor))
        {
            RememberChannels(actor.PlayerSession, args.Target, true);
        }
    }

    /// <summary>
    /// Notes the channels of a living player's radio. A corpse is not looked at, since anyone may have searched it.
    /// </summary>
    /// <param name="dying">The body has died at this very moment.</param>
    public void RememberChannels(ICommonSession session, EntityUid body, bool dying = false)
    {
        // A body that was torn apart has dropped everything, but stays until the end of the tick.
        if (HasComp<GhostComponent>(body) ||
            EntityManager.IsQueuedForDeletion(body) ||
            !dying && _mobState.IsDead(body))
        {
            return;
        }

        _collected.Clear();
        _radio.CollectUsableChannels(body, _collected);

        // A brain that was taken out is still the same person, only without ears.
        if (_collected.Count == 0 && HasComp<BrainComponent>(body))
            return;

        if (!_aliveChannels.TryGetValue(session.UserId, out var alive))
        {
            alive = new HashSet<string>();
            _aliveChannels[session.UserId] = alive;
        }

        alive.Clear();
        alive.UnionWith(_collected);
    }

    #endregion

    #region Names

    /// <summary>
    /// Picks the name an admin ghost has on channels. Everything here comes from the client.
    /// </summary>
    public bool TrySetName(ICommonSession session, VoiceGhostName name)
    {
        if (!Enum.IsDefined(name) || !IsAdminGhost(session) || !_radio.TryCountChange(session.UserId))
            return false;

        if (GetName(session.UserId) == name)
            return true;

        _names[session.UserId] = name;
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{session:player} is shown on voice channels as {GetShownName(session) ?? Name(session.AttachedEntity!.Value)} while an admin ghost");
        _radio.RefreshGhost(session);
        return true;
    }

    /// <summary>
    /// The choice of a player, which only counts while they are an admin ghost.
    /// </summary>
    public VoiceGhostName GetName(NetUserId user)
    {
        return _names.GetValueOrDefault(user);
    }

    /// <summary>
    /// The name an admin ghost picked for channels, or null for anyone who goes by their own.
    /// </summary>
    public string? GetShownName(ICommonSession session)
    {
        if (!IsAdminGhost(session))
            return null;

        return GetName(session.UserId) switch
        {
            VoiceGhostName.Account => session.Name,
            VoiceGhostName.CentralCommand => Loc.GetString("voice-ghost-name-central-command"),
            _ => null,
        };
    }

    #endregion
}
