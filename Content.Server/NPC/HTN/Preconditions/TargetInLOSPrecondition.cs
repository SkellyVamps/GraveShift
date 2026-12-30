// SPDX-License-Identifier: MIT

using Content.Shared.Interaction;
using Content.Shared.Stealth;
using Content.Shared.Physics;
using Content.Shared.Stealth.Components;

namespace Content.Server.NPC.HTN.Preconditions;

public sealed partial class TargetInLOSPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private StealthSystem _stealth = default!; // goob edit

    [DataField("targetKey")]
    public string TargetKey = "Target";

    [DataField("rangeKey")]
    public string RangeKey = "RangeKey";

    [DataField("opaqueKey")]
    public bool UseOpaqueForLOSChecksKey = true;

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);

        if (!blackboard.TryGetValue<EntityUid>(TargetKey, out var target, _entManager))
            return false;

        // goob edit - stealthed entities can't be seen by npcs
        if (_entManager.TryGetComponent<InStealthComponent>(target, out var stealth) && _stealth.GetVisibility(target, stealth) <= stealth.Data.ExamineThreshold)
            return false;

        var range = blackboard.GetValueOrDefault<float>(RangeKey, _entManager);
        var collisionGroup = UseOpaqueForLOSChecksKey ? CollisionGroup.Opaque : (CollisionGroup.Impassable | CollisionGroup.InteractImpassable);

        return _interaction.InRangeUnobstructed(owner, target, range, collisionGroup);
    }
}
