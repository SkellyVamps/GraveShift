// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Client._GraveShift.Lobby;

/// <summary>
/// Client-local: the job list of the character editor asks whether the coming map lacks a job.
/// Whoever subscribes sets <see cref="Note"/>.
/// </summary>
[ByRefEvent]
public record struct JobMapNoteEvent(ProtoId<JobPrototype> Job)
{
    public string? Note;
}
