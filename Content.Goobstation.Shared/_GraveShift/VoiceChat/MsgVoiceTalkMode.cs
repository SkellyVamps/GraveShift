// SPDX-License-Identifier: AGPL-3.0-or-later

using Lidgren.Network;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// Client to server: the talking mode the player has chosen. The server ignores values it does not know.
/// </summary>
public sealed class MsgVoiceTalkMode : NetMessage
{
    public override MsgGroups MsgGroup => MsgGroups.Command;

    // Ordered, so that quick presses of the key cannot arrive the wrong way round.
    public override NetDeliveryMethod DeliveryMethod => NetDeliveryMethod.ReliableOrdered;

    public VoiceTalkMode Mode;

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
        Mode = (VoiceTalkMode) buffer.ReadByte();
    }

    public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
    {
        buffer.Write((byte) Mode);
    }
}
