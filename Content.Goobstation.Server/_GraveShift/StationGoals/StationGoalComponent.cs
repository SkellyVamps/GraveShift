// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Cargo.Prototypes;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.StationGoals;

/// <summary>
/// Definition and runtime state of a station goal. Goals are entity prototypes; what has to be done is
/// described by the condition components next to this one.
/// </summary>
[RegisterComponent, Access(typeof(StationGoalSystem))]
public sealed partial class StationGoalComponent : Component
{
    /// <summary>
    /// Name of the goal.
    /// </summary>
    [DataField(required: true)]
    public LocId Name;

    /// <summary>
    /// One sentence shown in the announcement and at round end.
    /// </summary>
    [DataField(required: true)]
    public LocId Summary;

    /// <summary>
    /// Paragraph printed on the directive.
    /// </summary>
    [DataField(required: true)]
    public LocId Briefing;

    /// <summary>
    /// Relative chance of this goal among the goals that are possible. Zero means never picked at random.
    /// </summary>
    [DataField]
    public float Weight = 1f;

    /// <summary>
    /// Fewest living crew for this goal to be offered.
    /// </summary>
    [DataField]
    public int MinPlayers;

    /// <summary>
    /// Every listed department needs at least one living member.
    /// </summary>
    [DataField]
    public List<ProtoId<DepartmentPrototype>> RequiredDepartments = new();

    /// <summary>
    /// At least one living crew member must hold any one of these jobs.
    /// </summary>
    [DataField]
    public List<ProtoId<JobPrototype>> RequiredJobs = new();

    /// <summary>
    /// The goal is only offered while Lavaland exists.
    /// </summary>
    [DataField]
    public bool RequiresLavaland;

    /// <summary>
    /// Credits paid on completion. Null uses the reward CVar, zero pays nothing.
    /// </summary>
    [DataField]
    public int? RewardCredits;

    /// <summary>
    /// Account that receives the reward. Null splits it with the station's normal distribution.
    /// </summary>
    [DataField]
    public ProtoId<CargoAccountPrototype>? RewardAccount;

    /// <summary>
    /// The station this goal was given to.
    /// </summary>
    [DataField]
    public EntityUid? Station;

    /// <summary>
    /// Round time at which the goal was issued.
    /// </summary>
    [DataField]
    public TimeSpan IssuedAt;

    /// <summary>
    /// Living crew counted when the goal was issued.
    /// </summary>
    [DataField]
    public int CrewAtIssue;

    /// <summary>
    /// Four-digit number printed on the directive.
    /// </summary>
    [DataField]
    public int Reference;

    /// <summary>
    /// Reward resolved when the goal was issued, so the directive and the payout agree.
    /// </summary>
    [DataField]
    public int Credits;

    /// <summary>
    /// Whether the goal has been met. Never goes back to false.
    /// </summary>
    [DataField]
    public bool Completed;

    /// <summary>
    /// Round time at which the goal was met.
    /// </summary>
    [DataField]
    public TimeSpan? CompletedAt;

    /// <summary>
    /// Overall progress from 0 to 1 at the last evaluation.
    /// </summary>
    [DataField]
    public float Progress;
}
