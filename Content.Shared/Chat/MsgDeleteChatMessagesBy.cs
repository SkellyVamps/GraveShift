// SPDX-License-Identifier: MIT

using Lidgren.Network;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared.Chat;

public sealed class MsgDeleteChatMessagesBy : NetMessage
{
    public override MsgGroups MsgGroup => MsgGroups.Command;

    public int Key;
    public HashSet<NetEntity> Entities = default!;
    public HashSet<int> MessageKeys = new(); // GraveShift - messages that name no entity

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
        Key = buffer.ReadInt32();

        var entities = buffer.ReadInt32();
        buffer.AssertAtLeastSize(entities * NetMessageExt.SizeOfNetEntity);
        Entities = new HashSet<NetEntity>(entities);

        for (var i = 0; i < entities; i++)
        {
            Entities.Add(buffer.ReadNetEntity());
        }

        // GraveShift start
        var messageKeys = buffer.ReadInt32();
        buffer.AssertAtLeastSize(messageKeys * sizeof(int));
        MessageKeys = new HashSet<int>(messageKeys);

        for (var i = 0; i < messageKeys; i++)
        {
            MessageKeys.Add(buffer.ReadInt32());
        }
        // GraveShift end
    }

    public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
    {
        buffer.Write(Key);

        buffer.Write(Entities.Count);
        foreach (var ent in Entities)
        {
            buffer.Write(ent);
        }

        // GraveShift start
        buffer.Write(MessageKeys.Count);
        foreach (var key in MessageKeys)
        {
            buffer.Write(key);
        }
        // GraveShift end
    }
}
