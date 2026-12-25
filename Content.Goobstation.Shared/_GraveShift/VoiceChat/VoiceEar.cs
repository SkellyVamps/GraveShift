// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// The ear a channel is heard in. The numbers are saved in the player's settings: do not change them.
/// </summary>
public enum VoiceEar : byte
{
    Left = 0,
    Both = 1,
    Right = 2,
    Off = 3,
}

/// <summary>
/// The two channels a player can use at once.
/// </summary>
[Serializable, NetSerializable]
public enum VoiceRadioSlot : byte
{
    Primary = 0,
    Secondary = 1,
}
