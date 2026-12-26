// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared._GraveShift.Skills;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.Skills;

// When penalties are off for everyone: on a quiet round, and in a skill nobody alive on the crew is trained in.
// The crew is looked at when the round starts and then every minute. A change must be there at two looks in a
// row, so that a death and a cloning do not switch rules on and off.
public sealed partial class CrewSkillsSystem
{
    [Dependency] private MobStateSystem _mobState = default!;

    public static readonly TimeSpan CrewCheckInterval = TimeSpan.FromMinutes(1);

    private int _smallCrew;
    private bool _needSpecialist;

    private TimeSpan _nextCrewCheck;

    // False until the crew of this round has been looked at once: no penalties before that.
    private bool _crewChecked;
    private bool _quiet = true;
    private bool _quietPending;
    private readonly HashSet<ProtoId<CrewSkillPrototype>> _noSpecialist = new();
    private readonly HashSet<ProtoId<CrewSkillPrototype>> _noSpecialistPending = new();

    private void InitializeCrew()
    {
        SubscribeLocalEvent<RulePlayerJobsAssignedEvent>(OnJobsAssigned);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);

        Subs.CVar(_cfg, CrewSkillCVars.SmallCrew, value =>
        {
            _smallCrew = value;
            CheckCrewAfterSetting();
        }, true);
        Subs.CVar(_cfg, CrewSkillCVars.NeedSpecialist, value =>
        {
            _needSpecialist = value;
            CheckCrewAfterSetting();
        }, true);
    }

    private void CheckCrewAfterSetting()
    {
        // Before the first look of a round there is nothing to correct.
        if (_crewChecked)
            CheckCrew(true);
    }

    private void OnJobsAssigned(RulePlayerJobsAssignedEvent ev)
    {
        CheckCrew(true);
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _crewChecked = false;
        _quiet = true;
        _quietPending = false;
        _noSpecialist.Clear();
        _noSpecialistPending.Clear();
        _nextCrewCheck = TimeSpan.Zero;
        ClearLessons();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        UpdateLessons();
        UpdateApprentices();

        if (_ticker.RunLevel != GameRunLevel.InRound || _timing.CurTime < _nextCrewCheck)
            return;

        CheckCrew(!_crewChecked);
    }

    /// <summary>
    /// Looks at the living crew and decides which penalties are off for everyone.
    /// </summary>
    /// <param name="atOnce">Take what is found over now, instead of waiting for a second look to agree.</param>
    public void CheckCrew(bool atOnce)
    {
        _nextCrewCheck = _timing.CurTime + CrewCheckInterval;
        _crewChecked = true;

        var (count, trained) = LookAtCrew();
        var changed = false;

        var quiet = _smallCrew > 0 && count <= _smallCrew;
        if (quiet == _quiet)
        {
            _quietPending = false;
        }
        else if (atOnce || _quietPending)
        {
            _quiet = quiet;
            _quietPending = false;
            changed = true;
        }
        else
        {
            _quietPending = true;
        }

        foreach (var skill in _skills)
        {
            var missing = _needSpecialist && !trained.Contains(skill.ID);
            if (missing == _noSpecialist.Contains(skill.ID))
            {
                _noSpecialistPending.Remove(skill.ID);
            }
            else if (atOnce || !_noSpecialistPending.Add(skill.ID))
            {
                _noSpecialistPending.Remove(skill.ID);
                changed = true;

                if (missing)
                    _noSpecialist.Add(skill.ID);
                else
                    _noSpecialist.Remove(skill.ID);
            }
        }

        if (changed || atOnce)
            RefreshAll();
    }

    /// <summary>
    /// How many living crew there are, and the skills at least one of them is visibly trained in. Living crew
    /// are connected players who own a living body and joined in a job of the station: no cyborg, no station
    /// AI, no visitor, no response team. Hidden training never counts, because the rule would give it away.
    /// </summary>
    public (int Count, HashSet<ProtoId<CrewSkillPrototype>> Trained) LookAtCrew()
    {
        var count = 0;
        var trained = new HashSet<ProtoId<CrewSkillPrototype>>();

        var query = EntityQueryEnumerator<CrewSkillRecordComponent, MindComponent>();
        while (query.MoveNext(out _, out var record, out var mind))
        {
            // The owned body, not the attached one: a crew member who looks through a camera drone is alive
            // and a ghost whose body lies in the morgue is not.
            if (record.Job is not { } job
                || !_entries.TryGetValue(job, out var entry)
                || !entry.Crew
                || !_player.TryGetSessionById(mind.UserId, out _)
                || mind.OwnedEntity is not { } body
                || !HasSkills(body)
                || !HasComp<MobStateComponent>(body)
                || _mobState.IsDead(body))
                continue;

            count++;

            foreach (var skill in _skills)
            {
                if (VisibleLevel(record, skill.ID) >= CrewSkillLevel.Skilled)
                    trained.Add(skill.ID);
            }
        }

        return (count, trained);
    }

    /// <summary>
    /// Whether the penalty of a skill applies to people who are Unfamiliar in it, and if not, why.
    /// </summary>
    private CrewSkillPenalty PenaltyOf(ProtoId<CrewSkillPrototype> skill)
    {
        if (!_penalties || !(_strength > 0f))
            return CrewSkillPenalty.SwitchedOff;

        if (!_crewChecked || _quiet)
            return CrewSkillPenalty.QuietRound;

        return _noSpecialist.Contains(skill) ? CrewSkillPenalty.NoSpecialist : CrewSkillPenalty.Applies;
    }
}
