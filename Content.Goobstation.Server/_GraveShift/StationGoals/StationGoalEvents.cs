// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.StationGoals;

/// <summary>
/// Raised on a freshly spawned candidate goal. A condition cancels when its data source is missing
/// (no research server, no bank account, no job board...). Cancelled candidates are deleted.
/// </summary>
[ByRefEvent]
public record struct StationGoalRequirementCheckEvent(EntityUid Station, StationGoalCrew Crew, bool Cancelled = false);

/// <summary>
/// Raised on a goal once it is accepted: conditions resolve their targets and record baselines.
/// </summary>
[ByRefEvent]
public readonly record struct StationGoalAssignedEvent(EntityUid Station, StationGoalCrew Crew);

/// <summary>
/// Raised on a goal whenever its progress is needed. Every condition adds exactly one entry,
/// even when its data source has vanished.
/// </summary>
[ByRefEvent]
public readonly record struct StationGoalGetProgressEvent(EntityUid Station, List<StationGoalProgressEntry> Entries);

/// <summary>
/// One objective of a goal. Both texts are already localised.
/// </summary>
/// <param name="Task">Sentence for the directive.</param>
/// <param name="Status">Line for examine and the round-end summary.</param>
/// <param name="Fraction">Progress from 0 to 1.</param>
public readonly record struct StationGoalProgressEntry(string Task, string Status, float Fraction);

/// <summary>
/// The living crew, counted when a goal is picked.
/// </summary>
public sealed class StationGoalCrew
{
    /// <summary>
    /// Living crew with a body, plus the debug player bias.
    /// </summary>
    public int Players;

    /// <summary>
    /// Living crew per department.
    /// </summary>
    public readonly Dictionary<ProtoId<DepartmentPrototype>, int> Departments = new();

    /// <summary>
    /// Living crew per job.
    /// </summary>
    public readonly Dictionary<ProtoId<JobPrototype>, int> Jobs = new();
}
