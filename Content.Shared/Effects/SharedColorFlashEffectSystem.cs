// SPDX-License-Identifier: MIT

using Robust.Shared.Player;

namespace Content.Shared.Effects;

public abstract class SharedColorFlashEffectSystem : EntitySystem
{
    /// <summary>
    /// Causes the effect on entities.
    /// </summary>
    /// <param name="color"></param>
    /// <param name="entities"></param>
    /// <param name="filter"></param>
    /// <param name="animationLength">EE Plasmeme Change - optional override for the animation length.</param>
    public abstract void RaiseEffect(Color color, List<EntityUid> entities, Filter filter, float? animationLength = null); // EE Plasmeme Change
}
