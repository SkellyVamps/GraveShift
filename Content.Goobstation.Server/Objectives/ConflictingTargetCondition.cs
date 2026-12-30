// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Objectives.Components;
using Content.Shared.EntityConditions;
using Content.Shared.Mind;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server.Objectives;

/// <summary>
/// Goobstation - passes if the checked mind and the source (picking) mind have conflicting objectives,
/// i.e. the picker targets someone who has to kill the checked mind or is to be killed by it.
/// Use with <c>inverted: true</c> to filter conflicting targets out.
/// (Formerly ConflictingTargetMindFilter, ported to official's entity conditions.)
/// </summary>
public sealed partial class ConflictingTargetCondition : EntityConditionBase<ConflictingTargetCondition>
{
    public override string EntityConditionGuidebookText(IPrototypeManager prototype)
    {
        return string.Empty;
    }
}

public sealed partial class ConflictingTargetEntityConditionSystem : EntityConditionSystem<MindComponent, ConflictingTargetCondition>
{
    [Dependency] private EntityQuery<TargetObjectiveComponent> _targetQuery = default!;
    [Dependency] private EntityQuery<KillPersonConditionComponent> _killQuery = default!;
    [Dependency] private EntityQuery<MindComponent> _mindQuery = default!;

    protected override void Condition(Entity<MindComponent> entity, ref EntityConditionEvent<ConflictingTargetCondition> args)
    {
        if (!_mindQuery.TryComp(args.SourceEnt, out var pickerMind))
            return;

        foreach (var objective in pickerMind.Objectives)
        {
            if (!_targetQuery.TryComp(objective, out var target) || target.Target is not { } other)
                continue;

            if (HasKillTarget(other, entity.Owner) || HasKillTarget(entity.Owner, other))
            {
                args.Result = true;
                return;
            }
        }
    }

    private bool HasKillTarget(EntityUid killer, EntityUid victim)
    {
        if (!_mindQuery.TryComp(killer, out var killerMind))
            return false;

        foreach (var objective in killerMind.Objectives)
        {
            if (_killQuery.HasComp(objective)
                && _targetQuery.TryComp(objective, out var target)
                && target.Target == victim)
                return true;
        }

        return false;
    }
}
