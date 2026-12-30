// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.Merits;

/// <summary>
/// Raised for everyone after a mind was moved to another job in the service record, with the crew ledger or by
/// an accepted change at the ID card console. Moving back to the job the mind joined as raises it too.
/// </summary>
/// <param name="Mind">The mind that was moved.</param>
/// <param name="From">The job it held until now.</param>
/// <param name="To">The job it holds from now on.</param>
[ByRefEvent]
public readonly record struct MeritJobMovedEvent(EntityUid Mind, ProtoId<JobPrototype> From, ProtoId<JobPrototype> To);
