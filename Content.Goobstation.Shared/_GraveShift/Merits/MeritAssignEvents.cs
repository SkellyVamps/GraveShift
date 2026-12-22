// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.Merits;

/// <summary>
/// Raised on the server when the ID card console has written a job to a card: the job is on the card (or its
/// station record) already. The service record uses it to follow a transfer.
/// </summary>
/// <param name="Card">The card that was written.</param>
/// <param name="PreviousJob">The job the card stood for before the write. Null when it stood for none.</param>
/// <param name="NewJob">The job that was written.</param>
/// <param name="Actor">Whoever used the console.</param>
[ByRefEvent]
public readonly record struct IdCardJobWrittenEvent(
    EntityUid Card,
    ProtoId<JobPrototype>? PreviousJob,
    ProtoId<JobPrototype> NewJob,
    EntityUid Actor);
