// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// The primary and secondary voice channel of someone with a radio. Only the server changes it, and only the player it
/// belongs to is told. It stays while the radio is off, so that swapping headsets keeps a channel the new one has too.
/// Channels are ids as in <see cref="VoiceChannels"/>.
/// </summary>
/// <remarks>
/// A ghost has it too. It hears every channel in both lists without a slot, except those it muted, and can only pick from
/// <see cref="Channels"/>: the channel of the dead, and for an admin ghost all others too. While voice over the radio is
/// off, both lists are empty.
/// </remarks>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VoiceTuningComponent : Component
{
    public override bool SendOnlyToOwner => true;

    /// <summary>
    /// Everything the radio can talk on, in display order: each radio channel followed by its voice-only channels.
    /// Empty without a working radio.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public List<string> Channels = new();

    /// <summary>
    /// Radio channels the radio receives but cannot talk on. They can be picked, to listen only.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public List<string> Listen = new();

    /// <summary>
    /// What <see cref="Primary"/> is without a choice, and goes back to when cleared.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public string? Default;

    /// <summary>
    /// The primary channel in use: the player's choice, or <see cref="Default"/>.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public string? Primary;

    /// <summary>
    /// Whether the player picked <see cref="Primary"/>, so it does not follow <see cref="Default"/>.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public bool PrimaryChosen;

    [ViewVariables, AutoNetworkedField]
    public string? Secondary;

    /// <summary>
    /// Whether the player picked or cleared <see cref="Secondary"/>, so it is not filled in for them. Server only.
    /// </summary>
    [ViewVariables]
    public bool SecondaryChosen;

    /// <summary>
    /// The choices that the player's other radio does not have, kept for the next headset while none is worn. Server only.
    /// </summary>
    [ViewVariables]
    public string? KeptPrimary;

    [ViewVariables]
    public string? KeptSecondary;

    /// <summary>
    /// Whether this is the ghost of an active admin, who can talk to the living and choose a name for it.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public bool AdminGhost;

    /// <summary>
    /// The name an admin ghost has on channels.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public VoiceGhostName GhostName;

    /// <summary>
    /// Whether the player picks an ear for each slot. An ordinary ghost does not: it hears everything in both ears, also
    /// if the player turned an ear off while alive.
    /// </summary>
    public bool HasEars => Default != VoiceChannels.Dead || AdminGhost;

    /// <summary>
    /// Whether the channel can be put in a slot: to talk and hear, or to hear only.
    /// </summary>
    public bool CanPick(string channel)
    {
        return Channels.Contains(channel) || Listen.Contains(channel);
    }

    /// <summary>
    /// The slot that <paramref name="channel"/> is heard through. In both slots, the primary one counts unless its ear
    /// is off.
    /// </summary>
    public VoiceRadioSlot? GetSlot(string channel, bool primaryOff = false)
    {
        if (Primary == channel && !(primaryOff && Secondary == channel))
            return VoiceRadioSlot.Primary;

        return Secondary == channel ? VoiceRadioSlot.Secondary : null;
    }
}
