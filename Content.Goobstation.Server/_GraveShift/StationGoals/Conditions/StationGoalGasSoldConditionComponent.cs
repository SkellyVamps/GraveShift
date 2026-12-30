// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Atmos;

namespace Content.Goobstation.Server._GraveShift.StationGoals.Conditions;

/// <summary>
/// Station goal condition: sell gas canisters holding a total amount of the listed gases.
/// </summary>
[RegisterComponent, Access(typeof(StationGoalSalesConditionSystem))]
public sealed partial class StationGoalGasSoldConditionComponent : Component
{
    /// <summary>
    /// Gases that count.
    /// </summary>
    [DataField(required: true)]
    public HashSet<Gas> Gases = new();

    /// <summary>
    /// How many moles must be sold in total.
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
    /// Moles of the listed gases sold since the goal was assigned.
    /// </summary>
    [DataField]
    public double Sold;
}
