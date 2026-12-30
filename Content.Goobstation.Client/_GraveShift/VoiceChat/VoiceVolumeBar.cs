// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT

using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Input;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// A vertical volume bar from 0 to 2, with normal volume in the middle.
/// </summary>
public sealed class VoiceVolumeBar : Control
{
    private static readonly Color DisabledColor = Color.FromHex("#3A3A44");
    private static readonly Color KnobColor = Color.FromHex("#D8D8D8");

    private float _value = 1f;

    public bool Disabled;

    public bool Grabbed { get; private set; }

    public float Value
    {
        get => _value;
        set => _value = Math.Clamp(value, 0f, 2f);
    }

    /// <summary>
    /// Raised when the player moves the bar.
    /// </summary>
    public event Action<float>? ValueChanged;

    public VoiceVolumeBar()
    {
        MouseFilter = MouseFilterMode.Stop;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (args.Function != EngineKeyFunctions.UIClick || Disabled)
            return;

        Grabbed = true;
        SetFrom(args.RelativePosition.Y);
        args.Handle();
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function == EngineKeyFunctions.UIClick)
            Grabbed = false;
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (Grabbed)
            SetFrom(args.RelativePosition.Y);
    }

    private void SetFrom(float y)
    {
        var value = 2f * (1f - Math.Clamp(y / Math.Max(1f, Size.Y), 0f, 1f));
        // Snap to normal near the middle, so that it is easy to get back to.
        if (MathF.Abs(value - 1f) < 0.06f)
            value = 1f;

        Value = value;
        ValueChanged?.Invoke(Value);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var size = (Vector2) PixelSize;
        var half = 2f * UIScale;
        var x = size.X / 2f;
        var y = size.Y * (1f - _value / 2f);
        handle.DrawRect(new UIBox2(x - half, 0, x + half, size.Y), VoiceChannelsControl.PanelColor);
        handle.DrawRect(new UIBox2(x - half, y, x + half, size.Y), Disabled ? DisabledColor : VoiceChannelsControl.SelectedColor);

        // The mark for normal volume.
        handle.DrawRect(new UIBox2(0, size.Y / 2f, size.X * 0.25f, size.Y / 2f + UIScale), Color.Gray);

        var knob = 4f * UIScale;
        handle.DrawRect(new UIBox2(0, y - knob, size.X, y + knob), Disabled ? Color.Gray : KnobColor);
    }
}
