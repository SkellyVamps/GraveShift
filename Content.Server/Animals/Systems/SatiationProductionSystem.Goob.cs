// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Animals.Components;

namespace Content.Server.Animals.Systems;

// Goob - ported from EggLayerSystem.Goob.cs (EggLayer was replaced by SatiationProduction upstream)
public sealed partial class SatiationProductionSystem
{
    /// <summary>
    /// Sets the automatic production delay of the producer.
    /// </summary>
    public void SetDelay(Entity<SatiationProductionComponent> ent, TimeSpan delay, TimeSpan? delayMax)
    {
        ent.Comp.Delay = delay;
        ent.Comp.DelayMax = delayMax;

        // Reset the running countdown so the new delay applies immediately.
        ent.Comp.NextProductionTime = _timing.CurTime + GetDelay(ent.Comp);
    }
}
