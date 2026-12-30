// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Stacks;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.StationGoals.Conditions;

/// <summary>
/// Station goal condition: sell a number of matching items through cargo.
/// Items match by stack type if <see cref="StackTypes"/> is set, otherwise by whitelist and blacklist.
/// A stack counts as its amount. Nothing that Cargo can order should match, or the crew can buy it
/// and sell it back for the reward.
/// </summary>
[RegisterComponent, Access(typeof(StationGoalSalesConditionSystem))]
public sealed partial class StationGoalItemsSoldConditionComponent : Component
{
    /// <summary>
    /// Entities that count. Ignored when <see cref="StackTypes"/> is set.
    /// </summary>
    [DataField]
    public EntityWhitelist? Whitelist;

    /// <summary>
    /// Entities that never count. Ignored when <see cref="StackTypes"/> is set.
    /// </summary>
    [DataField]
    public EntityWhitelist? Blacklist;

    /// <summary>
    /// Entity prototypes that never count, whatever the other filters say. For things a filter
    /// would match but that vending machines or cargo crates hand out.
    /// </summary>
    [DataField]
    public HashSet<EntProtoId> Excluded = new();

    /// <summary>
    /// Stack types that count.
    /// </summary>
    [DataField]
    public List<ProtoId<StackPrototype>> StackTypes = new();

    /// <summary>
    /// How many items must be sold.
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
    /// Items sold since the goal was assigned.
    /// </summary>
    [DataField]
    public int Sold;
}
