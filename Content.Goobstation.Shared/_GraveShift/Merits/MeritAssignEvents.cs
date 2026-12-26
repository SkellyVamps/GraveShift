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

/// <summary>
/// Raised on the server before the ID card console writes a picked job to the station record of a card. The
/// card is written either way. Not raised for a save with no job picked: such a save gives the record the
/// card's title only when it changes that title, whoever makes it.
/// </summary>
/// <param name="Card">The card being written.</param>
/// <param name="NewJob">The job being written.</param>
/// <param name="Actor">Whoever is using the console.</param>
[ByRefEvent]
public record struct IdCardJobRecordAttemptEvent(
    EntityUid Card,
    ProtoId<JobPrototype> NewJob,
    EntityUid Actor)
{
    /// <summary>
    /// Set by a handler: the station record keeps its job and job title (the name is still written), and no
    /// <see cref="IdCardJobWrittenEvent"/> follows.
    /// </summary>
    public bool KeepRecordJob;
}

/// <summary>
/// Raised on the server when the ID card console tells its window which job a card stands for. A card can
/// carry a job that its station record did not follow; the window has to show that one, or the old job can
/// not be picked again to restore the card.
/// </summary>
/// <param name="Card">The card in the console.</param>
/// <param name="Job">The job to show. A handler may replace it.</param>
[ByRefEvent]
public record struct IdCardJobShownEvent(EntityUid Card, ProtoId<JobPrototype> Job);
