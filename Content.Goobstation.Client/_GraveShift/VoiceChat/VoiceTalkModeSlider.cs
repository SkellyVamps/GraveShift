// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT

using System.Numerics;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// Picks the talking mode: a slider with the three words written in its bar, and a see-through knob over the chosen one.
/// </summary>
public sealed partial class VoiceTalkModeSlider : Slider
{
    [Dependency] private IConfigurationManager _cfg = default!;

    private static readonly Color Unselected = Color.FromHex("#8A8A96");
    private static readonly VoiceTalkMode[] Modes = { VoiceTalkMode.Whisper, VoiceTalkMode.Talk, VoiceTalkMode.Shout };

    private readonly Label[] _labels = new Label[Modes.Length];
    private VoiceTalkMode? _shown;
    private int _tooltipIndex = -1;

    /// <summary>
    /// Raised when the player moves the slider.
    /// </summary>
    public event Action<VoiceTalkMode>? ModeChosen;

    public VoiceTalkModeSlider()
    {
        IoCManager.InjectDependencies(this);

        MinValue = 0;
        MaxValue = Modes.Length - 1;
        Rounded = true;
        MinHeight = 22;

        FillStyleBoxOverride = new StyleBoxEmpty();
        BackgroundStyleBoxOverride = new StyleBoxFlat
        {
            BackgroundColor = Color.FromHex("#0A0A0D"),
            BorderColor = Color.FromHex("#3E3E46"),
            BorderThickness = new Thickness(1),
        };
        _grabber.Modulate = Color.White.WithAlpha(0.45f);

        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            MouseFilter = MouseFilterMode.Ignore,
        };
        for (var i = 0; i < Modes.Length; i++)
        {
            _labels[i] = new Label
            {
                Text = Loc.GetString(Modes[i] switch
                {
                    VoiceTalkMode.Whisper => "voice-mode-whisper",
                    VoiceTalkMode.Shout => "voice-mode-shout",
                    _ => "voice-mode-talk",
                }),
                HorizontalExpand = true,
                Align = Label.AlignMode.Center,
                VAlign = Label.VAlignMode.Center,
                MouseFilter = MouseFilterMode.Ignore,
                ClipText = true,
                FontColorOverride = Unselected,
            };
            row.AddChild(_labels[i]);
        }

        // Over the knob, so that it does not dim the chosen word.
        _grabber.Parent!.AddChild(row);
        LayoutContainer.SetAnchorPreset(row, LayoutContainer.LayoutPreset.Wide);

        OnValueChanged += _ => ModeChosen?.Invoke(Modes[Math.Clamp((int) MathF.Round(Value), 0, Modes.Length - 1)]);
    }

    /// <summary>
    /// Shows the mode in use, which the key can change too.
    /// </summary>
    public void SetMode(VoiceTalkMode mode)
    {
        var index = Array.IndexOf(Modes, mode);
        if (!Grabbed && (int) MathF.Round(Value) != index)
            SetValueWithoutEvent(index);

        if (_shown == mode)
            return;

        _shown = mode;
        for (var i = 0; i < _labels.Length; i++)
        {
            _labels[i].FontColorOverride = i == index ? VoiceTalkModes.GetColor(mode) : Unselected;
        }
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);

        // One bar with three words: describe the one under the mouse.
        var index = Math.Clamp((int) (args.RelativePosition.X / Math.Max(1f, Size.X) * Modes.Length), 0, Modes.Length - 1);
        if (index == _tooltipIndex)
            return;

        _tooltipIndex = index;
        HideTooltip();
        var range = VoiceTalkModes.GetRange(Modes[index],
            _cfg.GetCVar(GoobCVars.VoiceChatWhisperRange),
            _cfg.GetCVar(GoobCVars.VoiceChatRange),
            _cfg.GetCVar(GoobCVars.VoiceChatShoutRange));
        ToolTip = Loc.GetString("voice-channels-mode-tooltip", ("mode", _labels[index].Text ?? string.Empty), ("range", range));
    }

    protected override void Resized()
    {
        // A third of the bar, so that at each stop the knob covers exactly one word.
        _grabber.MinWidth = Width / Modes.Length;
        _grabber.Measure(Vector2Helpers.Infinity);
        base.Resized();
    }
}
