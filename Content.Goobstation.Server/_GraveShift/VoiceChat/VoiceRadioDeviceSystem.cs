// SPDX-License-Identifier: AGPL-3.0-or-later
// The rules for talking into a device are partly ported from SkellyVamps/space-station-14
// (branch claude/quirky-ritchie-a91d6f), MIT

using System.Linq;
using Content.Goobstation.Server._GraveShift.VoiceChat.Acoustics;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Server.Power.EntitySystems;
using Content.Shared._NC.Radio;
using Content.Shared.Ghost.Components;
using Content.Shared.Inventory;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Radio.EntitySystems;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Speech;
using Robust.Server.GameObjects;

namespace Content.Goobstation.Server._GraveShift.VoiceChat;

/// <summary>
/// Handheld radios and intercoms on voice chat: who can talk into one with a key or button, and how loud it plays.
/// </summary>
public sealed partial class VoiceRadioDeviceSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedRadioDeviceSystem _radios = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private VoiceAudibilitySystem _acoustics = default!;
    [Dependency] private VoiceChatSystem _voice = default!;
    [Dependency] private VoiceRadioSystem _radio = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<VoiceDeviceTalkEvent>(OnTalk);
        SubscribeLocalEvent<VoiceRadioDeviceComponent, VoiceRadioDeviceVolumeMessage>(OnVolume);
    }

    private void OnTalk(VoiceDeviceTalkEvent ev, EntitySessionEventArgs args)
    {
        _voice.HoldDevice(args.SenderSession, TryGetEntity(ev.Device, out var device) ? device : null);
    }

    private void OnVolume(Entity<VoiceRadioDeviceComponent> ent, ref VoiceRadioDeviceVolumeMessage args)
    {
        // Such as the window of the wires, which does not have the slider.
        if (args.UiKey is not (HandheldRadioUiKey or IntercomUiKey) || !float.IsFinite(args.Volume))
            return;

        if (TryComp<IntercomComponent>(ent, out var intercom) && intercom.RequiresPower && !_power.IsPowered(ent.Owner))
            return;

        var volume = MathF.Round(Math.Clamp(args.Volume, 0f, 1f), 2);
        if (volume.Equals(ent.Comp.Volume))
            return;

        ent.Comp.Volume = volume;
        Dirty(ent);
    }

    /// <summary>
    /// Whether someone can talk into this device with the talk key or the button in its window, and on which channels.
    /// Its own microphone switch does not matter.
    /// </summary>
    /// <param name="channels">Filled with the channels. More than one only for an intercom that is set to all of them.</param>
    public bool TryGetHeldChannels(EntityUid speaker, EntityUid device, List<RadioChannelPrototype> channels)
    {
        channels.Clear();
        if (TerminatingOrDeleted(device) ||
            HasComp<GhostComponent>(speaker) ||
            !HasComp<VoiceRadioDeviceComponent>(device) ||
            !TryComp<RadioMicrophoneComponent>(device, out var microphone))
        {
            return false;
        }

        var usable = TryComp<IntercomComponent>(device, out var intercom)
            ? CanUseIntercom(speaker, (device, intercom))
            : IsCarried(speaker, device);
        if (!usable)
            return false;

        // Power, a cut microphone wire and whether the way to it is clear.
        var attempt = new ListenAttemptEvent(speaker);
        RaiseLocalEvent(device, attempt);
        if (!attempt.Cancelled)
            GetMicrophoneChannels((device, microphone), channels);
        return channels.Count > 0;
    }

    /// <summary>
    /// The channels a microphone sends voices to.
    /// </summary>
    public void GetMicrophoneChannels(Entity<RadioMicrophoneComponent> microphone, List<RadioChannelPrototype> channels)
    {
        channels.Clear();
        foreach (var id in _radios.GetBroadcastChannels(microphone))
        {
            if (_radio.TryGetMicrophoneChannel(id, out var channel))
                channels.Add(channel);
        }
    }

    /// <summary>
    /// How far the speaker of a device carries, and how loud it is there.
    /// </summary>
    /// <returns>False if it makes no sound.</returns>
    public bool TryGetLoudspeaker(Entity<RadioSpeakerComponent> ent, float whisper, float talk, out float range, out float gain)
    {
        range = ent.Comp.SpeakNormally ? talk : whisper;
        gain = 1f;
        if (ent.Comp.PowerRequired && !_power.IsPowered(ent.Owner))
            return false;

        if (!TryComp<VoiceRadioDeviceComponent>(ent, out var device))
            return true;

        range = VoiceRadioVolume.GetRange(device.Volume, whisper, talk);
        gain = VoiceRadioVolume.GetGain(device.Volume);
        return gain > 0f;
    }

    // In a hand or worn, pockets included, but not in a bag.
    private bool IsCarried(EntityUid speaker, EntityUid device)
    {
        return Transform(device).ParentUid == speaker && _inventory.GetHandOrInventoryEntities(speaker).Contains(device);
    }

    private bool CanUseIntercom(EntityUid speaker, Entity<IntercomComponent> intercom)
    {
        return intercom.Comp.CurrentChannel != null &&
               _ui.IsUiOpen(intercom.Owner, IntercomUiKey.Key, speaker) &&
               (!intercom.Comp.RequiresPower || _power.IsPowered(intercom.Owner)) &&
               (HasComp<StationAiHeldComponent>(speaker)
                   ? CanStationAiUse(speaker, intercom)
                   // Like a phone, it hears nothing in vacuum.
                   : !_acoustics.Enabled || _acoustics.HasAir(speaker) && _acoustics.HasAir(intercom));
    }

    // The station AI speaks through the wires, so air does not matter. It has to be in its core, not in an intellicard,
    // and the intercom's AI wire has to be whole. The interaction system knows how far it reaches.
    private bool CanStationAiUse(EntityUid speaker, EntityUid intercom)
    {
        return HasComp<StationAiOverlayComponent>(speaker) &&
               TryComp<StationAiWhitelistComponent>(intercom, out var whitelist) &&
               whitelist.Enabled;
    }
}
