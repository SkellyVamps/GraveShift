using System.Linq;
using System.Numerics;
using Content.Client.Stylesheets;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Shared._GraveShift.VoiceChat; // GraveShift
using Content.Goobstation.Shared.VoiceChat;
using Content.Shared.Chat;
using Content.Shared.Ghost.Components; // GraveShift
using Content.Shared.Radio;
using Content.Shared.Silicons.StationAi; // GraveShift
using Robust.Client.Console; // GraveShift
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client.UserInterface.Systems.Chat.Controls;

public sealed class VoiceRadioButton : Button
{
    [Dependency] private readonly IEntityManager _entManager = default!;
    [Dependency] private readonly IEntityNetworkManager _net = default!;
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly IPrototypeManager _prototype = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    public readonly VoiceRadioPopup Popup;

    private string? _shownActive; // GraveShift
    private bool _ghost; // GraveShift
    private bool _initialized;
    private uint _frameLastPopupChanged;

    public VoiceRadioButton()
    {
        IoCManager.InjectDependencies(this);
        Name = "VoiceRadioButton";
        MinWidth = 60;
        Visible = false;
        ToggleMode = true;
        ToolTip = Loc.GetString("voice-radio-popup-button-tooltip"); // GraveShift - the panel picks what you hear
        OnToggled += OnButtonToggled;

        Popup = UserInterfaceManager.CreatePopup<VoiceRadioPopup>();
        Popup.OnVisibilityChanged += OnPopupVisibilityChanged;
        Popup.TalkSelected += OnTalkSelected;
    }

    public void UpdateState()
    {
        if (!_cfg.GetCVar(GoobCVars.VoiceChatEnabled) ||
            !_cfg.GetCVar(GoobCVars.VoiceChatRadioEnabled) ||
            _player.LocalEntity is not { } local ||
            !_entManager.TryGetComponent<VoiceRadioComponent>(local, out var radio) ||
            radio.Channels.Count == 0 && radio.Receive.Count == 0)
        {
            Visible = false;
            if (Popup.Visible)
                Popup.Close();
            return;
        }

        Visible = true;
        // GraveShift start - without a channel that is always on, the station AI talks on its own channel
        var ai = _entManager.HasComponent<StationAiHeldComponent>(local);
        var active = radio.Active ?? (ai ? VoiceChannels.Silicon : null);
        var ghost = _entManager.HasComponent<GhostComponent>(local);
        if (_ghost != ghost)
        {
            _ghost = ghost;
            ToolTip = Loc.GetString(ghost ? "voice-radio-popup-button-tooltip-ghost" : "voice-radio-popup-button-tooltip");
        }

        Popup.SetState(radio, _entManager.GetComponentOrNull<VoiceTuningComponent>(local), ai, ghost);
        // GraveShift end

        if (_initialized && _shownActive == active) // GraveShift
            return;

        _initialized = true;
        _shownActive = active; // GraveShift

        if (VoiceChannels.TryGetInfo(_prototype, active, out var channel)) // GraveShift
        {
            Text = channel.Name; // GraveShift
            Modulate = channel.Color;
        }
        else
        {
            Text = Loc.GetString("voice-radio-button-off");
            Modulate = Color.DarkGray;
        }
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        if (_frameLastPopupChanged == _timing.CurFrame)
            return;

        base.KeyBindDown(args);
    }

    private void OnButtonToggled(ButtonToggledEventArgs args)
    {
        if (!args.Pressed)
        {
            Popup.Close();
            return;
        }

        var content = Popup.MeasureContent();
        var size = new Vector2(MathF.Max(content.X, Width), content.Y);
        var screen = UserInterfaceManager.PopupRoot.Size;

        var x = Math.Clamp(GlobalPosition.X, 0f, MathF.Max(0f, screen.X - size.X));
        var below = GlobalPosition.Y + Height;
        var y = below + size.Y <= screen.Y
            ? below
            : MathF.Max(0f, GlobalPosition.Y - size.Y);

        Popup.Open(UIBox2.FromDimensions(new Vector2(x, y), new Vector2(Width, 0f)));
    }

    private void OnPopupVisibilityChanged(Control control)
    {
        Pressed = control.Visible;
        _frameLastPopupChanged = _timing.CurFrame;
    }

    private void OnTalkSelected(string? channel) // GraveShift
    {
        Popup.Close();
        _net.SendSystemNetworkMessage(new VoiceRadioSelectEvent(channel)); // GraveShift
    }
}

public sealed class VoiceRadioPopup : Popup
{
    [Dependency] private readonly IPrototypeManager _prototype = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IClientConsoleHost _console = default!; // GraveShift

    private const float LabelWidth = 64f; // GraveShift - was 48, too narrow for "Speakers"
    private const string PanelCommand = "voicechannels"; // GraveShift
    private const int BulkThreshold = 3;
    private const string CommandChannel = "Command";

    private static readonly HashSet<string> DepartmentChannels = new()
    {
        "Engineering",
        "Medical",
        "Science",
        "Security",
        "Service",
        "Supply",
    };
    private const int TalkColumns = 5;
    private const int HearColumns = 4;

    private readonly PanelContainer _panel;
    private readonly BoxContainer _talkRow;
    private readonly GridContainer _talkItems;
    private readonly BoxContainer _hearRow;
    private readonly GridContainer _hearItems;
    private readonly BoxContainer _hearBulk;
    private readonly Label _hearLabel; // GraveShift
    private readonly Button _panelButton; // GraveShift
    private readonly Slider _volume;
    private readonly Label _volumeValue;
    private readonly List<string> _talkChannels = new(); // GraveShift - can hold voice-only channels
    private readonly List<string> _wantedTalkChannels = new(); // GraveShift
    private readonly List<ProtoId<RadioChannelPrototype>> _hearChannels = new();
    private readonly Dictionary<string, Button> _talkButtons = new(); // GraveShift
    private readonly Dictionary<ProtoId<RadioChannelPrototype>, CheckBox> _hearBoxes = new();

    private Button? _localButton;
    private string? _active; // GraveShift
    private string? _mutedValue;
    private HashSet<string> _muted = new();
    private bool _settingsDirty;
    private bool _built;
    private (bool Tuning, bool Ghost)? _user; // GraveShift
    private readonly List<ProtoId<RadioChannelPrototype>> _wantedHearChannels = new(); // GraveShift
    private bool _ai; // GraveShift

    public event Action<string?>? TalkSelected; // GraveShift

    public VoiceRadioPopup()
    {
        IoCManager.InjectDependencies(this);

        _talkItems = new GridContainer { Columns = TalkColumns, HSeparationOverride = 2, VSeparationOverride = 2 };
        _talkRow = CreateRow("voice-radio-popup-talk", _talkItems);

        // GraveShift - the same both ways: the grid swaps them when it places its items, and with many channels the last row
        // ended up under the buttons
        _hearItems = new GridContainer { Columns = HearColumns, HSeparationOverride = 6, VSeparationOverride = 6 };

        _hearBulk = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 4 };
        var muteAll = new Button { Text = Loc.GetString("voice-radio-popup-mute-all"), StyleClasses = { StyleClass.ButtonOpenRight } };
        muteAll.OnPressed += _ => SetHearingAll(false);
        var unmuteAll = new Button { Text = Loc.GetString("voice-radio-popup-unmute-all"), StyleClasses = { StyleClass.ButtonOpenLeft } };
        unmuteAll.OnPressed += _ => SetHearingAll(true);
        _hearBulk.AddChild(muteAll);
        _hearBulk.AddChild(unmuteAll);

        var hearColumn = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 4 };
        hearColumn.AddChild(_hearItems);
        hearColumn.AddChild(_hearBulk);
        _hearRow = CreateRow("voice-radio-popup-hear", hearColumn);
        // GraveShift start
        _hearLabel = (Label) _hearRow.GetChild(0);
        _hearLabel.MouseFilter = MouseFilterMode.Stop; // for its tooltip
        _panelButton = new Button { Text = Loc.GetString("voice-radio-popup-panel") };
        _panelButton.OnPressed += _ =>
        {
            Close();
            _console.ExecuteCommand(PanelCommand);
        };
        // GraveShift end

        _volume = new Slider
        {
            MinValue = 0f,
            MaxValue = 200f,
            Rounded = true,
            MinWidth = 140f,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        };
        _volume.OnValueChanged += _ => OnVolumeChanged();
        _volumeValue = new Label { MinWidth = 40f, Align = Label.AlignMode.Right };

        var volumeItems = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6, HorizontalExpand = true };
        volumeItems.AddChild(_volume);
        volumeItems.AddChild(_volumeValue);
        var volumeRow = CreateRow("voice-radio-popup-volume", volumeItems);

        var body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(8, 6),
        };
        body.AddChild(_talkRow);
        body.AddChild(_hearRow);
        body.AddChild(volumeRow);
        body.AddChild(_panelButton); // GraveShift

        _panel = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.FromHex("#1B1B1E").WithAlpha(0.95f),
                BorderColor = Color.FromHex("#3B3E56"),
                BorderThickness = new Thickness(1),
            },
        };
        _panel.AddChild(body);
        AddChild(_panel);

        OnPopupOpen += SyncVolume;
        OnPopupHide += SaveSettings;
    }

    public Vector2 MeasureContent()
    {
        _panel.Measure(Vector2Helpers.Infinity);
        return _panel.DesiredSize;
    }

    public void SetState(VoiceRadioComponent radio, VoiceTuningComponent? tuning, bool ai = false, bool ghost = false) // GraveShift - tuning, ai, ghost
    {
        // GraveShift start
        // With a primary and secondary channel, the check boxes only decide what loudspeakers play to you. Ghosts hear
        // without them and still pick here what they hear.
        var speakersOnly = tuning != null && !ghost;
        if (_user != (tuning != null, ghost))
        {
            _user = (tuning != null, ghost);
            _panelButton.Visible = tuning != null;
            _panelButton.Text = Loc.GetString(ghost ? "voice-radio-popup-panel-ghost" : "voice-radio-popup-panel");
            _hearLabel.Text = Loc.GetString(speakersOnly ? "voice-radio-popup-speakers" : "voice-radio-popup-hear");
            _hearLabel.ToolTip = speakersOnly ? Loc.GetString("voice-radio-popup-speakers-tooltip") : null;
        }

        _wantedTalkChannels.Clear();
        foreach (var channel in radio.Channels)
        {
            // For the station AI, the button that turns off a channel stands for this one.
            if (!ai || channel != VoiceChannels.Silicon)
                _wantedTalkChannels.Add(channel.Id);
        }

        AddVoiceOnly(tuning, tuning?.Primary);
        AddVoiceOnly(tuning, tuning?.Secondary);

        // The server may let an ordinary ghost hear only some of them.
        _wantedHearChannels.Clear();
        foreach (var channel in radio.Receive)
        {
            if (!ghost || tuning == null || tuning.CanPick(channel))
                _wantedHearChannels.Add(channel);
        }
        // GraveShift end

        var mutedValue = _cfg.GetCVar(GoobCVars.VoiceChatRadioMuted);
        var mutedChanged = mutedValue != _mutedValue;
        if (mutedChanged)
        {
            _mutedValue = mutedValue;
            _muted = ParseMuted(mutedValue);
        }

        if (!_built || !_talkChannels.SequenceEqual(_wantedTalkChannels) || _ai != ai) // GraveShift
        {
            _ai = ai; // GraveShift
            RebuildTalk(_wantedTalkChannels); // GraveShift
            _active = null;
            _built = true;
            UpdateTalkHighlight(radio.Active);
        }
        else if (_active != radio.Active)
        {
            UpdateTalkHighlight(radio.Active);
        }

        if (!_hearChannels.SequenceEqual(_wantedHearChannels)) // GraveShift
        {
            RebuildHear(_wantedHearChannels); // GraveShift
            mutedChanged = true;
        }

        if (mutedChanged)
        {
            foreach (var (id, box) in _hearBoxes)
            {
                box.Pressed = !_muted.Contains(id.Id);
            }
        }
    }

    // GraveShift: a voice-only channel is offered while it is the primary or secondary channel
    private void AddVoiceOnly(VoiceTuningComponent? tuning, string? channel)
    {
        if (tuning != null &&
            channel != null &&
            tuning.Channels.Contains(channel) &&
            !_wantedTalkChannels.Contains(channel))
        {
            _wantedTalkChannels.Add(channel);
        }
    }

    private BoxContainer CreateRow(string label, Control items)
    {
        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, SeparationOverride = 6 };
        row.AddChild(new Label
        {
            Text = Loc.GetString(label),
            MinWidth = LabelWidth,
            FontColorOverride = Color.FromHex("#A9A9B3"),
            VerticalAlignment = VAlignment.Top,
        });
        row.AddChild(items);
        return row;
    }

    private void RebuildTalk(List<string> channels) // GraveShift
    {
        _talkChannels.Clear();
        _talkChannels.AddRange(channels);
        _talkButtons.Clear();
        _talkItems.RemoveAllChildren();
        _talkRow.Visible = channels.Count > 0;

        // GraveShift start
        var local = _ai && VoiceChannels.TryGetInfo(_prototype, VoiceChannels.Silicon, out var own)
            ? own.Name
            : Loc.GetString("voice-radio-button-off");
        _localButton = CreateTalkButton(local, null);
        // GraveShift end
        foreach (var id in channels)
        {
            if (VoiceChannels.TryGetInfo(_prototype, id, out var channel)) // GraveShift
                _talkButtons[id] = CreateTalkButton(channel.Name, id); // GraveShift
        }
    }

    private Button CreateTalkButton(string text, string? channel) // GraveShift
    {
        var button = new Button
        {
            Text = text,
            StyleClasses = { ChannelSelectorItemButton.StyleClassChatSelectorOptionButton },
        };
        button.OnPressed += _ => TalkSelected?.Invoke(channel);
        _talkItems.AddChild(button);
        return button;
    }

    private void UpdateTalkHighlight(string? active) // GraveShift
    {
        _active = active;

        if (_localButton != null)
            _localButton.Modulate = active == null ? Color.White : Color.DarkGray.WithAlpha(0.6f);

        foreach (var (id, button) in _talkButtons)
        {
            var color = VoiceChannels.TryGetInfo(_prototype, id, out var channel) ? channel.Color : Color.White; // GraveShift
            button.Modulate = id == active ? color : color.WithAlpha(0.45f); // GraveShift
        }
    }

    private void RebuildHear(List<ProtoId<RadioChannelPrototype>> channels)
    {
        _hearChannels.Clear();
        _hearChannels.AddRange(channels);
        _hearBoxes.Clear();
        _hearItems.RemoveAllChildren();
        _hearRow.Visible = channels.Count > 0;
        _hearBulk.Visible = channels.Count >= BulkThreshold;

        foreach (var id in SortForDisplay(channels))
        {
            if (!_prototype.TryIndex(id, out var channel))
                continue;

            var box = new CheckBox { Text = channel.LocalizedName };
            box.Label.FontColorOverride = channel.Color;
            box.OnToggled += args => SetHearing(id, args.Pressed);
            _hearBoxes[id] = box;
            _hearItems.AddChild(box);
        }
    }

    private List<ProtoId<RadioChannelPrototype>> SortForDisplay(List<ProtoId<RadioChannelPrototype>> channels)
    {
        var sorted = new List<ProtoId<RadioChannelPrototype>>(channels);
        sorted.Sort((a, b) =>
        {
            var group = DisplayGroup(a).CompareTo(DisplayGroup(b));
            return group != 0 ? group : string.Compare(DisplayName(a), DisplayName(b), StringComparison.CurrentCultureIgnoreCase);
        });
        return sorted;
    }

    private static int DisplayGroup(ProtoId<RadioChannelPrototype> channel)
    {
        if (channel == SharedChatSystem.CommonChannel)
            return 0;

        if (DepartmentChannels.Contains(channel.Id))
            return 1;

        return channel.Id == CommandChannel ? 2 : 3;
    }

    private string DisplayName(ProtoId<RadioChannelPrototype> channel)
    {
        return _prototype.TryIndex(channel, out var prototype) ? prototype.LocalizedName : channel.Id;
    }

    private void SetHearingAll(bool hearing)
    {
        foreach (var channel in _hearChannels)
        {
            if (hearing)
                _muted.Remove(channel.Id);
            else
                _muted.Add(channel.Id);
        }

        foreach (var (id, box) in _hearBoxes)
        {
            box.Pressed = !_muted.Contains(id.Id);
        }

        SaveMuted();
    }

    private void SetHearing(ProtoId<RadioChannelPrototype> channel, bool hearing)
    {
        var changed = hearing ? _muted.Remove(channel.Id) : _muted.Add(channel.Id);
        if (!changed)
            return;

        SaveMuted();
    }

    private void SaveMuted()
    {
        var ordered = _muted.ToList();
        ordered.Sort(string.CompareOrdinal);
        _mutedValue = string.Join(',', ordered);
        _cfg.SetCVar(GoobCVars.VoiceChatRadioMuted, _mutedValue);
        _settingsDirty = true;
    }

    private void SyncVolume()
    {
        var percent = MathF.Round(Math.Clamp(_cfg.GetCVar(GoobCVars.VoiceChatRadioVolume), 0f, 2f) * 100f);
        _volume.SetValueWithoutEvent(percent);
        _volumeValue.Text = Loc.GetString("voice-radio-popup-volume-value", ("percent", (int) percent));
    }

    private void OnVolumeChanged()
    {
        var percent = (int) MathF.Round(_volume.Value);
        _volumeValue.Text = Loc.GetString("voice-radio-popup-volume-value", ("percent", percent));
        _cfg.SetCVar(GoobCVars.VoiceChatRadioVolume, percent / 100f);
        _settingsDirty = true;
    }

    private void SaveSettings()
    {
        if (!_settingsDirty)
            return;

        _settingsDirty = false;
        _cfg.SaveToFile();
    }

    private static HashSet<string> ParseMuted(string value)
    {
        var channels = new HashSet<string>();
        foreach (var part in value.Split(','))
        {
            var channel = part.Trim();
            if (channel.Length > 0)
                channels.Add(channel);
        }

        return channels;
    }
}
