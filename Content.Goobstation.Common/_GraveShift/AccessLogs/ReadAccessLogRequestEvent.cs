// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Common._GraveShift.AccessLogs;

/// <summary>
/// Raised on a door when somebody wants to read its access log with the door control. The server decides whether they may.
/// </summary>
[ByRefEvent]
public readonly record struct ReadAccessLogRequestEvent(EntityUid User);
