// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Shared._GraveShift.Skills;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Polymorph.Components;
using Content.Shared.Stealth.Components;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.Skills;

// Working right next to a trained colleague lifts the penalty from some timed work. Which work that is stands in the
// effects file.
//
// Only what a colleague visibly knows counts. If hidden training helped, a chosen antagonist would be found out by
// whoever works beside them.
public sealed partial class CrewSkillsSystem
{
    [Dependency] private SharedContainerSystem _container = default!;

    /// <summary>
    /// How often the server looks who works beside whom.
    /// </summary>
    public static readonly TimeSpan ApprenticeCheckInterval = TimeSpan.FromSeconds(1);

    private TimeSpan _nextApprenticeCheck;

    // The skills with work a colleague can help with. Read once from the prototypes.
    private readonly HashSet<ProtoId<CrewSkillPrototype>> _apprenticeSkills = new();

    // Everyone who can help now. Only used within one check, kept to save memory.
    private readonly List<(EntityUid Body, ProtoId<CrewSkillPrototype> Skill)> _helpers = new();

    private void UpdateApprentices()
    {
        if (_timing.CurTime >= _nextApprenticeCheck)
            CheckApprentices();
    }

    /// <summary>
    /// Looks who with an active penalty has a trained colleague right beside them, and puts what changed on their body.
    /// </summary>
    public void CheckApprentices()
    {
        _nextApprenticeCheck = _timing.CurTime + ApprenticeCheckInterval;

        if (!_enabled)
            return;

        _helpers.Clear();
        var helpers = EntityQueryEnumerator<CrewSkillRecordComponent, MindComponent>();
        while (helpers.MoveNext(out _, out var record, out var mind))
        {
            if (mind.OwnedEntity is not { } body || !CanHelp(body))
                continue;

            foreach (var skill in _apprenticeSkills)
            {
                if (VisibleLevel(record, skill) >= CrewSkillLevel.Skilled)
                    _helpers.Add((body, skill));
            }
        }

        var apprentices = EntityQueryEnumerator<CrewSkillRecordComponent, MindComponent>();
        while (apprentices.MoveNext(out var mindId, out var record, out var mind))
        {
            if (mind.OwnedEntity is not { } body || !TryComp<CrewSkillsComponent>(body, out var skills))
                continue;

            var changed = false;
            foreach (var skill in _apprenticeSkills)
            {
                var helped = skills.Penalties.GetValueOrDefault(skill) == CrewSkillPenalty.Applies && HasHelper(body, skill);
                changed |= helped ? record.Helped.Add(skill) : record.Helped.Remove(skill);
            }

            if (changed)
                Refresh(mindId);
        }
    }

    /// <summary>
    /// Whether someone could help a colleague: conscious, with their player in this body and out in the open. Whoever
    /// hides in a locker, behind a disguise, under a cloak or as an animal is neither at anyone's side nor given away.
    /// </summary>
    private bool CanHelp(EntityUid body)
    {
        return IsPresent(body)
               && HasComp<MindExaminableComponent>(body)
               && !HasComp<ChameleonDisguisedComponent>(body)
               && !HasComp<InStealthComponent>(body)
               && !_container.IsEntityInContainer(body);
    }

    private bool HasHelper(EntityUid body, ProtoId<CrewSkillPrototype> skill)
    {
        return !_container.IsEntityInContainer(body)
               && _helpers.Any(helper => helper.Skill == skill && helper.Body != body && AreAdjacent(helper.Body, body));
    }
}
