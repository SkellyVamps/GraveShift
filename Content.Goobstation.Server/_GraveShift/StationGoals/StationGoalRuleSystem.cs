// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.StationEvents.Events;

namespace Content.Goobstation.Server._GraveShift.StationGoals;

/// <summary>
/// The station goal event. It issues the goal when it starts and then stays active for the rest of the
/// round, evaluating the goal. It never ends itself: one rule per round holds the goal, so an admin
/// replacement reuses it and the round history keeps counting it as this round's single occurrence.
/// </summary>
public sealed partial class StationGoalRuleSystem : StationEventSystem<StationGoalRuleComponent>
{
    [Dependency] private StationGoalSystem _goals = default!;

    protected override void Started(Entity<StationGoalRuleComponent, GameRuleComponent> rule, ref GameRuleStartedEvent args)
    {
        base.Started(rule, ref args);

        _goals.IssueFromRule((rule.Owner, rule.Comp1));
    }

    protected override void ActiveTick(EntityUid uid, StationGoalRuleComponent comp, GameRuleComponent gameRule, float frameTime)
    {
        base.ActiveTick(uid, comp, gameRule, frameTime);

        if (comp.Goal is not { } goal || Timing.CurTime < comp.NextEvaluation)
            return;

        comp.NextEvaluation = Timing.CurTime + comp.EvaluateInterval;
        _goals.Evaluate(goal);
    }

    protected override void AppendRoundEndText(Entity<StationGoalRuleComponent> rule, ref RoundEndTextAppendEvent args)
    {
        base.AppendRoundEndText(rule, ref args);

        // Called for ended rules too, so ending the rule mid-round does not lose the verdict.
        if (rule.Comp.Goal is { } goal)
            _goals.AppendRoundEndText(goal, ref args);
    }
}
