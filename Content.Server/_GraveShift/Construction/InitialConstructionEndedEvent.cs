// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server._GraveShift.Construction;

/// <summary>
/// Raised on a builder once for every item or structure they started on, after everything else about it is done.
/// Nothing is raised for one that could not be started.
/// </summary>
/// <param name="Built">The finished thing, or null if the work was interrupted.</param>
[ByRefEvent]
public readonly record struct InitialConstructionEndedEvent(EntityUid? Built);
