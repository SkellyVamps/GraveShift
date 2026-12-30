// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT

using System.Numerics;
using Content.Client.Stylesheets;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// A channel in the panel's list: its colour, icon and name, and how many people are on it. A click puts it in this
/// side's slot. A channel without telecommunications is grey, with a broken link in place of the number. For ghosts there is
/// also a button to mute it.
/// </summary>
public sealed class VoiceChannelRow : Control
{
    private readonly bool _canTalk;
    private readonly string _name;
    private readonly string? _tooltip;
    private readonly bool _pickable;
    private readonly Label _label;
    private readonly Label _count;
    private readonly BrokenLinkIcon _broken;
    private readonly Control _marker;
    private readonly Color _color;
    private bool _hovered;
    private bool _reachable = true;
    private bool _muted;

    public readonly string Channel;
    public bool Selected;

    /// <summary>
    /// The button that mutes the channel, if it can be muted here by itself.
    /// </summary>
    public readonly VoiceMuteButton? Mute;

    public event Action? Picked;

    public bool Reachable
    {
        get => _reachable;
        set
        {
            if (_reachable == value)
                return;

            _reachable = value;
            _count.Visible = value;
            _broken.Visible = !value;
            UpdateLabel();
            _marker.ModulateSelfOverride = value ? null : Color.Gray;
            ToolTip = value ? GetTooltip() : Loc.GetString("voice-channels-unreachable");
        }
    }

    /// <summary>
    /// Whether the player has muted the channel, or the radio channel it belongs to.
    /// </summary>
    public bool Muted
    {
        get => _muted;
        set
        {
            if (_muted == value)
                return;

            _muted = value;
            UpdateLabel();
            if (Mute != null)
                Mute.Muted = value;
        }
    }

    /// <summary>
    /// How many people are on the channel. Null until the server has said.
    /// </summary>
    public int? Count
    {
        set
        {
            var text = value?.ToString() ?? "-";
            if (_count.Text != text)
                _count.Text = text;
        }
    }

    public string? CountText => _count.Text;

    /// <param name="tooltip">In place of the text about a headset.</param>
    /// <param name="pickable">Whether a click does anything.</param>
    /// <param name="mutable">Leaves room for <paramref name="mute"/>, so that the numbers line up without one.</param>
    public VoiceChannelRow(
        string channel,
        VoiceChannelInfo info,
        Texture? icon,
        bool canTalk,
        string? tooltip = null,
        bool pickable = true,
        bool mutable = false,
        VoiceMuteButton? mute = null)
    {
        Mute = mute;
        _tooltip = tooltip;
        _pickable = pickable;
        Channel = channel;
        _canTalk = canTalk;
        _name = info.Name;
        _color = info.Color;
        MouseFilter = MouseFilterMode.Stop;
        MinHeight = 18;
        ToolTip = GetTooltip();

        var marker = CreateIcon();
        marker.Texture = icon;
        _marker = marker;

        _label = new Label
        {
            Text = _name,
            ClipText = true,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
            FontColorOverride = canTalk ? Color.White : Color.Gray,
        };

        _count = new Label
        {
            Text = "-",
            StyleClasses = { StyleClass.LabelSubText },
            MinWidth = 18,
            Align = Label.AlignMode.Right,
            VerticalAlignment = VAlignment.Center,
        };

        _broken = new BrokenLinkIcon
        {
            MinSize = new Vector2(22, 16),
            VerticalAlignment = VAlignment.Center,
            Visible = false,
        };

        var line = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 4,
            // Leaves room for the colour strip on the left edge.
            Margin = new Thickness(6, 1, 5, 1),
            Children = { _marker, _label },
        };
        if (mutable)
            line.AddChild((Control?) mute ?? new Control { MinSize = VoiceMuteButton.ButtonSize });

        line.AddChild(_count);
        line.AddChild(_broken);
        AddChild(line);
    }

    /// <summary>
    /// A place for a channel's icon. The icons are only 8 or 10 pixels wide, so they are drawn larger.
    /// </summary>
    internal static TextureRect CreateIcon()
    {
        return new TextureRect
        {
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            SetSize = new Vector2(16, 16),
            VerticalAlignment = VAlignment.Center,
        };
    }

    private void UpdateLabel()
    {
        _label.FontColorOverride = _reachable && _canTalk && !_muted ? Color.White : Color.Gray;
    }

    private string GetTooltip()
    {
        return _tooltip ?? Loc.GetString(_canTalk ? "voice-channels-row-tooltip" : "voice-channels-row-listen-only", ("channel", _name));
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var color = Selected ? VoiceChannelsControl.SelectedColor
            : _hovered && _pickable ? VoiceChannelsControl.RowHoverColor
            : VoiceChannelsControl.RowColor;
        handle.DrawRect(new UIBox2(Vector2.Zero, PixelSize), color);
        handle.DrawRect(new UIBox2(0, 0, 3 * UIScale, PixelSize.Y), _reachable ? _color : Color.Gray);
    }

    protected override void MouseEntered()
    {
        base.MouseEntered();
        _hovered = true;
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        _hovered = false;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (!_pickable || args.Function != EngineKeyFunctions.UIClick)
            return;

        Picked?.Invoke();
        args.Handle();
    }

    /// <summary>
    /// A chain link broken in two.
    /// </summary>
    private sealed class BrokenLinkIcon : Control
    {
        private static readonly Color LinkColor = Color.FromHex("#E04545");

        public BrokenLinkIcon()
        {
            ToolTip = Loc.GetString("voice-channels-unreachable");
            MouseFilter = MouseFilterMode.Pass;
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);

            var scale = UIScale * 1.35f;
            var center = (Vector2) PixelSize / 2f;

            // Two half links, tilted and pulled apart.
            DrawLink(handle, center + new Vector2(-4.5f, 1.5f) * scale, scale, -1);
            DrawLink(handle, center + new Vector2(4.5f, -1.5f) * scale, scale, 1);

            // Sparks in the gap.
            handle.DrawLine(center + new Vector2(-1, -4) * scale, center + new Vector2(0, -2) * scale, LinkColor);
            handle.DrawLine(center + new Vector2(1, 4) * scale, center + new Vector2(0, 2) * scale, LinkColor);
        }

        /// <summary>
        /// A U-shaped half of a chain link, open towards the gap: to the right for side -1.
        /// </summary>
        private static void DrawLink(DrawingHandleScreen handle, Vector2 at, float scale, int side)
        {
            var width = 4f * scale;
            var height = 2.5f * scale;
            var back = at.X + side * width / 2f;
            var open = at.X - side * width / 2f;

            for (var i = 0; i < 2; i++)
            {
                handle.DrawLine(new Vector2(open, at.Y - height + i), new Vector2(back, at.Y - height + i), LinkColor);
                handle.DrawLine(new Vector2(open, at.Y + height + i), new Vector2(back, at.Y + height + i), LinkColor);
                handle.DrawLine(new Vector2(back + side * i, at.Y - height), new Vector2(back + side * i, at.Y + height), LinkColor);
            }
        }
    }
}
