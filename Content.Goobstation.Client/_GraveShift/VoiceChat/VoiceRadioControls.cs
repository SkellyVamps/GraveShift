// SPDX-License-Identifier: AGPL-3.0-or-later
// Partly ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT

using Content.Client.Radio.Ui;
using Content.Client.Stylesheets;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Shared.Input;
using Content.Shared.Radio.Components;
using Content.Shared.Silicons.StationAi;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// The voice part of a handheld radio's or intercom's window: speaker volume, talk key, and for an intercom a button to
/// hold while talking.
/// </summary>
public sealed partial class VoiceRadioControls : BoxContainer
{
    /// <summary>
    /// How long the slider waits for the server to take a new volume. If it does not, the slider goes back.
    /// </summary>
    private static readonly TimeSpan VolumeWait = TimeSpan.FromSeconds(1);

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;

    private readonly EntityUid _device;
    private readonly Label _volumeLabel;
    private bool _holding;
    private TimeSpan _volumeWaitEnd;

    /// <summary>
    /// Raised with a volume from 0 to 1 when the player has moved the slider.
    /// </summary>
    public event Action<float>? VolumeChanged;

    public Slider Volume { get; }
    public VoiceKeyRebindButton Key { get; }

    /// <summary>
    /// Only for an intercom.
    /// </summary>
    public Button? Hold { get; }

    public VoiceRadioControls(EntityUid device)
    {
        IoCManager.InjectDependencies(this);
        _device = device;
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 4;
        Margin = new Thickness(5, 0, 5, 5);

        if (_entities.HasComponent<IntercomComponent>(device))
        {
            Hold = new Button
            {
                Text = Loc.GetString("voice-device-hold"),
                ToolTip = Loc.GetString("voice-device-hold-tooltip"),
                HorizontalExpand = true,
            };
            Hold.OnButtonDown += _ => SetHolding(true);
            Hold.OnButtonUp += _ => SetHolding(false);
            AddChild(Hold);
        }

        Volume = new Slider
        {
            MinValue = 0,
            MaxValue = 100,
            Rounded = true,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
            ToolTip = Loc.GetString("voice-device-volume-tooltip"),
        };
        Volume.OnValueChanged += _ => UpdateVolumeLabel();
        Volume.OnReleased += _ =>
        {
            _volumeWaitEnd = _timing.RealTime + VolumeWait;
            VolumeChanged?.Invoke(Volume.Value / 100f);
        };
        AddChild(new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            Children =
            {
                new Label { Text = Loc.GetString("voice-device-volume") },
                Volume,
            },
        });
        _volumeLabel = new Label { StyleClasses = { StyleClass.LabelSubText } };
        AddChild(_volumeLabel);

        Key = new VoiceKeyRebindButton(_input, ContentKeyFunctions.VoicePushToTalkDevice)
        {
            ToolTip = Loc.GetString("voice-device-key-tooltip"),
        };
        AddChild(new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            Children =
            {
                new Label { Text = Loc.GetString("voice-device-key") },
                Key,
            },
        });

        Refresh();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        Refresh();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        // The window was closed, or the player walked away from it, with the button held.
        SetHolding(false);
    }

    private void Refresh()
    {
        if (_entities.TryGetComponent(_device, out VoiceRadioDeviceComponent? device) && !Volume.Grabbed)
        {
            var volume = MathF.Round(device.Volume * 100f);
            if (volume.Equals(Volume.Value) || _timing.RealTime >= _volumeWaitEnd)
            {
                _volumeWaitEnd = TimeSpan.Zero;
                Volume.SetValueWithoutEvent(volume);
                UpdateVolumeLabel();
            }
        }

        Key.UpdateText();

        if (Hold == null)
            return;

        Hold.Visible = !_entities.HasComponent<StationAiHeldComponent>(_player.LocalEntity);
        Hold.Disabled = !_entities.TryGetComponent(_device, out IntercomComponent? intercom) || intercom.CurrentChannel == null;
        if (Hold.Disabled || !Hold.Visible)
            SetHolding(false);
    }

    private void UpdateVolumeLabel()
    {
        var volume = Volume.Value / 100f;
        var text = volume <= 0f
            ? "voice-device-volume-off"
            : VoiceRadioVolume.IsLoud(volume) ? "voice-device-volume-talk" : "voice-device-volume-whisper";
        text = Loc.GetString(text, ("percent", (int) Volume.Value));
        if (_volumeLabel.Text != text)
            _volumeLabel.Text = text;
    }

    private void SetHolding(bool holding)
    {
        if (_holding == holding)
            return;

        _holding = holding;
        if (_entities.TrySystem<VoiceRadioDeviceSystem>(out var devices))
            devices.HoldButton(holding ? _device : null);
    }
}

/// <summary>
/// Gives the windows of handheld radios and intercoms their voice part.
/// </summary>
public sealed class VoiceRadioControlsFactory : IVoiceRadioControls
{
    public Control Create(BoundUserInterface ui)
    {
        var controls = new VoiceRadioControls(ui.Owner);
        controls.VolumeChanged += volume => ui.SendMessage(new VoiceRadioDeviceVolumeMessage(volume));
        return controls;
    }
}
