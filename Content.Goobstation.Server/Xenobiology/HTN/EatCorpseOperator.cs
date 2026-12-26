using Content.Goobstation.Shared.Xenobiology.Components;
using Content.Goobstation.Shared.Xenobiology.Systems;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Shared.DoAfter;

namespace Content.Goobstation.Server.Xenobiology.HTN;

public sealed partial class EatCorpseOperator : HTNOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private EatCorpseSystem _eatCorpse = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    private EntityQuery<CorpseEaterComponent> _corpseQuery;

    [DataField]
    public string CorpseKey = string.Empty;

    public override void Initialize(IDependencyCollection deps) // GraveShift - HTN operators use IDependencyCollection
    {
        base.Initialize(deps);

        _corpseQuery = _entManager.GetEntityQuery<CorpseEaterComponent>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        base.Update(blackboard, frameTime);

        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var target = blackboard.GetValue<EntityUid>(CorpseKey);

        if (!_corpseQuery.TryComp(owner, out var eater))
            return HTNOperatorStatus.Failed;

        if (eater.LastDoAfterId is { } doAfterId)
        {
            var status = _doAfter.GetStatus(doAfterId);
            if (status == DoAfterStatus.Running)
                return HTNOperatorStatus.Continuing;

            eater.LastDoAfterId = null;
            if (status == DoAfterStatus.Finished)
                return HTNOperatorStatus.Finished;

            return HTNOperatorStatus.Failed;
        }

        if (_eatCorpse.TryEatCorpse(owner, target, eater))
        {
            return HTNOperatorStatus.Continuing;
        }

        return HTNOperatorStatus.Failed;
    }
}
