// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared._GraveShift.AccessLogs;
using Robust.Shared.Player;

namespace Content.Goobstation.Client._GraveShift.AccessLogs;

/// <summary>
/// Shows the station AI the access log it asked for. The next device's log takes the place of the last one.
/// </summary>
public sealed partial class AiAccessLogSystem : EntitySystem
{
    private AiAccessLogWindow? _window;

    public AiAccessLogWindow? Window => _window is { IsOpen: true } ? _window : null;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<AiAccessLogEvent>(OnLog);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => CloseWindow());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CloseWindow();
    }

    private void OnLog(AiAccessLogEvent ev)
    {
        if (Window == null)
        {
            _window = new AiAccessLogWindow();
            _window.OpenCentered();
        }

        _window!.Show(ev.Device, ev.Records);
        _window.MoveToFront();
    }

    private void CloseWindow()
    {
        _window?.Close();
        _window = null;
    }
}
