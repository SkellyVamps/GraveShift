// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.Server.Administration.Logs;
using Content.Server.GameTicking.Rules.Components;
using Content.Shared.Antag;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server._GraveShift.VoiceChat;

/// <summary>
/// The voices of characters: which one a body has now, and listening to one in the lobby. Bodies get theirs from
/// <see cref="VoiceCharacterBodySystem"/>. The numbers stay on the server.
/// </summary>
public sealed partial class CharacterVoiceSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedHumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private VoiceCharacterBodySystem _bodies = default!;
    [Dependency] private VoiceChatSystem _voice = default!;

    private const int MaxChangesPerSecond = 5;
    private static readonly TimeSpan ChangeWindow = TimeSpan.FromSeconds(1);

    /// <summary>
    /// A preview ends by itself after this long, however often its voice was changed.
    /// </summary>
    public static readonly TimeSpan PreviewDuration = TimeSpan.FromSeconds(30);

    private readonly Dictionary<NetUserId, Preview> _previews = new();
    private readonly List<(NetUserId User, CharacterVoicePreviewEnd Reason)> _ended = new();
    private readonly List<(ICommonSession Session, PreviewChange Change)> _due = new();
    private readonly Dictionary<NetUserId, (TimeSpan Start, int Count)> _changes = new();
    private readonly HashSet<NetUserId> _reset = new();
    private bool _voiceChat;
    private bool _enabled;
    private float _maxPitch;
    private float _maxFormant;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawnComplete);
        SubscribeLocalEvent<AfterAntagEntitySelectedEvent>(OnAntagSelected);
        SubscribeLocalEvent<CharacterVoiceJoinedEvent>(OnJoined);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _reset.Clear());
        SubscribeNetworkEvent<CharacterVoicePreviewRequestEvent>(OnPreviewRequest);
        SubscribeNetworkEvent<CharacterVoicePreviewStopEvent>((_, args) => StopPreview(args.SenderSession));

        Subs.CVar(_cfg, GoobCVars.VoiceChatEnabled, value => _voiceChat = value, true);
        Subs.CVar(_cfg, CharacterVoiceCVars.Enabled, value => _enabled = value, true);
        Subs.CVar(_cfg, CharacterVoiceCVars.MaxPitch, value => _maxPitch = value, true);
        Subs.CVar(_cfg, CharacterVoiceCVars.MaxFormant, value => _maxFormant = value, true);
        _player.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _player.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_previews.Count == 0)
            return;

        _ended.Clear();
        _due.Clear();
        foreach (var (user, preview) in _previews)
        {
            if (WhyOver(preview) is { } reason)
                _ended.Add((user, reason));
            else if (preview.Waiting is { } waiting && CountChanges(user).Count < MaxChangesPerSecond)
                _due.Add((preview.Session, waiting));
        }

        foreach (var (user, reason) in _ended)
        {
            EndPreview(user, reason);
        }

        foreach (var (session, change) in _due)
        {
            TryPreview(session, change.Voice, change.Species, change.SpeciesEffect, false);
        }
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus != SessionStatus.Disconnected)
            return;

        _previews.Remove(args.Session.UserId);
        _changes.Remove(args.Session.UserId);
    }

    #region Bodies

    /// <summary>
    /// The voice of this body, within the limits of the server. What is worn is not part of it.
    /// </summary>
    /// <param name="speaker">Who talks with it.</param>
    public CharacterVoiceSettings GetVoice(EntityUid uid, NetUserId speaker)
    {
        if (!_enabled ||
            !TryComp<VoiceCharacterComponent>(uid, out var character) ||
            !_humanoid.TryGetSpecies(uid, out var species) ||
            _reset.Contains(speaker) ||
            character.ChosenBy is { } chosenBy && _reset.Contains(chosenBy))
        {
            return default;
        }

        return new CharacterVoiceSettings(character.Voice.Clamped(_maxPitch, _maxFormant),
            character.SpeciesEffect ? GetColour(species) : VoiceSpeciesColour.None);
    }

    /// <summary>
    /// Until the round ends, this player talks with their real voice in every body, and so does everyone in a body with
    /// the voice that this player chose. The second time, that is taken back. Returns whether it holds now.
    /// </summary>
    public bool ToggleReset(NetUserId user)
    {
        if (_reset.Add(user))
            return true;

        _reset.Remove(user);
        return false;
    }

    /// <summary>
    /// For admins: the id of a ready-made voice, or the numbers.
    /// </summary>
    public string Describe(VoiceProfile voice)
    {
        return VoicePresetPrototype.Find(_prototypes, voice)?.ID ?? voice.ToString();
    }

    private VoiceSpeciesColour GetColour(ProtoId<SpeciesPrototype> species)
    {
        return _prototypes.TryIndex<SpeciesVoicePrototype>(species.Id, out var voice) ? voice.Colour : VoiceSpeciesColour.None;
    }

    private void OnSpawnComplete(PlayerSpawnCompleteEvent args)
    {
        _bodies.Join(args.Mob, args.Player.UserId);
    }

    private void OnAntagSelected(ref AfterAntagEntitySelectedEvent args)
    {
        // Other rules pick someone who is in the round already.
        if (args.Session != null && HasComp<AntagLoadProfileRuleComponent>(args.GameRule))
            _bodies.Join(args.EntityUid, args.Session.UserId);
    }

    private void OnJoined(ref CharacterVoiceJoinedEvent args)
    {
        if (!args.Voice.IsNeutral)
        {
            _adminLog.Add(LogType.Action, LogImpact.Low,
                $"{ToPrettyString(args.Body):player} joined with a character voice: {Describe(args.Voice)}");
        }
    }

    #endregion

    #region Preview

    /// <summary>
    /// Whether the player listens to a character's voice, so that nobody else hears them.
    /// </summary>
    public bool IsPreviewing(ICommonSession session)
    {
        if (!_previews.TryGetValue(session.UserId, out var preview))
            return false;

        if (WhyOver(preview) is not { } reason)
            return true;

        EndPreview(session.UserId, reason);
        return false;
    }

    /// <summary>
    /// What the voice of someone who listens to it has to be changed with.
    /// </summary>
    public bool TryGetPreview(ICommonSession session, out VoiceEffectSettings settings)
    {
        settings = default;
        if (!IsPreviewing(session))
            return false;

        settings = _previews[session.UserId].Settings;
        return true;
    }

    /// <summary>
    /// Starts a preview or changes the voice in one. Takes whatever a client sends. Returns false if nothing changed. If there
    /// were only too many changes, the last of them follows as soon as it may.
    /// </summary>
    /// <param name="start">Whether it may start one. A change that comes too late must not silence the player again.</param>
    public bool TryPreview(ICommonSession session, VoiceProfile voice, ProtoId<SpeciesPrototype> species, bool speciesEffect, bool start = true)
    {
        var user = session.UserId;
        if (!start && !IsPreviewing(session))
            return false;

        if (!TryCountChange(user))
        {
            if (IsPreviewing(session))
                _previews[user] = _previews[user] with { Waiting = new PreviewChange(voice, species, speciesEffect) };

            return false;
        }

        if (!CanPreview(session))
            return false;

        // The species' own voice wins here as well, so that nobody picks one which others will never hear.
        var builtIn = GetBuiltInVoice(species);
        var character = builtIn != VoiceEffect.None
            ? default
            : new CharacterVoiceSettings(voice.Clamped(_maxPitch, _maxFormant), speciesEffect ? GetColour(species) : VoiceSpeciesColour.None);

        var end = IsPreviewing(session) ? _previews[user].End : _timing.CurTime + PreviewDuration;
        _previews[user] = new Preview(session, new VoiceEffectSettings(builtIn, VoiceMuffle.None, Character: character, Preview: true), end);
        _voice.OnPreviewChanged(user);
        return true;
    }

    /// <summary>
    /// Never refused: until it ends, nobody else hears the player.
    /// </summary>
    public void StopPreview(ICommonSession session)
    {
        EndPreview(session.UserId, CharacterVoicePreviewEnd.Stopped);
    }

    private void OnPreviewRequest(CharacterVoicePreviewRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        TryPreview(session, ev.Voice, ev.Species, ev.SpeciesEffect, ev.Start);
        if (!ev.Start)
            return;

        // The player has to know for certain whether others can hear them.
        if (IsPreviewing(session))
            RaiseNetworkEvent(new CharacterVoicePreviewStartedEvent(_previews[session.UserId].End - _timing.CurTime), session);
        else
            RaiseNetworkEvent(new CharacterVoicePreviewEndedEvent(IsOn() ? CharacterVoicePreviewEnd.Refused : CharacterVoicePreviewEnd.SwitchedOff), session);
    }

    private bool IsOn()
    {
        return _voiceChat && _enabled;
    }

    private bool CanPreview(ICommonSession session)
    {
        return IsOn() && session.Status == SessionStatus.InGame && _voice.IsInLobby(session);
    }

    private CharacterVoicePreviewEnd? WhyOver(Preview preview)
    {
        if (!IsOn())
            return CharacterVoicePreviewEnd.SwitchedOff;

        if (!CanPreview(preview.Session))
            return CharacterVoicePreviewEnd.LeftLobby;

        return _timing.CurTime >= preview.End ? CharacterVoicePreviewEnd.TimeUp : null;
    }

    private void EndPreview(NetUserId user, CharacterVoicePreviewEnd reason)
    {
        if (!_previews.Remove(user, out var preview))
            return;

        _voice.OnPreviewChanged(user);
        if (preview.Session.Status != SessionStatus.Disconnected)
            RaiseNetworkEvent(new CharacterVoicePreviewEndedEvent(reason), preview.Session);
    }

    private VoiceEffect GetBuiltInVoice(ProtoId<SpeciesPrototype> species)
    {
        return _prototypes.TryIndex(species, out var prototype) &&
               _prototypes.TryIndex(prototype.Prototype, out var body) &&
               body.TryComp<VoiceChatEffectComponent>(out var builtIn, _factory)
            ? builtIn.Effect
            : VoiceEffect.None;
    }

    private (TimeSpan Start, int Count) CountChanges(NetUserId user)
    {
        // Real time: the game may be paused.
        var now = _timing.RealTime;
        return _changes.TryGetValue(user, out var changes) && now - changes.Start < ChangeWindow ? changes : (now, 0);
    }

    private bool TryCountChange(NetUserId user)
    {
        var changes = CountChanges(user);
        if (changes.Count >= MaxChangesPerSecond)
            return false;

        _changes[user] = (changes.Start, changes.Count + 1);
        return true;
    }

    private readonly record struct PreviewChange(VoiceProfile Voice, ProtoId<SpeciesPrototype> Species, bool SpeciesEffect);

    /// <param name="Waiting">The last change that came too soon after others. The client does not send it again.</param>
    private readonly record struct Preview(ICommonSession Session, VoiceEffectSettings Settings, TimeSpan End, PreviewChange? Waiting = null);

    #endregion
}
