// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Access.Components;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._GraveShift.AccessLogs;

/// <summary>
/// Sent to a station AI that asked for the access log of one device. Opens the window with it.
/// </summary>
[Serializable, NetSerializable]
public sealed class AiAccessLogEvent(string device, List<AccessRecord> records) : EntityEventArgs
{
    public readonly string Device = device;

    /// <summary>
    /// The newest comes first.
    /// </summary>
    public readonly List<AccessRecord> Records = records;
}
