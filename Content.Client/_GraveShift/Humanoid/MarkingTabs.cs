// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Body;
using Content.Shared.Humanoid;
using Robust.Shared.Prototypes;

namespace Content.Client._GraveShift.Humanoid;

/// <summary>
/// The order of the tabs in the marking window: from head to foot, and hair before everything else on the head.
/// </summary>
public static class MarkingTabs
{
    private static readonly List<ProtoId<OrganCategoryPrototype>> Organs = new()
    {
        "Head",
        "Eyes",
        "Torso",
        "Groin",
        "ArmLeft",
        "ArmRight",
        "HandLeft",
        "HandRight",
        "LegLeft",
        "LegRight",
        "FootLeft",
        "FootRight",
    };

    public static int GetPlace(ProtoId<OrganCategoryPrototype> organ)
    {
        var place = Organs.IndexOf(organ);
        return place < 0 ? Organs.Count : place;
    }

    public static int GetPlace(HumanoidVisualLayers layer)
    {
        return layer switch
        {
            HumanoidVisualLayers.Hair => 0,
            HumanoidVisualLayers.FacialHair => 1,
            _ => 2,
        };
    }
}
