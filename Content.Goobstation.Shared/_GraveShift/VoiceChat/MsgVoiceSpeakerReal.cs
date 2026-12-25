// SPDX-License-Identifier: AGPL-3.0-or-later

using Lidgren.Network;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// Server to active admins only: who really speaks under a speaker id whose shown name is another one. An empty name
/// clears the id; speaker <see cref="Everyone"/> with an empty name clears them all.
/// </summary>
public sealed class MsgVoiceSpeakerReal : NetMessage
{
    /// <summary>
    /// Never the id of a speaker.
    /// </summary>
    public const ushort Everyone = 0;

    public override MsgGroups MsgGroup => MsgGroups.Command;

    // Ordered, so that a name cannot arrive after the message that clears it.
    public override NetDeliveryMethod DeliveryMethod => NetDeliveryMethod.ReliableOrdered;

    public ushort Speaker;
    public string Name = string.Empty;

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
        Speaker = buffer.ReadUInt16();
        Name = buffer.ReadString();
    }

    public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
    {
        buffer.Write(Speaker);
        buffer.Write(Name);
    }
}
