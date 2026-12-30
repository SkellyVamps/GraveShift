// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Common._GraveShift.Skills;

/// <summary>
/// Raised on someone who is about to do a step of a surgery. It starts with the speed their surgery speed
/// component gives, 1 without one. A handler may raise it to a better speed, and must not multiply it.
/// </summary>
[ByRefEvent]
public record struct GetSurgeryUserSpeedEvent(float Speed);
