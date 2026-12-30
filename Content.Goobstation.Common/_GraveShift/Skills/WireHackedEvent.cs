// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Common._GraveShift.Skills;

/// <summary>
/// Raised on someone who just cut or pulsed a wire, after everything the wire itself does. Not raised when the cut
/// failed, and never for mending. Server only.
/// </summary>
/// <param name="Target">The thing with the wires. The wire may have destroyed it.</param>
/// <param name="Cut">True for a cut, false for a pulse.</param>
[ByRefEvent]
public readonly record struct WireHackedEvent(EntityUid Target, bool Cut);
