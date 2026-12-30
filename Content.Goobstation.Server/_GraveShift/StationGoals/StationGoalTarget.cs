// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Server._GraveShift.StationGoals;

/// <summary>
/// A goal target that scales with the number of living crew when the goal is issued.
/// </summary>
[DataDefinition]
public sealed partial class StationGoalTarget
{
    /// <summary>
    /// Target with no crew at all.
    /// </summary>
    [DataField(required: true)]
    public double Base;

    /// <summary>
    /// Added for every living crew member.
    /// </summary>
    [DataField]
    public double PerPlayer;

    /// <summary>
    /// Upper limit of the target, if any.
    /// </summary>
    [DataField]
    public double? Max;

    /// <summary>
    /// The target is rounded to a multiple of this and is never below one step.
    /// </summary>
    [DataField]
    public double Step = 1;
}
