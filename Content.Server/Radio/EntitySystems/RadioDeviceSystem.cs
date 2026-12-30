// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Radio.Components;
using Content.Shared.Radio.EntitySystems;
using Content.Shared.UserInterface; // Nuclear-14 start
using Content.Shared._NC.Radio;
using Robust.Server.GameObjects; // Nuclear-14 end

namespace Content.Server.Radio.EntitySystems;

/// <inheritdoc/>
/// <remarks>
/// Official moved the radio microphone/speaker/intercom logic into <see cref="SharedRadioDeviceSystem"/> (radio prediction).
/// What is left here is the server-only part of Goob's additions: the Nuclear-14 handheld radio UI and
/// Frontier's intercom frequency initialisation.
/// </remarks>
public sealed partial class RadioDeviceSystem : SharedRadioDeviceSystem
{
    [Dependency] private UserInterfaceSystem _ui = default!; // Nuclear-14

    // Frontier: minimum, maximum radio frequencies
    private const int MinRadioFrequency = 1000;
    private const int MaxRadioFrequency = 3000;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RadioMicrophoneComponent, BeforeActivatableUIOpenEvent>(OnBeforeHandheldRadioUiOpen); // Nuclear-14 start
        SubscribeLocalEvent<RadioMicrophoneComponent, ToggleHandheldRadioMicMessage>(OnToggleHandheldRadioMic);
        SubscribeLocalEvent<RadioMicrophoneComponent, ToggleHandheldRadioSpeakerMessage>(OnToggleHandheldRadioSpeaker);
        SubscribeLocalEvent<RadioMicrophoneComponent, SelectHandheldRadioFrequencyMessage>(OnChangeHandheldRadioFrequency); // Nuclear-14 end

        SubscribeLocalEvent<IntercomComponent, MapInitEvent>(OnMapInit); // Frontier
    }

    // Nuclear-14-Start
    #region Handheld Radio

    private void OnBeforeHandheldRadioUiOpen(Entity<RadioMicrophoneComponent> microphone, ref BeforeActivatableUIOpenEvent args)
    {
        UpdateHandheldRadioUi(microphone);
    }

    private void OnToggleHandheldRadioMic(Entity<RadioMicrophoneComponent> microphone, ref ToggleHandheldRadioMicMessage args)
    {
        if (!args.Actor.Valid || args.UiKey is not HandheldRadioUiKey) // GraveShift - only from its own window
            return;

        SetMicrophoneEnabled(microphone.AsNullable(), args.Actor, args.Enabled, true);
        UpdateHandheldRadioUi(microphone);
    }

    private void OnToggleHandheldRadioSpeaker(Entity<RadioMicrophoneComponent> microphone, ref ToggleHandheldRadioSpeakerMessage args)
    {
        if (!args.Actor.Valid || args.UiKey is not HandheldRadioUiKey) // GraveShift - only from its own window
            return;

        SetSpeakerEnabled(microphone.Owner, args.Actor, args.Enabled, true);
        UpdateHandheldRadioUi(microphone);
    }

    private void OnChangeHandheldRadioFrequency(Entity<RadioMicrophoneComponent> microphone, ref SelectHandheldRadioFrequencyMessage args)
    {
        if (!args.Actor.Valid || args.UiKey is not HandheldRadioUiKey) // GraveShift - only from its own window
            return;

        // Update frequency if valid and within range.
        if (args.Frequency >= MinRadioFrequency && args.Frequency <= MaxRadioFrequency)
            microphone.Comp.Frequency = args.Frequency;
        // Update UI with current frequency.
        UpdateHandheldRadioUi(microphone);
    }

    private void UpdateHandheldRadioUi(Entity<RadioMicrophoneComponent> radio)
    {
        var speakerComp = CompOrNull<RadioSpeakerComponent>(radio);
        var frequency = radio.Comp.Frequency;

        var micEnabled = radio.Comp.Enabled;
        var speakerEnabled = speakerComp?.Enabled ?? false;
        var state = new HandheldRadioBoundUIState(micEnabled, speakerEnabled, frequency);
        if (TryComp<UserInterfaceComponent>(radio, out var uiComp))
            _ui.SetUiState((radio.Owner, uiComp), HandheldRadioUiKey.Key, state); // Frontier: TrySetUiState<SetUiState
    }

    #endregion
    // Nuclear-14-End

    // Frontier: init intercom with map
    private void OnMapInit(EntityUid uid, IntercomComponent ent, MapInitEvent args)
    {
        // Set initial frequency (must be done regardless of power/enabled)
        if (ent.CurrentChannel != null &&
                ProtoMan.TryIndex(ent.CurrentChannel, out var channel) &&
                TryComp(uid, out RadioMicrophoneComponent? mic))
        {
            mic.Frequency = RadioSystem.GetChannelFrequency(channel);
        }
    }
    // Nuclear-14-end
}
