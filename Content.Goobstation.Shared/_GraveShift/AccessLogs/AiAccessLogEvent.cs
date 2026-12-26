// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._GraveShift.AccessLogs;

/// <summary>
/// Sent to a station AI that asked for the access log of one device. Opens the window with it.
/// </summary>
[Serializable, NetSerializable]
public sealed class AiAccessLogEvent(string device, List<AccessRecord> records, List<AiFaxDestination> faxes) : EntityEventArgs
{
    public readonly string Device = device;

    /// <summary>
    /// The newest comes first.
    /// </summary>
    public readonly List<AccessRecord> Records = records;

    /// <summary>
    /// The fax machines on the station that work right now, by name.
    /// </summary>
    public readonly List<AiFaxDestination> Faxes = faxes;
}

[Serializable, NetSerializable]
public readonly record struct AiFaxDestination(NetEntity Machine, string Name);

/// <summary>
/// Sent by a station AI to fax the log it read last. The server knows which one that was.
/// </summary>
[Serializable, NetSerializable]
public sealed class AiFaxAccessLogEvent(NetEntity machine) : EntityEventArgs
{
    public readonly NetEntity Machine = machine;
}

/// <summary>
/// The station AI chose the access log in the menu of a device.
/// </summary>
[Serializable, NetSerializable]
public sealed class StationAiReadAccessLogEvent : BaseStationAiAction;

public static class AiAccessLog
{
    /// <summary>
    /// Whether the device only lets some people through. The others keep a log too, but the AI doesn't get to read it.
    /// </summary>
    public static bool ChecksIds(this AccessReaderSystem access, EntityUid device)
    {
        return access.GetMainAccessReader(device, out var main) &&
               main.Value.Comp is { Enabled: true } reader &&
               (reader.AccessLists.Count > 0 || reader.AccessKeys.Count > 0);
    }
}
