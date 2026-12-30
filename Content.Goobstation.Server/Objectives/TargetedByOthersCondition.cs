// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Objectives.Components;
using Content.Shared.EntityConditions;
using Content.Shared.Mind;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server.Objectives;

/// <summary>
/// Goobstation - passes if a mind other than the source (picking) mind has an objective targeting the checked mind
/// which passes <see cref="Whitelist"/>.
/// (Formerly TargetedByOthersMindFilter, ported to official's entity conditions.)
/// </summary>
public sealed partial class TargetedByOthersCondition : EntityConditionBase<TargetedByOthersCondition>
{
    [DataField(required: true)]
    public EntityWhitelist Whitelist = new();

    public override string EntityConditionGuidebookText(IPrototypeManager prototype)
    {
        return string.Empty;
    }
}

public sealed partial class TargetedByOthersEntityConditionSystem : EntityConditionSystem<MindComponent, TargetedByOthersCondition>
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private EntityQuery<TargetObjectiveComponent> _targetQuery = default!;

    protected override void Condition(Entity<MindComponent> entity, ref EntityConditionEvent<TargetedByOthersCondition> args)
    {
        var query = EntityQueryEnumerator<MindComponent>();
        while (query.MoveNext(out var otherUid, out var other))
        {
            if (otherUid == args.SourceEnt || otherUid == entity.Owner)
                continue;

            foreach (var objective in other.Objectives)
            {
                if (_targetQuery.TryComp(objective, out var target)
                    && target.Target == entity.Owner
                    && _whitelist.IsWhitelistPass(args.Condition.Whitelist, objective))
                {
                    args.Result = true;
                    return;
                }
            }
        }
    }
}
