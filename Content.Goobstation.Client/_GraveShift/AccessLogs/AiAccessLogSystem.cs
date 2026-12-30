// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared._GraveShift.AccessLogs;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Goobstation.Client._GraveShift.AccessLogs;

/// <summary>
/// Shows the station AI the access log it asked for. The next device's log takes the place of the last one.
/// </summary>
public sealed partial class AiAccessLogSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Rsi(new ResPath("/Textures/_GraveShift/Interface/Actions/ai_access_log.rsi"), "access_log");

    private AiAccessLogWindow? _window;

    public AiAccessLogWindow? Window => _window is { IsOpen: true } ? _window : null;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<AiAccessLogEvent>(OnLog);
        SubscribeLocalEvent<AccessReaderComponent, GetStationAiRadialEvent>(OnGetRadial);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => CloseWindow());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        CloseWindow();
    }

    private void OnGetRadial(Entity<AccessReaderComponent> ent, ref GetStationAiRadialEvent args)
    {
        if (!_access.ChecksIds(ent))
            return;

        args.Actions.Add(new StationAiRadial
        {
            Sprite = Icon,
            Tooltip = Loc.GetString("ai-access-log-verb"),
            Event = new StationAiReadAccessLogEvent(),
            Order = 4,
        });
    }

    private void OnLog(AiAccessLogEvent ev)
    {
        if (Window == null)
        {
            _window = new AiAccessLogWindow();
            _window.FaxPressed += machine => RaiseNetworkEvent(new AiFaxAccessLogEvent(machine));
            _window.OpenCentered();
        }

        _window!.Show(ev.Device, ev.Records, ev.Faxes);
        _window.MoveToFront();
    }

    private void CloseWindow()
    {
        _window?.Close();
        _window = null;
    }
}
