// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Server._GraveShift.StationGoals.Conditions;

/// <summary>
/// Station goal condition: sell an amount of energy with power transmission lasers.
/// </summary>
[RegisterComponent, Access(typeof(StationGoalPowerExportConditionSystem))]
public sealed partial class StationGoalPowerExportConditionComponent : Component
{
    /// <summary>
    /// How much energy must be sold, in joules.
    /// </summary>
    [DataField(required: true)]
    public StationGoalTarget Target = new();

    /// <summary>
    /// Sentence for the directive. Argument: required (joules).
    /// </summary>
    [DataField(required: true)]
    public LocId Task;

    /// <summary>
    /// Status line. Arguments: current, required (joules).
    /// </summary>
    [DataField(required: true)]
    public LocId Status;

    /// <summary>
    /// Target resolved when the goal was assigned, in joules.
    /// </summary>
    [DataField]
    public double Required;

    /// <summary>
    /// Energy sold since the goal was assigned, in joules.
    /// </summary>
    [DataField]
    public double Transmitted;

    /// <summary>
    /// Total energy last seen on each power transmission laser.
    /// </summary>
    [ViewVariables]
    public Dictionary<EntityUid, double> Seen = new();
}
