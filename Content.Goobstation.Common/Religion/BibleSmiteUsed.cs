// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Common.Religion;

/// <summary>
/// Raised on the target once bible smite gets used
/// </summary>
[ByRefEvent]
public record struct BibleSmiteUsed(EntityUid User);
