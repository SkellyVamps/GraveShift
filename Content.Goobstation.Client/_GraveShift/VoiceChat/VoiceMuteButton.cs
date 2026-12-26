// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Input;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// A small loudspeaker beside a channel that a ghost hears, struck through in red while the channel is muted.
/// </summary>
public sealed class VoiceMuteButton : Control
{
    public static readonly Vector2 ButtonSize = new(20, 16);

    private static readonly Color MutedColor = Color.FromHex("#E04545");

    private readonly string _channel;
    private bool _hovered;
    private bool _muted;

    public event Action? Pressed;

    public bool Muted
    {
        get => _muted;
        set
        {
            if (_muted == value)
                return;

            _muted = value;
            UpdateTooltip();
        }
    }

    public VoiceMuteButton(string channel)
    {
        _channel = channel;
        MouseFilter = MouseFilterMode.Stop;
        MinSize = ButtonSize;
        VerticalAlignment = VAlignment.Center;
        UpdateTooltip();
    }

    private void UpdateTooltip()
    {
        ToolTip = Loc.GetString(_muted ? "voice-channels-row-unmute" : "voice-channels-row-mute", ("channel", _channel));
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
        if (args.Function != EngineKeyFunctions.UIClick)
            return;

        Pressed?.Invoke();
        args.Handle();
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        if (_hovered)
            handle.DrawRect(new UIBox2(Vector2.Zero, PixelSize), VoiceChannelsControl.SelectedColor);

        var scale = UIScale;
        var center = (Vector2) PixelSize / 2f;
        var color = _muted ? Color.Gray : Color.White;

        // The box of the loudspeaker, and its cone in columns that grow to the right.
        handle.DrawRect(new UIBox2(center + new Vector2(-6f, -2f) * scale, center + new Vector2(-3f, 2f) * scale), color);
        for (var i = 0; i < 4; i++)
        {
            var half = 2f + i;
            handle.DrawRect(new UIBox2(center + new Vector2(-3f + i, -half) * scale, center + new Vector2(-2f + i, half) * scale), color);
        }

        if (_muted)
        {
            DrawThick(handle, center + new Vector2(-7f, 6f) * scale, center + new Vector2(6f, -6f) * scale, MutedColor);
            return;
        }

        DrawWave(handle, center, 3f, 2f, scale, color);
        DrawWave(handle, center, 6f, 4f, scale, color);
    }

    private static void DrawWave(DrawingHandleScreen handle, Vector2 center, float x, float height, float scale, Color color)
    {
        var middle = center + new Vector2(x + 1f, 0f) * scale;
        DrawThick(handle, center + new Vector2(x, -height) * scale, middle, color);
        DrawThick(handle, middle, center + new Vector2(x, height) * scale, color);
    }

    private static void DrawThick(DrawingHandleScreen handle, Vector2 from, Vector2 to, Color color)
    {
        handle.DrawLine(from, to, color);
        handle.DrawLine(from + Vector2.UnitX, to + Vector2.UnitX, color);
    }
}
