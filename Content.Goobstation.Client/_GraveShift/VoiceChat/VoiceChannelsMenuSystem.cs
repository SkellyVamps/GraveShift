// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT

using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// The client side of the Headset channels panel: opens its window when the worn headset is activated, sends the
/// channels the player picks, and keeps the listener counts fresh while the panel is on screen.
/// </summary>
public sealed partial class VoiceChannelsMenuSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    private static readonly TimeSpan RequestInterval = TimeSpan.FromSeconds(2);

    private VoiceChannelsWindow? _window;
    private TimeSpan _nextRequest;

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
        SubscribeLocalEvent<LocalPlayerAttachedEvent>(_ => ForgetCounts());
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => ForgetCounts());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CloseWindow();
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
