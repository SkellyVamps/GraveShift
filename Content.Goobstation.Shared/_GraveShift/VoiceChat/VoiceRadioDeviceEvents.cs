// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// Client to server, from the window of a handheld radio or intercom: how loud its speaker plays voices, from 0 to 1.
/// </summary>
[Serializable, NetSerializable]
public sealed class VoiceRadioDeviceVolumeMessage(float volume) : BoundUserInterfaceMessage
{
    public readonly float Volume = volume;
}

/// <summary>
/// Client to server: the player starts talking into this handheld radio or intercom, or without one lets go. The server
/// ignores devices the player cannot talk into.
/// </summary>
[Serializable, NetSerializable]
public sealed class VoiceDeviceTalkEvent(NetEntity? device) : EntityEventArgs
{
    public readonly NetEntity? Device = device;
}
