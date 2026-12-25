// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT

using System.Numerics;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Input;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// A headphones button for the ear a channel is heard in, with sound waves on that side, or struck through for off.
/// </summary>
public sealed class VoiceEarButton : Control
{
    private bool _hovered;

    public readonly VoiceEar Ear;
    public bool Selected;

    public event Action? Pressed;

    public VoiceEarButton(VoiceEar ear)
    {
        Ear = ear;
        MouseFilter = MouseFilterMode.Stop;
        MinSize = new Vector2(34, 24);
        HorizontalExpand = true;
        ToolTip = Loc.GetString(ear switch
        {
            VoiceEar.Left => "voice-channels-ear-left",
            VoiceEar.Right => "voice-channels-ear-right",
            VoiceEar.Off => "voice-channels-ear-off",
            _ => "voice-channels-ear-both",
        });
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

        var background = Selected ? VoiceChannelsControl.SelectedColor
            : _hovered ? VoiceChannelsControl.RowHoverColor
            : VoiceChannelsControl.PanelColor;
        handle.DrawRect(new UIBox2(Vector2.Zero, PixelSize), background);

        var scale = UIScale * 1.25f;
        var center = (Vector2) PixelSize / 2f;

        // The band: a half circle over the head.
        var radius = 6f * scale;
        var head = center + new Vector2(0, 1f * scale);
        var previous = head + new Vector2(-radius, 0);
        for (var i = 1; i <= 12; i++)
        {
            var angle = MathF.PI + MathF.PI * i / 12f;
            var point = head + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
            DrawThick(handle, previous, point);
            previous = point;
        }

        var cup = new Vector2(2.5f, 5f) * scale;
        var left = head + new Vector2(-radius, 2f * scale);
        var right = head + new Vector2(radius, 2f * scale);
        handle.DrawRect(new UIBox2(left - cup / 2f, left + cup / 2f), Color.White);
        handle.DrawRect(new UIBox2(right - cup / 2f, right + cup / 2f), Color.White);

        if (Ear is VoiceEar.Left or VoiceEar.Both)
            DrawWave(handle, left, -1, scale);
        if (Ear is VoiceEar.Right or VoiceEar.Both)
            DrawWave(handle, right, 1, scale);
        if (Ear == VoiceEar.Off)
            DrawThick(handle, center + new Vector2(-6, 6) * scale, center + new Vector2(6, -6) * scale);
    }

    private static void DrawWave(DrawingHandleScreen handle, Vector2 cup, int side, float scale)
    {
        var x = cup.X + side * 4f * scale;
        var middle = new Vector2(x + side * 1.5f * scale, cup.Y);
        DrawThick(handle, new Vector2(x, cup.Y - 3f * scale), middle);
        DrawThick(handle, middle, new Vector2(x, cup.Y + 3f * scale));
    }

    private static void DrawThick(DrawingHandleScreen handle, Vector2 from, Vector2 to)
    {
        handle.DrawLine(from, to, Color.White);
        handle.DrawLine(from + Vector2.UnitX, to + Vector2.UnitX, Color.White);
    }
}
