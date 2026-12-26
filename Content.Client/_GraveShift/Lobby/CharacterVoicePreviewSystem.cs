// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Shared.Humanoid.Prototypes;
using Robust.Client.Player;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._GraveShift.Lobby;

public enum CharacterVoicePreviewState : byte
{
    Off,

    /// <summary>Asked for, but others may still hear the player.</summary>
    Starting,

    /// <summary>The server has said that only the player hears themselves.</summary>
    Listening,

    /// <summary>Asked to stop, but others may not hear the player yet.</summary>
    Stopping,
}

/// <summary>
/// Everything that a preview sounds like.
/// </summary>
public readonly record struct CharacterVoicePreview(VoiceProfile Voice, ProtoId<SpeciesPrototype> Species, bool SpeciesEffect);

/// <summary>
/// Listening to a character's voice in the lobby, as the character editor sees it. The server decides whether it runs.
/// </summary>
public sealed partial class CharacterVoicePreviewSystem : EntitySystem
{
    [Dependency] private IClientNetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;

    /// <summary>
    /// The server takes five requests in a second. This leaves one to spare, for those that arrive in a bunch. If it still
    /// gets too many at once, it keeps the last one.
    /// </summary>
    public static readonly TimeSpan SendInterval = TimeSpan.FromMilliseconds(300);

    /// <summary>
    /// How long <see cref="LastEnd"/> is of interest.
    /// </summary>
    private static readonly TimeSpan EndDuration = TimeSpan.FromSeconds(10);

    private CharacterVoicePreview _wanted;
    private CharacterVoicePreview _sent;
    private bool _startSent;
    private TimeSpan _nextSend;
    private TimeSpan _end;
    private TimeSpan _forgetEnd;

    public CharacterVoicePreviewState State { get; private set; }

    /// <summary>
    /// Why the last preview ended or did not start, for a few seconds. Null while one runs.
    /// </summary>
    public CharacterVoicePreviewEnd? LastEnd { get; private set; }

    /// <summary>
    /// In the time of the game, as the server counts it, so that both agree when the game hangs. Only the limit on requests
    /// goes by real time.
    /// </summary>
    public TimeSpan TimeLeft => State == CharacterVoicePreviewState.Listening && _end > _timing.CurTime
        ? _end - _timing.CurTime
        : TimeSpan.Zero;

    /// <summary>
    /// The player has no body yet. The server checks it as well.
    /// </summary>
    public bool InLobby => _player.LocalEntity == null;

    private bool Running => State is CharacterVoicePreviewState.Starting or CharacterVoicePreviewState.Listening;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<CharacterVoicePreviewStartedEvent>(OnStarted);
        SubscribeNetworkEvent<CharacterVoicePreviewEndedEvent>(OnEnded);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (!_net.IsConnected)
            State = CharacterVoicePreviewState.Off;

        if (_timing.CurTime >= _forgetEnd)
            LastEnd = null;

        Send();
    }

    /// <summary>
    /// Does nothing before the last preview is over.
    /// </summary>
    public void Start(CharacterVoicePreview preview)
    {
        if (State != CharacterVoicePreviewState.Off)
            return;

        State = CharacterVoicePreviewState.Starting;
        LastEnd = null;
        _wanted = preview;
        _startSent = false;
        Send();
    }

    /// <summary>
    /// Changes the voice in a preview. Does nothing without one.
    /// </summary>
    public void Change(CharacterVoicePreview preview)
    {
        if (!Running)
            return;

        _wanted = preview;
        Send();
    }

    public void Stop()
    {
        if (!Running)
            return;

        if (!_startSent || !_net.IsConnected)
        {
            State = CharacterVoicePreviewState.Off;
            return;
        }

        State = CharacterVoicePreviewState.Stopping;
        RaiseNetworkEvent(new CharacterVoicePreviewStopEvent());
    }

    private void Send()
    {
        var now = _timing.RealTime;
        if (!Running || now < _nextSend)
            return;

        var start = !_startSent;
        if (!start && _wanted == _sent)
            return;

        _startSent = true;
        _sent = _wanted;
        _nextSend = now + SendInterval;
        RaiseNetworkEvent(new CharacterVoicePreviewRequestEvent(_sent.Voice, _sent.Species, _sent.SpeciesEffect, start));
    }

    private void OnStarted(CharacterVoicePreviewStartedEvent ev)
    {
        if (State != CharacterVoicePreviewState.Starting)
            return;

        State = CharacterVoicePreviewState.Listening;
        _end = _timing.CurTime + ev.Duration;
    }

    private void OnEnded(CharacterVoicePreviewEndedEvent ev)
    {
        State = CharacterVoicePreviewState.Off;
        LastEnd = ev.Reason;
        _forgetEnd = _timing.CurTime + EndDuration;
    }
}
