// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Server._GraveShift.StationGoals.Conditions;

/// <summary>
/// Station goal condition that reads a counter the station already keeps and requires it to grow
/// by a target amount after the directive arrives.
/// </summary>
[RegisterComponent, Access(typeof(StationGoalCounterConditionSystem))]
public sealed partial class StationGoalCounterConditionComponent : Component
{
    /// <summary>
    /// The counter that is read.
    /// </summary>
    [DataField(required: true)]
    public StationGoalCounter Counter;

    /// <summary>
    /// How much must be added after the directive arrives.
    /// </summary>
    [DataField(required: true)]
    public StationGoalTarget Target = new();

    /// <summary>
    /// Sentence for the directive. Arguments: required, baseline.
    /// </summary>
    [DataField(required: true)]
    public LocId Task;

    /// <summary>
    /// Status line. Arguments: current, required, baseline.
    /// </summary>
    [DataField(required: true)]
    public LocId Status;

    /// <summary>
    /// Target resolved when the goal was assigned.
    /// </summary>
    [DataField]
    public double Required;

    /// <summary>
    /// Counter value when the goal was assigned.
    /// </summary>
    [DataField]
    public double Baseline;

    /// <summary>
    /// Highest amount added since assignment that was seen so far (count-up counters only).
    /// </summary>
    [DataField]
    public double Best;
}

/// <summary>
/// Counters a <see cref="StationGoalCounterConditionComponent"/> can read.
/// </summary>
public enum StationGoalCounter : byte
{
    /// <summary>
    /// Technologies unlocked on the station's research server.
    /// </summary>
    Technologies,

    /// <summary>
    /// Cargo bounties the station completed.
    /// </summary>
    CargoBounties,

    /// <summary>
    /// Jobs completed from the salvage job board.
    /// </summary>
    SalvageJobs,

    /// <summary>
    /// Combined balance of all station accounts. Follows the live balance.
    /// </summary>
    StationFunds,
}
