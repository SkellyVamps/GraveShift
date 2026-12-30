// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT

using Content.Client.Stylesheets;
using Content.Goobstation.Client.News.UI;
using Content.Goobstation.Client.VoiceChat;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Shared.Ghost.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// Who the panel is for, which decides what it offers.
/// </summary>
public enum VoicePanelUser : byte
{
    Living,
    Ghost,
    AdminGhost,
}

/// <summary>
/// The Headset channels panel: a primary and a secondary voice channel side by side, each with its own push-to-talk
/// key, the ear it is heard in, its volume, and the list of channels to pick from. Shown by the PDA program and in the
/// window that the worn headset opens. It shows the player's own channels as the server last sent them.
/// A ghost gets a button to mute each channel, and without a choice of channels only one side; an admin ghost also picks
/// the name it is shown as.
/// </summary>
public sealed partial class VoiceChannelsControl : BoxContainer
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private VoiceChatManager _voice = default!;

    public static readonly Color SelectedColor = Color.FromHex("#2F6B3A");
    public static readonly Color PanelColor = Color.FromHex("#1B1B21");
    public static readonly Color RowColor = Color.FromHex("#25252D");
    public static readonly Color RowHoverColor = Color.FromHex("#30303A");
    private static readonly Color MutedColor = Color.FromHex("#E04545");

    private readonly Label _notice;
    private bool _settingsDirty;
    private string? _mutedValue;
    private readonly HashSet<string> _muted = new();

    public readonly VoiceTalkModeSlider Mode;
    public readonly Button Mute;
    public readonly VoiceChannelColumn Primary;
    public readonly VoiceChannelColumn Secondary;
    public readonly VoiceDisguiseControl Disguise;
    public readonly VoiceGhostNameControl GhostName;

    /// <summary>
    /// The text shown when the panel cannot be used, or null.
    /// </summary>
    public string? Notice => _notice.Visible ? _notice.Text : null;

    public VoiceChannelsControl()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        VerticalExpand = true;
        SeparationOverride = 4;

        Mode = new VoiceTalkModeSlider { HorizontalExpand = true };
        Mode.ModeChosen += mode => _voice.SetTalkMode(mode);

        Mute = new Button { MinWidth = 90, Margin = new Thickness(4, 0, 0, 0) };
        Mute.OnPressed += _ => OnMutePressed();

        Primary = new VoiceChannelColumn(this, VoiceRadioSlot.Primary);
        Secondary = new VoiceChannelColumn(this, VoiceRadioSlot.Secondary);

        Disguise = new VoiceDisguiseControl(this);

        GhostName = new VoiceGhostNameControl();
        GhostName.NamePicked += name => Menu?.PickGhostName(name);

        _notice = new Label
        {
            StyleClasses = { StyleClass.LabelSubText },
            HorizontalAlignment = HAlignment.Center,
            Visible = false,
        };

        AddChild(new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            Children = { Mode, Mute },
        });

        AddChild(new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            VerticalExpand = true,
            SeparationOverride = 4,
            Children =
            {
                Primary,
                Primary.Volume,
                Secondary.Volume,
                Secondary,
            },
        });

        AddChild(_notice);
        AddChild(GhostName);
        AddChild(Disguise);
        UpdateState();
    }

    internal IInputManager Input => _input;
    internal IConfigurationManager Cfg => _cfg;
    internal VoiceChannelsMenuSystem? Menu => _entMan.EntitySysManager.GetEntitySystemOrNull<VoiceChannelsMenuSystem>();

    internal VoiceChannelInfo GetInfo(string id) => VoiceChannels.GetInfo(_proto, id);

    internal Texture? GetIcon(SpriteSpecifier? icon)
    {
        return icon != null && _entMan.EntitySysManager.TryGetEntitySystem(out SpriteSystem? sprites)
            ? sprites.Frame0(icon)
            : null;
    }

    /// <summary>
    /// Asks the server to put a channel in a slot, or to clear the slot. The panel changes once the server has.
    /// </summary>
    internal void Tune(VoiceRadioSlot slot, string? channel)
    {
        Menu?.Tune(slot, channel);
    }

    /// <summary>
    /// Changes an ear or volume at once. It is written to the settings file when the panel closes, not while dragging.
    /// </summary>
    internal void SetSetting<T>(CVarDef<T> cvar, T value) where T : notnull
    {
        _cfg.SetCVar(cvar, value);
        _settingsDirty = true;
    }

    /// <summary>
    /// Whether the player has muted the radio channel that <paramref name="id"/> belongs to, or the channel of the dead.
    /// </summary>
    internal bool IsMuted(string id)
    {
        var value = _cfg.GetCVar(GoobCVars.VoiceChatRadioMuted);
        if (_mutedValue != value)
        {
            _mutedValue = value;
            _muted.Clear();
            _muted.UnionWith(VoiceChatManager.ParseMutedChannels(value));
        }

        return _muted.Contains(GetMuteId(id));
    }

    /// <summary>
    /// The same setting as in the radio button's menu.
    /// </summary>
    internal void ToggleMuted(string id)
    {
        IsMuted(id);
        var channel = GetMuteId(id);
        if (!_muted.Remove(channel))
            _muted.Add(channel);

        var ordered = new List<string>(_muted);
        ordered.Sort(string.CompareOrdinal);
        SetSetting(GoobCVars.VoiceChatRadioMuted, string.Join(',', ordered));
    }

    // Voice-only channels are muted together with their radio channel.
    private string GetMuteId(string id)
    {
        return VoiceChannels.TryGetRadioChannel(_proto, id, out var radio) ? radio.ID : id;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        UpdateState();

        if (_notice.Visible)
            return;

        Menu?.WantCounts();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();

        if (!_settingsDirty)
            return;

        _settingsDirty = false;
        _cfg.SaveToFile();
    }

    private void UpdateState()
    {
        Mode.SetMode(_voice.TalkMode);
        UpdateMute();

        _entMan.TryGetComponent(_player.LocalEntity, out VoiceTuningComponent? tuning);
        var enabled = _cfg.GetCVar(GoobCVars.VoiceChatEnabled) && _cfg.GetCVar(GoobCVars.VoiceChatRadioEnabled);
        var usable = enabled && tuning != null && (tuning.Channels.Count > 0 || tuning.Listen.Count > 0);

        _notice.Visible = !usable;
        if (!usable)
        {
            var notice = Loc.GetString(enabled ? "voice-channels-no-radio" : "voice-channels-off");
            if (_notice.Text != notice)
                _notice.Text = notice;

            tuning = null;
        }

        var user = !_entMan.HasComponent<GhostComponent>(_player.LocalEntity) ? VoicePanelUser.Living
            : tuning is { AdminGhost: true } ? VoicePanelUser.AdminGhost
            : VoicePanelUser.Ghost;

        // An ordinary ghost has one channel to talk on, so there is nothing to put on the other side.
        Secondary.Visible = user != VoicePanelUser.Ghost;
        Secondary.Volume.Visible = Secondary.Visible;

        Primary.Update(tuning, user);
        Secondary.Update(tuning, user);
        GhostName.Update(user == VoicePanelUser.AdminGhost ? tuning : null);
        Disguise.UpdateState();
    }

    private void OnMutePressed()
    {
        // The same as the microphone button on the chat bar.
        if (!_voice.WebConnected)
        {
            UserInterfaceManager.GetUIController<NewsUIController>().Open(VoiceChatManager.NewsEntry);
            return;
        }

        if (_voice.Deafened)
        {
            _voice.SetDeafened(false);
            _voice.SetMicMuted(false);
            return;
        }

        _voice.SetMicMuted(!_voice.MicMuted);
    }

    private void UpdateMute()
    {
        string text;
        string tooltip;
        Color? tint = null;
        if (!_voice.WebConnected)
        {
            text = "voice-channels-mic-connect";
            tooltip = "voice-mic-offline";
        }
        else if (_voice.Deafened)
        {
            text = "voice-channels-mic-deafened";
            tooltip = "voice-mic-deafened";
            tint = MutedColor;
        }
        else if (_voice.MicMuted)
        {
            text = "voice-channels-mic-muted";
            tooltip = "voice-mic-muted";
            tint = MutedColor;
        }
        else
        {
            text = "voice-channels-mic-mute";
            tooltip = "voice-mic-ready";
        }

        SetText(Mute, Loc.GetString(text));
        SetToolTip(Mute, Loc.GetString(tooltip));
        Mute.ModulateSelfOverride = tint;
    }

    internal static void SetText(Button button, string text)
    {
        if (button.Text != text)
            button.Text = text;
    }

    internal static void SetToolTip(Control control, string? text)
    {
        if (control.ToolTip != text)
            control.ToolTip = text;
    }
}
