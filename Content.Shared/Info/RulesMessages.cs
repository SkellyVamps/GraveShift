// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common._GraveShift.Roleplay; // GraveShift
using Lidgren.Network;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared.Info;

/// <summary>
///  Sent by the server when the client connects to sync the client rules and displaying a popup with them if necessitated.
/// </summary>
public sealed class SendRulesInformationMessage : NetMessage
{
    public override MsgGroups MsgGroup => MsgGroups.Command;

    public float PopupTime { get; set; }
    public string CoreRules { get; set; } = string.Empty;
    public bool ShouldShowRules { get; set; }
    public RoleplayLevelInfo RoleplayLevel { get; set; } // GraveShift

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
        PopupTime = buffer.ReadFloat();
        CoreRules = buffer.ReadString();
        ShouldShowRules = buffer.ReadBoolean();
        // GraveShift start
        var level = (RoleplayLevel) buffer.ReadByte();
        var period = buffer.ReadBoolean()
            ? new RoleplayPeriod(new RoleplayWeekTime(buffer.ReadUInt16()), new RoleplayWeekTime(buffer.ReadUInt16()), buffer.ReadString())
            : null;
        RoleplayLevel = new RoleplayLevelInfo(level, period);
        // GraveShift end
    }

    public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
    {
        buffer.Write(PopupTime);
        buffer.Write(CoreRules);
        buffer.Write(ShouldShowRules);
        // GraveShift start
        buffer.Write((byte) RoleplayLevel.Level);
        buffer.Write(RoleplayLevel.MediumPeriod != null);
        if (RoleplayLevel.MediumPeriod is { } period)
        {
            buffer.Write(period.Start.Minutes);
            buffer.Write(period.End.Minutes);
            buffer.Write(period.Zone);
        }
        // GraveShift end
    }
}

/// <summary>
///     Sent by the client when it has accepted the rules.
/// </summary>
public sealed class RulesAcceptedMessage : NetMessage
{
    /// <summary>
    /// Whether or not the player used the "fuckrules" command to skip the rules window countdown.
    /// If true this will create an admin log and a warning the for the admins to see.
    /// </summary>
    public bool FuckRules;

    public override MsgGroups MsgGroup => MsgGroups.Command;

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
        FuckRules = buffer.ReadBoolean();
    }

    public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
    {
        buffer.Write(FuckRules);
    }
}
