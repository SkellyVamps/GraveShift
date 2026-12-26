// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Stylesheets;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// The switch in the panel of an admin ghost for the name that people see beside its voice on channels. It shows the
/// choice that the server last sent.
/// </summary>
public sealed partial class VoiceGhostNameControl : PanelContainer
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlayerManager _player = default!;

    private readonly Dictionary<VoiceGhostName, Button> _buttons = new();

    public event Action<VoiceGhostName>? NamePicked;

    public IReadOnlyDictionary<VoiceGhostName, Button> Buttons => _buttons;

    public VoiceGhostNameControl()
    {
        IoCManager.InjectDependencies(this);
        HorizontalExpand = true;
        Visible = false;
        PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = VoiceChannelsControl.PanelColor,
            ContentMarginLeftOverride = 6,
            ContentMarginRightOverride = 6,
            ContentMarginTopOverride = 4,
            ContentMarginBottomOverride = 4,
        };

        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        row.AddChild(new Label
        {
            Text = Loc.GetString("voice-ghost-name-title"),
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        });
        AddButton(row, VoiceGhostName.Own, "voice-ghost-name-own", StyleClass.ButtonOpenRight);
        AddButton(row, VoiceGhostName.Account, "voice-ghost-name-account", StyleClass.ButtonOpenBoth);
        AddButton(row, VoiceGhostName.CentralCommand, "voice-ghost-name-central-command", StyleClass.ButtonOpenLeft);
        AddChild(row);
    }

    private void AddButton(BoxContainer row, VoiceGhostName name, string text, string style)
    {
        var button = new Button
        {
            Text = Loc.GetString(text),
            ToggleMode = true,
            HorizontalExpand = true,
            StyleClasses = { style },
        };
        button.OnPressed += _ => NamePicked?.Invoke(name);
        _buttons[name] = button;
        row.AddChild(button);
    }

    /// <summary>
    /// Shows the choice in use, or nothing for anyone but an admin ghost.
    /// </summary>
    public void Update(VoiceTuningComponent? tuning)
    {
        Visible = tuning != null;
        if (tuning == null)
            return;

        foreach (var (name, button) in _buttons)
        {
            button.Pressed = name == tuning.GhostName;
            VoiceChannelsControl.SetToolTip(button, Loc.GetString("voice-ghost-name-tooltip", ("name", GetShown(name))));
        }
    }

    private string GetShown(VoiceGhostName name)
    {
        return name switch
        {
            VoiceGhostName.Account => _player.LocalSession?.Name ?? string.Empty,
            VoiceGhostName.CentralCommand => Loc.GetString("voice-ghost-name-central-command"),
            _ => _entMan.TryGetComponent(_player.LocalEntity, out MetaDataComponent? meta) ? meta.EntityName : string.Empty,
        };
    }
}
