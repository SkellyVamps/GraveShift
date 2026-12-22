// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Server.StationEvents.Components;
using Content.Goobstation.Server.StationEvents.SecretPlus;
using Content.Server.StationEvents.Components;
using Content.Shared.GameTicking;
using Content.Shared.StationEvents.Components;

namespace Content.Goobstation.Server._GraveShift.StationGoals;

// Safety net: starts the station goal event itself if no scheduler has picked it in time.
public sealed partial class StationGoalSystem
{
    private static readonly TimeSpan GuaranteeCheckInterval = TimeSpan.FromSeconds(15);

    /// <summary>
    /// Round time at which the safety net starts trying. Rolled lazily once per round.
    /// </summary>
    private TimeSpan? _guaranteeAt;

    /// <summary>
    /// Throttle for the safety net check.
    /// </summary>
    private TimeSpan _nextGuaranteeCheck;

    private void ResetGuarantee()
    {
        _guaranteeAt = null;
        _nextGuaranteeCheck = TimeSpan.Zero;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_enabled
            || !_guarantee
            || _ticker.RunLevel != GameRunLevel.InRound
            || _timing.CurTime < _nextGuaranteeCheck)
            return;

        _nextGuaranteeCheck = _timing.CurTime + GuaranteeCheckInterval;

        if (_guaranteeAt == null)
        {
            var min = Math.Min(_guaranteeMin, _guaranteeMax);
            var max = Math.Max(_guaranteeMin, _guaranteeMax);
            var minute = max > min ? _random.NextFloat(min, max) : min;
            var speedup = _events.EventSpeedup > 0 ? _events.EventSpeedup : 1f;
            _guaranteeAt = TimeSpan.FromMinutes(Math.Max(minute, 0f) / speedup);
        }

        var now = _ticker.RoundDuration();
        if (now < _guaranteeAt || !AnySchedulerActive())
            return;

        TryStartGuaranteedGoal(_player.PlayerCount + _events.PlayerCountBias, now);
    }

    /// <summary>
    /// Starts the station goal event if the event manager would let a scheduler run it right now:
    /// not yet run this round, enough players, past its earliest start, round not ending, not an ignored rule.
    /// </summary>
    public bool TryStartGuaranteedGoal(int playerCount, TimeSpan roundTime)
    {
        if (!_events.EventsEnabled
            || !ProtoMan.Resolve(Rule, out var proto)
            || !proto.TryComp<StationEventComponent>(out var stationEvent, EntityManager.ComponentFactory)
            || !_events.CanRun(proto, stationEvent, playerCount, roundTime))
            return false;

        return _ticker.StartGameRule(Rule, out _);
    }

    /// <summary>
    /// Whether any event scheduler rule is running. Keeps the safety net out of sandbox
    /// and other presets that have no random events.
    /// </summary>
    private bool AnySchedulerActive()
    {
        return _ticker.IsGameRuleActive<BasicStationEventSchedulerComponent>()
               || _ticker.IsGameRuleActive<RampingStationEventSchedulerComponent>()
               || _ticker.IsGameRuleActive<SecretPlusComponent>()
               || _ticker.IsGameRuleActive<GameDirectorComponent>();
    }
}
