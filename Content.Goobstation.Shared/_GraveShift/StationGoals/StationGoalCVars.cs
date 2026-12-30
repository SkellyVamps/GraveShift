// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Goobstation.Shared._GraveShift.StationGoals;

/// <summary>
/// Settings of the station goal event. All of them are read by the server only.
/// </summary>
[CVarDefs]
public sealed class StationGoalCVars
{
    /// <summary>
    /// When off, the event does nothing when a scheduler picks it and the safety net is off.
    /// Admin commands still work.
    /// </summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("graveshift.station_goal.enabled", true, CVar.SERVERONLY);

    /// <summary>
    /// Whether the event is started by the feature itself when no scheduler has picked it in time.
    /// </summary>
    public static readonly CVarDef<bool> Guarantee =
        CVarDef.Create("graveshift.station_goal.guarantee", true, CVar.SERVERONLY);

    /// <summary>
    /// Start of the window, in minutes of round time, in which the safety net's minute is rolled.
    /// </summary>
    public static readonly CVarDef<float> GuaranteeMinMinutes =
        CVarDef.Create("graveshift.station_goal.guarantee_min_minutes", 25f, CVar.SERVERONLY);

    /// <summary>
    /// End of that window.
    /// </summary>
    public static readonly CVarDef<float> GuaranteeMaxMinutes =
        CVarDef.Create("graveshift.station_goal.guarantee_max_minutes", 45f, CVar.SERVERONLY);

    /// <summary>
    /// Multiplier applied to every goal target.
    /// </summary>
    public static readonly CVarDef<float> Difficulty =
        CVarDef.Create("graveshift.station_goal.difficulty", 1f, CVar.SERVERONLY);

    /// <summary>
    /// Credits paid when a goal is met, unless the goal sets its own amount.
    /// </summary>
    public static readonly CVarDef<int> RewardCredits =
        CVarDef.Create("graveshift.station_goal.reward_credits", 15000, CVar.SERVERONLY);
}
