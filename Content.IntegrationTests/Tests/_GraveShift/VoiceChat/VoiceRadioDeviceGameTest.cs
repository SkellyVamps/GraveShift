// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Power.EntitySystems;
using Content.Shared._NC.Radio;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Radio.EntitySystems;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// People with handheld radios and intercoms around them.
/// </summary>
public abstract class VoiceRadioDeviceGameTest : VoiceDisguiseGameTest
{
    protected const string Handheld = "RadioHandheld";
    protected const string HandheldChannel = "Handheld";
    protected const string Intercom = "IntercomSecurity";
    protected const string Common = "Common";
    protected const string SecurityChannel = "Security";

    [SidedDependency(Side.Server)] protected SharedRadioDeviceSystem Devices = default!;
    [SidedDependency(Side.Server)] protected SharedHandsSystem Hands = default!;
    [SidedDependency(Side.Server)] protected PowerReceiverSystem Power = default!;
    [SidedDependency(Side.Server)] protected SharedRadioSystem TypedRadio = default!;
    [SidedDependency(Side.Server)] protected UserInterfaceSystem Ui = default!;

    private int _messages = 1;

    protected async Task<EntityUid> AddHandheld(float x, float y = 0f, int? frequency = null, bool speaker = false, bool microphone = false, string prototype = Handheld)
    {
        var radio = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            radio = SEntMan.Spawn(prototype, new MapCoordinates(x, y, Map));
            Devices.SetSpeakerEnabled(radio, null, speaker, true);
            Devices.SetMicrophoneEnabled(radio, null, microphone, true);
        });
        if (frequency != null)
            await SetFrequency(radio, frequency.Value);
        await RunTicksSync(5);
        return radio;
    }

    /// <summary>
    /// Tunes a radio as its window does.
    /// </summary>
    protected async Task SetFrequency(EntityUid radio, int frequency)
    {
        await Server.WaitAssertion(() =>
        {
            SEntMan.EventBus.RaiseLocalEvent(radio, new SelectHandheldRadioFrequencyMessage(frequency) { Actor = radio, UiKey = HandheldRadioUiKey.Key });
            Assert.That(SEntMan.GetComponent<RadioMicrophoneComponent>(radio).Frequency, Is.EqualTo(frequency));
        });
    }

    protected async Task Give(EntityUid body, EntityUid radio)
    {
        await Server.WaitAssertion(() => Assert.That(Hands.TryPickupAnyHand(body, radio), Is.True));
        await RunTicksSync(5);
    }

    /// <summary>
    /// An intercom with power on a tile of the corridor, set to a channel.
    /// </summary>
    protected async Task<EntityUid> AddIntercom(int tile, string channel, bool speaker = false, bool microphone = false)
    {
        var intercom = await Place(Intercom, tile, 0);
        await SetPower(intercom, true);
        await SelectChannel(intercom, channel);
        await Server.WaitPost(() =>
        {
            SEntMan.EventBus.RaiseLocalEvent(intercom, new ToggleIntercomSpeakerMessage(speaker) { Actor = intercom });
            SEntMan.EventBus.RaiseLocalEvent(intercom, new ToggleIntercomMicMessage(microphone) { Actor = intercom });
        });
        await RunTicksSync(5);
        return intercom;
    }

    protected async Task SetPower(EntityUid uid, bool powered)
    {
        await Server.WaitPost(() => Power.SetNeedsPower(uid, !powered));
        await RunTicksSync(5);
        await Server.WaitAssertion(() => Assert.That(Power.IsPowered(uid), Is.EqualTo(powered)));
    }

    protected async Task SelectChannel(EntityUid intercom, string channel)
    {
        await Server.WaitAssertion(() =>
        {
            SEntMan.EventBus.RaiseLocalEvent(intercom, new SelectIntercomChannelMessage(channel) { Actor = intercom });
            Assert.That(SEntMan.GetComponent<IntercomComponent>(intercom).CurrentChannel?.Id, Is.EqualTo(channel));
        });
        await RunTicksSync(5);
    }

    protected async Task OpenIntercom(EntityUid intercom, EntityUid body)
    {
        await Server.WaitAssertion(() =>
        {
            Ui.OpenUi(intercom, IntercomUiKey.Key, body);
            Assert.That(Ui.IsUiOpen(intercom, IntercomUiKey.Key, body), Is.True);
        });
        await RunTicksSync(5);
    }

    /// <summary>
    /// Holds the talk key for a device, or with null lets go.
    /// </summary>
    protected async Task Talk(ICommonSession session, EntityUid? device)
    {
        await Server.WaitPost(() => Voice.HoldDevice(session, device));
    }

    /// <summary>
    /// Sets the volume as the window does.
    /// </summary>
    protected async Task<float> SetVolume(EntityUid device, float volume, Enum? key = null)
    {
        var result = 0f;
        await Server.WaitPost(() =>
        {
            key ??= SEntMan.HasComponent<IntercomComponent>(device) ? IntercomUiKey.Key : HandheldRadioUiKey.Key;
            SEntMan.EventBus.RaiseLocalEvent(device, new VoiceRadioDeviceVolumeMessage(volume) { Actor = device, UiKey = key });
            result = SEntMan.GetComponent<VoiceRadioDeviceComponent>(device).Volume;
        });
        return result;
    }

    /// <summary>
    /// The channels the voice of this player goes out on now, by their own radio, a device or an open microphone.
    /// </summary>
    protected async Task<string> SentOn(ICommonSession speaker)
    {
        var channels = string.Empty;
        await Server.WaitPost(() => channels = Voice.GetLogChannel(speaker));
        return channels;
    }

    /// <summary>
    /// Whether the test client sees a typed message that is sent by this radio.
    /// </summary>
    protected async Task<bool> ReadsTyped(EntityUid sender, EntityUid radio, string channel)
    {
        // Not the same twice: the chat joins repeated lines.
        var words = $"zebra {_messages++}";
        var lines = await Read(() =>
        {
            var prototype = SProtoMan.Index<RadioChannelPrototype>(channel);
            TypedRadio.SendRadioMessage(sender, words, prototype, radio);
        });
        return lines.Any(line => line.Message.Contains(words, StringComparison.OrdinalIgnoreCase));
    }
}
