using Content.Goobstation.Common.Footprints;
using Content.Shared.Fluids;
using Robust.Client.GameObjects;

namespace Content.Client.Fluids;

public sealed partial class PuddleSystem
{
    /// <summary>
    /// Tints a footprint with its solution colour.
    /// Returns false if the entity is not a footprint, so the caller handles it as a regular puddle.
    /// </summary>
    private bool UpdateFootprintSprite(Entity<SpriteComponent> ent, IReadOnlyDictionary<Enum, object> appearanceData)
    {
        if (!HasComp<FootprintComponent>(ent))
            return false;

        if (appearanceData.TryGetValue(PuddleVisuals.SolutionColor, out var footprintColor))
            _sprite.SetColor(ent.AsNullable(), ((Color) footprintColor).WithAlpha(0.7f));

        return true;
    }
}
