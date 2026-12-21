// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared.DeviceLinking.Events;

[ByRefEvent]
public readonly record struct SignalReceivedEvent(string Port, EntityUid? Trigger = null);

[ByRefEvent]
public readonly record struct SignalReceivedEvent<T>(string Port, T Data, EntityUid? Trigger = null) where T : ISignalNetworkPayload;
