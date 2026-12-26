// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT

using Content.Client.Actions;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Shared.Actions.Components;
using Content.Shared.Ghost.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Client.Player;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// The client side of the Headset channels panel: opens its window when the worn headset is activated, sends the
/// channels the player picks, and keeps the listener counts fresh while the panel is on screen. Cyborgs, the station
/// AI and ghosts have no headset to activate, so they get an action button for it.
/// </summary>
public sealed partial class VoiceChannelsMenuSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private ActionsSystem _actions = default!;

    public static readonly EntProtoId ActionPrototype = "ActionVoiceChannels";
    public static readonly EntProtoId GhostActionPrototype = "ActionVoiceChannelsGhost";

    private static readonly TimeSpan RequestInterval = TimeSpan.FromSeconds(2);

    private VoiceChannelsWindow? _window;
    private TimeSpan _nextRequest;
    private EntityUid? _action;
    private EntityUid _actionBody;

    /// <summary>
    /// The action button, while there is one.
    /// </summary>
    public EntityUid? Action => _action;

    /// <summary>
    /// How many people are on each channel. Null until the server has said.
    /// </summary>
    public Dictionary<string, int>? Counts { get; private set; }

    /// <summary>
    /// The player's channels without working telecommunications.
    /// </summary>
    public readonly HashSet<string> Unreachable = new();

    public VoiceChannelsWindow? Window => _window is { IsOpen: true } ? _window : null;

    public bool WindowOpen => Window != null;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<VoiceChannelsOpenEvent>(_ => OpenWindow());
        SubscribeNetworkEvent<VoiceChannelCountsEvent>(OnCounts);
        SubscribeLocalEvent<VoiceTuningComponent, VoiceChannelsActionEvent>(OnAction);
        SubscribeLocalEvent<LocalPlayerAttachedEvent>(_ => ForgetCounts());
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => ForgetCounts());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CloseWindow();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        UpdateAction();
    }

    private void OnAction(Entity<VoiceTuningComponent> ent, ref VoiceChannelsActionEvent args)
    {
        if (args.Handled || ent.Owner != _player.LocalEntity)
            return;

        args.Handled = true;
        if (WindowOpen)
            CloseWindow();
        else
            OpenWindow();
    }

    private void UpdateAction()
    {
        var body = _player.LocalEntity;
        var available = NeedsAction(body);
        if (_action is { } action && (!available || _actionBody != body || TerminatingOrDeleted(action)))
        {
            _action = null;
            if (!TerminatingOrDeleted(action))
            {
                _actions.RemoveAction(action);
                Del(action);
            }
        }

        if (!available || _action != null || body is not { } uid)
            return;

        var added = Spawn(HasComp<GhostComponent>(uid) ? GhostActionPrototype : ActionPrototype);
        if (!_actions.AddActionDirect(uid, added))
        {
            Del(added);
            return;
        }

        _action = added;
        _actionBody = uid;
    }

    private bool NeedsAction(EntityUid? body)
    {
        return TryComp<VoiceTuningComponent>(body, out var tuning) &&
               (tuning.Channels.Count > 0 || tuning.Listen.Count > 0) &&
               (HasComp<BorgChassisComponent>(body) || HasComp<StationAiHeldComponent>(body) || HasComp<GhostComponent>(body)) &&
               HasComp<ActionsComponent>(body);
    }

    /// <summary>
    /// Opens the window, or brings it to the front.
    /// </summary>
    public void OpenWindow()
    {
        if (Window is { } open)
        {
            open.MoveToFront();
            return;
        }

        _window = new VoiceChannelsWindow();
        _window.OpenCentered();
    }

    public void CloseWindow()
    {
        _window?.Close();
        _window = null;
    }

    public void Tune(VoiceRadioSlot slot, string? channel)
    {
        RaiseNetworkEvent(new VoiceTuneEvent(slot, channel));
    }

    public void PickGhostName(VoiceGhostName name)
    {
        RaiseNetworkEvent(new VoiceGhostNameEvent(name));
    }

    /// <summary>
    /// Called every frame by a panel on screen. Asks the server for the counts now and then.
    /// </summary>
    public void WantCounts()
    {
        var now = _timing.RealTime;
        if (now < _nextRequest)
            return;

        _nextRequest = now + RequestInterval;
        RaiseNetworkEvent(new VoiceChannelCountsRequestEvent());
    }

    private void OnCounts(VoiceChannelCountsEvent ev)
    {
        Counts = ev.Counts;
        Unreachable.Clear();
        Unreachable.UnionWith(ev.Unreachable);
    }

    // Another body can have another radio.
    private void ForgetCounts()
    {
        Counts = null;
        Unreachable.Clear();
        _nextRequest = TimeSpan.Zero;
    }
}
