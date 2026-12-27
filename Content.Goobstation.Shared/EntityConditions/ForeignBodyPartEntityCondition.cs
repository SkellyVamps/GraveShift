using Content.Shared.Body.Systems;
using Content.Shared.EntityConditions;
using Content.Shared.Humanoid;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared.EntityConditions;

public sealed partial class ForeignBodyPartEntityConditionSystem : EntityConditionSystem<HumanoidAppearanceComponent, ForeignBodyPartCondition>
{
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedHumanoidAppearanceSystem _humanoid = default!; // GraveShift

    protected override void Condition(Entity<HumanoidAppearanceComponent> entity, ref EntityConditionEvent<ForeignBodyPartCondition> args)
    {
        if (!_humanoid.TryGetSpecies(entity, out var species)) // GraveShift
            return;

        foreach (var (_, part) in _body.GetBodyChildren(entity))
        {
            if (string.IsNullOrEmpty(part.Species) || part.Species == species.Id)
                continue;

            args.Result = true;
            return;
        }
    }
}

public sealed partial class ForeignBodyPartCondition : EntityConditionBase<ForeignBodyPartCondition>
{
    public override string EntityConditionGuidebookText(IPrototypeManager prototype)
    {
        return string.Empty;
    }
}
