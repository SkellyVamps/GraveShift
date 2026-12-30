// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT

using System.Linq;
using System.Numerics;
using Content.Client.Stylesheets;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Shared.Input;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// One side of the panel: the primary channel or the secondary one, which is laid out as its mirror image.
/// </summary>
public sealed class VoiceChannelColumn : BoxContainer
{
    private static readonly VoiceEar[] PrimaryOrder = { VoiceEar.Left, VoiceEar.Both, VoiceEar.Right, VoiceEar.Off };
    private static readonly VoiceEar[] SecondaryOrder = { VoiceEar.Off, VoiceEar.Left, VoiceEar.Both, VoiceEar.Right };

    private readonly VoiceChannelsControl _owner;
    private readonly VoiceRadioSlot _slot;
    private readonly CVarDef<int> _earCVar;
    private readonly CVarDef<float> _volumeCVar;

    private readonly Label _title;
    private readonly Label _name;
    private readonly PanelContainer _swatch;
    private readonly TextureRect _icon;
    private readonly List<VoiceEarButton> _ears = new();
    private readonly BoxContainer _earBox;
    private readonly BoxContainer _rowBox;
    private readonly List<VoiceChannelRow> _rows = new();
    private readonly List<string> _shownTalk = new();
    private readonly List<string> _shownListen = new();
    private (string? Channel, bool Default, bool Down)? _shown;
    private VoicePanelUser _user;

    public readonly VoiceKeyRebindButton Key;
    public readonly Button Clear;
    public readonly VoiceVolumeBar Volume;

    /// <summary>
    /// The text that names the channel in use.
    /// </summary>
    public string? ChannelText => _name.Text;

    public string? TitleText => _title.Text;

    public IReadOnlyList<VoiceChannelRow> Rows => _rows;
    public IReadOnlyList<VoiceEarButton> Ears => _ears;
    public bool EarsVisible => _earBox.Visible;

    public VoiceChannelColumn(VoiceChannelsControl owner, VoiceRadioSlot slot)
    {
        _owner = owner;
        _slot = slot;
        var primary = slot == VoiceRadioSlot.Primary;
        _earCVar = primary ? GoobCVars.VoiceChatPrimaryEar : GoobCVars.VoiceChatSecondaryEar;
        _volumeCVar = primary ? GoobCVars.VoiceChatPrimaryVolume : GoobCVars.VoiceChatSecondaryVolume;

        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        SeparationOverride = 3;

        _title = new Label
        {
            Text = Loc.GetString(primary ? "voice-channels-primary" : "voice-channels-secondary"),
            StyleClasses = { StyleClass.LabelKeyText },
            VerticalAlignment = VAlignment.Center,
        };
        Key = new VoiceKeyRebindButton(owner.Input,
            primary ? ContentKeyFunctions.VoicePushToTalkRadio : ContentKeyFunctions.VoicePushToTalkRadio2)
        {
            Margin = new Thickness(4, 0),
            VerticalAlignment = VAlignment.Center,
        };

        _swatch = new PanelContainer
        {
            MinSize = new Vector2(10, 14),
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(2, 0),
        };
        _icon = VoiceChannelRow.CreateIcon();
        _icon.Visible = false;
        _name = new Label
        {
            VerticalAlignment = VAlignment.Center,
            // Labels ignore the mouse by default, which would hide the tooltip.
            MouseFilter = MouseFilterMode.Stop,
        };
        Clear = new Button
        {
            Text = "✖",
            StyleClasses = { StyleClass.ButtonSmall },
            ToolTip = Loc.GetString(primary ? "voice-channels-clear-primary" : "voice-channels-clear-secondary"),
            VerticalAlignment = VAlignment.Center,
        };
        Clear.OnPressed += _ => _owner.Tune(_slot, null);

        _earBox = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 3,
        };
        foreach (var ear in primary ? PrimaryOrder : SecondaryOrder)
        {
            var button = new VoiceEarButton(ear);
            button.Pressed += () => _owner.SetSetting(_earCVar, (int) ear);
            _ears.Add(button);
            _earBox.AddChild(button);
        }

        _rowBox = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 1,
        };

        AddChild(CreateLine(primary, _title, Key));
        AddChild(CreateLine(primary, _swatch, _icon, _name, Clear));
        AddChild(_earBox);
        AddChild(new PanelContainer
        {
            VerticalExpand = true,
            PanelOverride = new StyleBoxFlat { BackgroundColor = VoiceChannelsControl.PanelColor },
            Children =
            {
                new ScrollContainer
                {
                    HScrollEnabled = false,
                    VerticalExpand = true,
                    Children = { _rowBox },
                },
            },
        });

        Volume = new VoiceVolumeBar
        {
            MinWidth = 14,
            VerticalExpand = true,
            Margin = new Thickness(0, 58, 0, 0),
            ToolTip = Loc.GetString(primary ? "voice-channels-volume-primary" : "voice-channels-volume-secondary"),
        };
        Volume.ValueChanged += value => _owner.SetSetting(_volumeCVar, value);
    }

    /// <summary>
    /// Shows the state the server sent, or an empty column without a radio.
    /// </summary>
    public void Update(VoiceTuningComponent? tuning, VoicePanelUser user)
    {
        var primary = _slot == VoiceRadioSlot.Primary;
        var channel = primary ? tuning?.Primary : tuning?.Secondary;
        var menu = _owner.Menu;

        IReadOnlyList<string> talk = tuning != null ? tuning.Channels : Array.Empty<string>();
        IReadOnlyList<string> listen = tuning != null ? tuning.Listen : Array.Empty<string>();
        if (_user != user)
        {
            _user = user;
            UpdateUser();
            Rebuild(talk, listen);
        }
        else if (!_shownTalk.SequenceEqual(talk) || !_shownListen.SequenceEqual(listen))
            Rebuild(talk, listen);

        ShowChannel(channel,
            primary && user != VoicePanelUser.Ghost && tuning is { PrimaryChosen: false },
            channel != null && menu?.Unreachable.Contains(channel) == true);

        Clear.Visible = user != VoicePanelUser.Ghost && (primary ? tuning is { PrimaryChosen: true } : channel != null);

        var ear = VoiceChannels.ToEar(_owner.Cfg.GetCVar(_earCVar));
        foreach (var button in _ears)
        {
            button.Selected = button.Ear == ear;
        }

        Volume.Disabled = _earBox.Visible && ear == VoiceEar.Off;
        if (!Volume.Grabbed)
            Volume.Value = _owner.Cfg.GetCVar(_volumeCVar);

        Key.UpdateText();

        foreach (var row in _rows)
        {
            row.Selected = row.Channel == channel;
            row.Reachable = menu?.Unreachable.Contains(row.Channel) != true;
            row.Count = menu?.Counts is { } counts ? counts.GetValueOrDefault(row.Channel) : null;
            row.Muted = user != VoicePanelUser.Living && _owner.IsMuted(row.Channel);
        }
    }

    private void UpdateUser()
    {
        var primary = _slot == VoiceRadioSlot.Primary;
        _title.Text = Loc.GetString(_user == VoicePanelUser.Ghost ? "voice-channels-ghost-talk"
            : primary ? "voice-channels-primary"
            : "voice-channels-secondary");
        _earBox.Visible = _user != VoicePanelUser.Ghost; // it hears everything in both ears

        if (primary)
            Clear.ToolTip = Loc.GetString(_user == VoicePanelUser.Living ? "voice-channels-clear-primary" : "voice-channels-clear-primary-ghost");
    }

    private static BoxContainer CreateLine(bool primary, params Control[] controls)
    {
        var line = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalAlignment = primary ? HAlignment.Left : HAlignment.Right,
            SeparationOverride = 4,
        };

        foreach (var control in primary ? controls : Enumerable.Reverse(controls))
        {
            line.AddChild(control);
        }

        return line;
    }

    private void ShowChannel(string? channel, bool isDefault, bool down)
    {
        if (_shown == (channel, isDefault, down))
            return;

        _shown = (channel, isDefault, down);
        if (channel == null)
        {
            _name.Text = Loc.GetString("voice-channels-none");
            _name.FontColorOverride = Color.Gray;
            _name.ToolTip = null;
            _swatch.Visible = false;
            _icon.Visible = false;
            return;
        }

        var info = _owner.GetInfo(channel);
        _name.Text = isDefault ? Loc.GetString("voice-channels-default", ("channel", info.Name)) : info.Name;
        _name.FontColorOverride = down ? Color.Gray : Color.White;
        _name.ToolTip = down ? Loc.GetString("voice-channels-unreachable") : null;

        var icon = _owner.GetIcon(info.Icon);
        _icon.Texture = icon;
        _icon.Visible = icon != null;
        _icon.ModulateSelfOverride = down ? Color.Gray : null;
        _swatch.PanelOverride = new StyleBoxFlat { BackgroundColor = down ? Color.Gray : info.Color };
        _swatch.Visible = icon == null;
    }

    private void Rebuild(IReadOnlyList<string> talk, IReadOnlyList<string> listen)
    {
        _shownTalk.Clear();
        _shownTalk.AddRange(talk);
        _shownListen.Clear();
        _shownListen.AddRange(listen);

        _rowBox.RemoveAllChildren();
        _rows.Clear();

        foreach (var id in talk)
        {
            AddRow(id, true);
        }

        foreach (var id in listen)
        {
            AddRow(id, false);
        }
    }

    private void AddRow(string channel, bool canTalk)
    {
        var info = _owner.GetInfo(channel);
        var icon = _owner.GetIcon(info.Icon);
        if (_user != VoicePanelUser.Living)
        {
            AddGhostRow(channel, info, icon, canTalk);
            return;
        }

        var row = new VoiceChannelRow(channel, info, icon, canTalk);
        row.Picked += () => _owner.Tune(_slot, channel);
        _rows.Add(row);
        _rowBox.AddChild(row);
    }

    // A ghost hears every channel in the list, so each radio channel can be muted. Only an admin ghost has a choice of
    // channels to talk on.
    private void AddGhostRow(string channel, VoiceChannelInfo info, Texture? icon, bool canTalk)
    {
        var choice = _user == VoicePanelUser.AdminGhost;
        var tooltip = Loc.GetString(choice ? "voice-channels-row-ghost-pick"
            : canTalk ? "voice-channels-row-ghost-dead"
            : "voice-channels-row-ghost-listen",
            ("channel", info.Name));

        VoiceMuteButton? mute = null;
        if (channel == VoiceChannels.Dead || !info.VoiceOnly)
        {
            mute = new VoiceMuteButton(info.Name);
            mute.Pressed += () => _owner.ToggleMuted(channel);
        }

        var row = new VoiceChannelRow(channel, info, icon, canTalk, tooltip, choice, true, mute);
        row.Picked += () => _owner.Tune(_slot, channel);
        _rows.Add(row);
        _rowBox.AddChild(row);
    }
}
