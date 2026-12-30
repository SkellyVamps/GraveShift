// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Goobstation.Server._GraveShift.StationGoals;

/// <summary>
/// Game rule of the station goal event. One rule issues the round's station goal and keeps ticking it
/// until the round ends; any further rule of this kind started in the same round stays inert.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(StationGoalRuleSystem), typeof(StationGoalSystem))]
public sealed partial class StationGoalRuleComponent : Component
{
    /// <summary>
    /// Set by the admin command before the rule starts. Null means a weighted random pick.
    /// </summary>
    [DataField]
    public EntProtoId<StationGoalComponent>? ForcedGoal;

    /// <summary>
    /// Set by the admin command: issue even when the feature is switched off by CVar.
    /// </summary>
    [DataField]
    public bool AdminSent;

    /// <summary>
    /// Where the directive is printed.
    /// </summary>
    [DataField]
    public StationGoalDelivery Delivery = StationGoalDelivery.Command;

    /// <summary>
    /// False makes the announcement only say that a directive arrived.
    /// </summary>
    [DataField]
    public bool AnnounceDetails = true;

    /// <summary>
    /// True once this rule has run its issue step, whether or not a goal could be assigned.
    /// Any other rule that starts later in the round stays inert.
    /// </summary>
    [DataField]
    public bool Issued;

    /// <summary>
    /// The goal entity this rule holds, if any.
    /// </summary>
    [DataField]
    public EntityUid? Goal;

    /// <summary>
    /// How often the goal's progress is evaluated.
    /// </summary>
    [DataField]
    public TimeSpan EvaluateInterval = TimeSpan.FromSeconds(10);

    /// <summary>
    /// When the goal is evaluated next.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextEvaluation;
}

/// <summary>
/// Which fax machines receive the station goal directive.
/// </summary>
public enum StationGoalDelivery : byte
{
    /// <summary>
    /// Marked fax machines and fax machines that receive nuke codes; one random station fax if there are none.
    /// </summary>
    Command,

    /// <summary>
    /// Every fax machine on the station.
    /// </summary>
    All,
}
