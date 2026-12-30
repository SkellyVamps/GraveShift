// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.StationGoals.Conditions;

/// <summary>
/// Station goal condition: build new exosuits and keep them intact.
/// </summary>
[RegisterComponent, Access(typeof(StationGoalExosuitsConditionSystem))]
public sealed partial class StationGoalExosuitsConditionComponent : Component
{
    /// <summary>
    /// Exosuit prototypes that do not count.
    /// </summary>
    [DataField]
    public HashSet<EntProtoId> Excluded = new();

    /// <summary>
    /// How many new exosuits are needed.
    /// </summary>
    [DataField(required: true)]
    public StationGoalTarget Target = new();

    /// <summary>
    /// Sentence for the directive. Argument: required.
    /// </summary>
    [DataField(required: true)]
    public LocId Task;

    /// <summary>
    /// Status line. Arguments: current, required.
    /// </summary>
    [DataField(required: true)]
    public LocId Status;

    /// <summary>
    /// Target resolved when the goal was assigned.
    /// </summary>
    [DataField]
    public double Required;

    /// <summary>
    /// Exosuits that already existed when the goal was assigned. They never count.
    /// </summary>
    [ViewVariables]
    public HashSet<EntityUid> Preexisting = new();

    /// <summary>
    /// New exosuits that were seen on the goal's station. Leaving the station later does not un-count them.
    /// </summary>
    [ViewVariables]
    public HashSet<EntityUid> Counted = new();
}
