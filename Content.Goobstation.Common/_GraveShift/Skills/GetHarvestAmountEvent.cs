// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Common._GraveShift.Skills;

/// <summary>
/// Raised on whoever harvests a plant, before the produce appears. A plant that harvests itself is its own user. The
/// harvest is predicted, so a handler must come to the same result on the server and on the client.
/// </summary>
/// <param name="Plant">The plant that is harvested.</param>
/// <param name="Amount">How many items the harvest gives.</param>
[ByRefEvent]
public record struct GetHarvestAmountEvent(EntityUid Plant, int Amount);
