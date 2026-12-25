using Content.Server._DV.StationEvents.Components;
using Content.Server.GameTicking.Rules.Components;
using Content.Server.StationEvents.Components;
using Content.Server.StationEvents.Events;
using Content.Shared.StationEvents.Events;
using Content.Shared.GameTicking.Components;
using Robust.Shared.Random;

namespace Content.Server._DV.StationEvents.Events;

public sealed class RandomMultipleSpawnRule : StationEventSystem<RandomMultipleSpawnRuleComponent>
{
    [Dependency] private readonly IRobustRandom _random = default!;

    protected override void Started(Entity<RandomMultipleSpawnRuleComponent, GameRuleComponent> rule, ref GameRuleStartedEvent args)
    {
        base.Started(rule, ref args);

        var comp = rule.Comp1;
        var amount = _random.Next(comp.MinAmount, comp.MaxAmount);
        for (int i = 0; i < amount; i++)
        {
            if (TryFindRandomTile(out _, out _, out _, out var coords))
            {
                Sawmill.Info($"Spawning {comp.Prototype} at {coords}");
                SpawnAttachedTo(comp.Prototype, coords);
            }
        }
    }
}
