// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Server.Implants.Components;
using Content.Shared.Implants.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server.Implants.Systems;

public sealed partial class NutrimentPumpImplantSystem : EntitySystem
{
    [Dependency] private SatiationSystem _satiation = default!; // Goob - Hunger/Thirst were merged into Satiation upstream (#34166)
    [Dependency] private IGameTiming _gameTiming = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<ImplantedComponent>();
        while (query.MoveNext(out var uid, out var implantedComponent))
        {
            foreach (var containedEntity in implantedComponent.ImplantContainer.ContainedEntities)
            {
                if (!TryComp<NutrimentPumpImplantComponent>(containedEntity, out var pumpImplant))
                    continue;

                if (pumpImplant.NextExecutionTime > _gameTiming.CurTime)
                    continue;

                if (TryComp<SatiationComponent>(uid, out var satiation))
                {
                    _satiation.ModifyValue((uid, satiation), SatiationSystem.Hunger, pumpImplant.FoodRate);
                    _satiation.ModifyValue((uid, satiation), SatiationSystem.Thirst, pumpImplant.DrinkRate);
                }

                pumpImplant.NextExecutionTime = _gameTiming.CurTime + pumpImplant.ExecutionInterval;
            }
        }
    }
}
