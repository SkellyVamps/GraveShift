// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// The name beside the voice of an admin ghost who talks on a channel.
/// </summary>
[Serializable, NetSerializable]
public enum VoiceGhostName : byte
{
    /// <summary>
    /// The name of the ghost, which is the character's if there is one.
    /// </summary>
    Own = 0,

    /// <summary>
    /// The name of the admin's account.
    /// </summary>
    Account = 1,

    CentralCommand = 2,
}

/// <summary>
/// Client to server: an admin ghost picks the name for channels. The server ignores it from anyone else. The choice in use
/// comes back in <see cref="VoiceTuningComponent.GhostName"/>.
/// </summary>
[Serializable, NetSerializable]
public sealed class VoiceGhostNameEvent(VoiceGhostName name) : EntityEventArgs
{
    public readonly VoiceGhostName Name = name;
}
