// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Client.VoiceChat;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.Shared.Input;
using Robust.Client.Input;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// The talking mode on the chat bar, in the mode's colour. It only shows the mode; the key changes it.
/// </summary>
public sealed partial class VoiceModeLabel : Label
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IEntitySystemManager _systems = default!;
    [Dependency] private VoiceChatManager _voice = default!;

    public VoiceModeLabel()
    {
        IoCManager.InjectDependencies(this);

        // Wide enough for the longest text, so the chat bar does not shift when the mode changes.
        MinWidth = 80;
        Align = AlignMode.Center;
        VAlign = VAlignMode.Center;
        // Labels ignore the mouse by default, which would hide the tooltip.
        MouseFilter = MouseFilterMode.Stop;

        UpdateState();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _cfg.OnValueChanged(GoobCVars.VoiceChatEnabled, OnEnabledChanged, true);
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _cfg.UnsubValueChanged(GoobCVars.VoiceChatEnabled, OnEnabledChanged);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        UpdateState();
    }

    private void UpdateState()
    {
        var mode = _voice.TalkMode;
        var megaphone = _systems.TryGetEntitySystem<VoiceChatSystem>(out var system) &&
                        (system.Self.Flags & VoiceSelfFlags.Megaphone) != 0 &&
                        system.Self.Activity > 0f;
        if (megaphone)
            mode = VoiceTalkMode.Shout;

        var text = Loc.GetString(megaphone
            ? "voice-loudness-megaphone"
            : mode switch
            {
                VoiceTalkMode.Whisper => "voice-mode-whisper",
                VoiceTalkMode.Shout => "voice-mode-shout",
                _ => "voice-mode-talk",
            });
        if (Text != text)
            Text = text;

        FontColorOverride = VoiceTalkModes.GetColor(mode);

        var range = VoiceTalkModes.GetRange(mode,
            _cfg.GetCVar(GoobCVars.VoiceChatWhisperRange),
            _cfg.GetCVar(GoobCVars.VoiceChatRange),
            _cfg.GetCVar(GoobCVars.VoiceChatShoutRange));
        var tooltip = Loc.GetString("voice-mode-tooltip",
            ("range", range),
            ("key", _input.GetKeyFunctionButtonString(ContentKeyFunctions.VoiceCycleMode)));
        if (ToolTip != tooltip)
            ToolTip = tooltip;
    }

    private void OnEnabledChanged(bool enabled)
    {
        Visible = enabled;
    }
}
