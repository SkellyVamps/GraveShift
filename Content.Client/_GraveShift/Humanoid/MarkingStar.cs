// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.CCVar;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client._GraveShift.Humanoid;

/// <summary>
/// The star beside a marking. Favourites stand further up in the list, but only when it is filled the next time: nothing moves under
/// the mouse.
/// </summary>
public sealed class MarkingStar : Button
{
    private static readonly Color On = Color.Gold;
    private static readonly Color Off = Color.FromHex("#6A6A70");

    [Dependency] private readonly IConfigurationManager _config = default!;

    private readonly string _marking;

    public MarkingStar(string marking)
    {
        IoCManager.InjectDependencies(this);

        _marking = marking;
        ToggleMode = true;
        Text = "★";
        MinWidth = 32;
        VerticalExpand = true;
        OnToggled += args => MarkingFavourites.Set(_marking, args.Pressed);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();

        // Another window may be open, too.
        _config.OnValueChanged(GoobCVars.MarkingFavourites, Show, true);
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();

        _config.UnsubValueChanged(GoobCVars.MarkingFavourites, Show);
    }

    private void Show(string _)
    {
        Pressed = MarkingFavourites.Get().Contains(_marking);
        Label.FontColorOverride = Pressed ? On : Off;
        ToolTip = Loc.GetString(Pressed ? "markings-favourite-remove" : "markings-favourite-add");
    }
}
