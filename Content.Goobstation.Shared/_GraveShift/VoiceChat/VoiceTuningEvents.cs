// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// Client to server: put a channel in a slot. Without a channel the primary slot goes back to the default and the
/// secondary one is emptied. The server ignores channels the player's radio cannot use.
/// </summary>
[Serializable, NetSerializable]
public sealed class VoiceTuneEvent(VoiceRadioSlot slot, string? channel) : EntityEventArgs
{
    public readonly VoiceRadioSlot Slot = slot;
    public readonly string? Channel = channel;
}

/// <summary>
/// Client to server: sent now and then while the voice panel is open.
/// </summary>
[Serializable, NetSerializable]
public sealed class VoiceChannelCountsRequestEvent : EntityEventArgs;

/// <summary>
/// Server to one client: the answer to <see cref="VoiceChannelCountsRequestEvent"/>. Only ever names channels from that
/// player's own <see cref="VoiceTuningComponent"/>.
/// </summary>
[Serializable, NetSerializable]
public sealed class VoiceChannelCountsEvent(Dictionary<string, int> counts, List<string> unreachable) : EntityEventArgs
{
    /// <summary>
    /// How many players have each channel as primary or secondary. A channel nobody is on can be left out.
    /// </summary>
    public readonly Dictionary<string, int> Counts = counts;

    /// <summary>
    /// Channels without working telecommunications where the player is.
    /// </summary>
    public readonly List<string> Unreachable = unreachable;
}

/// <summary>
/// Server to one client: open the voice panel, because the player activated the headset they wear.
/// </summary>
[Serializable, NetSerializable]
public sealed class VoiceChannelsOpenEvent : EntityEventArgs;
