// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;

namespace Content.Shared.Humanoid.Markings;

// Official has these in its file.
public sealed partial class MarkingPrototype
{
    /// <summary>
    /// Limits the colours that this marking may have.
    /// </summary>
    [DataField]
    public ISkinColorationStrategy? Strategy;

    /// <summary>
    /// Whether a picture of this marking always has the colour that its rules give.
    /// </summary>
    public bool HasForcedColorLayer()
    {
        return Sprites.Any(layer => layer.ForcedColoring);
    }

    /// <summary>
    /// How many colours this marking has: one for each picture.
    /// </summary>
    public int GetColorCount()
    {
        return Sprites.Count;
    }
}
