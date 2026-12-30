// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Body;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Shared.Humanoid;

public sealed partial class HumanoidCharacterAppearance
{
    /// <summary>
    /// How likely the random button gives a layer a marking. One at most.
    /// </summary>
    public const float RandomMarkingChance = 0.3f;

    /// <summary>
    /// The first marking on a layer, the one that lies on top. Null if there is none, for example the hair of somebody bald.
    /// </summary>
    public Marking? GetMarking(HumanoidVisualLayers layer)
    {
        foreach (var layers in Markings.Values)
        {
            if (layers.TryGetValue(layer, out var markings) && markings.Count > 0)
                return markings[0];
        }

        return null;
    }

    /// <summary>
    /// The hair or the beard, or null if there is none. Unlike <see cref="GetMarking"/> it doesn't take the comb of a Vox, which is
    /// on the same layer, for the hair.
    /// </summary>
    public Marking? GetStyle(HumanoidVisualLayers layer)
    {
        var manager = IoCManager.Resolve<MarkingManager>();
        var category = MarkingCategoriesConversion.FromHumanoidVisualLayers(layer);
        foreach (var layers in Markings.Values)
        {
            foreach (var marking in layers.GetValueOrDefault(layer) ?? new())
            {
                if (manager.TryGetMarking(marking, out var prototype) && prototype.MarkingCategory == category)
                    return marking;
            }
        }

        return null;
    }

    /// <summary>
    /// The colour of the first marking on a layer, or null if there is none.
    /// </summary>
    public Color? GetMarkingColor(HumanoidVisualLayers layer)
    {
        return GetMarking(layer)?.MarkingColors.FirstOrNull();
    }

    /// <summary>
    /// A copy in which nothing is shared with the original.
    /// </summary>
    public static Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> CopyMarkings(
        Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> markings)
    {
        return markings.ToDictionary(organ => organ.Key, organ => SharedVisualBodySystem.CopyMarkings(organ.Value));
    }

    /// <summary>
    /// Only for the random button of the character editor: puts markings on layers other than hair and beard, one at most on each.
    /// What was there on these layers goes. Random crew, ghost roles and scrambled DNA get none.
    /// </summary>
    public HumanoidCharacterAppearance WithRandomMarkings(ProtoId<SpeciesPrototype> species, Sex sex)
    {
        var random = IoCManager.Resolve<IRobustRandom>();
        var manager = IoCManager.Resolve<MarkingManager>();
        var all = new Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>();
        var others = new List<Marking>();
        foreach (var layer in new[] { HumanoidVisualLayers.Hair, HumanoidVisualLayers.FacialHair })
        {
            foreach (var (organ, layers) in Markings)
            {
                if (!layers.TryGetValue(layer, out var worn))
                    continue;

                all.GetOrNew(organ)[layer] = worn.ToList();
                others.AddRange(worn);
            }
        }

        var free = new List<Color> { GetMarkingColor(HumanoidVisualLayers.Hair) ?? EyeColor, EyeColor };
        foreach (var (layer, organ) in manager.Looks.GetOwners(species))
        {
            if (layer is HumanoidVisualLayers.Hair or HumanoidVisualLayers.FacialHair || !random.Prob(RandomMarkingChance))
                continue;

            var offered = manager.GetOffered(species, layer, sex);
            if (offered.Count == 0)
                continue;

            var prototype = random.Pick(offered.Values.ToList());
            var colors = MarkingColoring.GetMarkingLayerColors(prototype, SkinColor, EyeColor, others);
            for (var i = 0; i < colors.Count; i++)
            {
                // No rule for the colour: one that is on the character already, as official does it.
                if ((prototype.Sprites[i].Coloring ?? prototype.Coloring.Default).Type == null)
                    colors[i] = random.Pick(free);
            }

            all.GetOrNew(organ)[layer] = new() { new Marking(prototype.ID, colors) };
        }

        return EnsureValid(WithMarkings(all), species, sex);
    }
}
