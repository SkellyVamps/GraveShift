// SPDX-License-Identifier: MIT

using System.Linq;

namespace Content.Shared.Humanoid.Markings;

/// <summary>
///     Colors marking in color of first defined marking from specified category (in e.x. from Hair category)
/// </summary>
public sealed partial class CategoryColoring : LayerColoringType
{
    [DataField("category", required: true)]
    public MarkingCategories Category;

    public override Color? GetCleanColor(Color? skin, Color? eyes, List<Marking> otherMarkings)
    {
        // GraveShift start - official takes the first marking of any kind. Here the list can hold the whole body.
        var manager = IoCManager.Resolve<MarkingManager>();
        foreach (var marking in otherMarkings)
        {
            if (manager.TryGetMarking(marking, out var prototype) && prototype.MarkingCategory == Category)
                return marking.MarkingColors.FirstOrDefault();
        }

        return null;
        // GraveShift end
    }
}
