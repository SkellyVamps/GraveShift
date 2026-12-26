using Content.Client.UserInterface.Systems.Info; // GraveShift
using Content.Goobstation.Common._GraveShift.Roleplay; // GraveShift
using Content.Shared.GameTicking;
using Robust.Client.UserInterface; // GraveShift
using Robust.Shared.Configuration;
using Content.Goobstation.Common.CCVar;

namespace Content.Goobstation.Client.RoundEnd;

public sealed partial class NoEorgPopupSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IUserInterfaceManager _ui = default!; // GraveShift

    private NoEorgPopup? _window;
    private bool _eorgPopup;
    private int _neededTime;
    private string _lastShown = "";

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, GoobCVars.RoundEndNoEorgPopup, val => _eorgPopup = val, true);
        Subs.CVar(_cfg, GoobCVars.AskRoundEndNoEorgPopup, val => _neededTime = val, true);
        Subs.CVar(_cfg, GoobCVars.LastReadRoundEndNoEorgPopup, val => _lastShown = val, true);

        SubscribeNetworkEvent<RoundEndMessageEvent>(OnRoundEnd);
    }

    private void OnRoundEnd(RoundEndMessageEvent ev)
    {
        if (!_eorgPopup)
            return;

        // GraveShift - the rule it names only applies at medium roleplay
        if (_ui.GetUIController<InfoUIController>().RoleplayLevel is { Level: RoleplayLevel.Light })
            return;

        var now = DateTime.UtcNow;

        if (!string.IsNullOrEmpty(_lastShown))
        {
            if (DateTime.TryParse(_lastShown, out var lastShownDate))
            {
                var timeSinceLastShown = (int) (now - lastShownDate).TotalDays;

                if (timeSinceLastShown < _neededTime)
                    return;
            }
        }

        OpenNoEorgPopup();
    }

    private void OpenNoEorgPopup()
    {
        if (_window != null)
            return;

        _window = new NoEorgPopup();
        _window.OpenCentered();
        _window.OnClose += () => _window = null;
    }
}
