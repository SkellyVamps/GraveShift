// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared._GraveShift.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared.Humanoid.Markings;

// What a window may offer, and the door to the rules for saved characters.
public sealed partial class MarkingManager
{
    private LooksConverter? _looks;

    /// <summary>
    /// The rules for the looks of characters, with the prototypes as they are now. Don't keep it.
    /// </summary>
    public LooksConverter Looks => _looks ??= new LooksConverter(_prototype, this);

    /// <summary>
    /// The markings of a layer that somebody can choose. Every window and everything random goes by this.
    /// </summary>
    /// <remarks>
    /// Less than what is allowed: no wagging pictures, nothing on layers that the species has no organ for, and nothing that a group
    /// only allows for characters that have it already, see <see cref="MarkingsGroupPrototype.NotOffered"/>.
    /// </remarks>
    public IReadOnlyDictionary<string, MarkingPrototype> GetOffered(ProtoId<SpeciesPrototype> species, HumanoidVisualLayers layer, Sex sex)
    {
        if (!Looks.GetOwners(species).TryGetValue(layer, out var organ) || !GetMarkingData(species).TryGetValue(organ, out var data))
            return new Dictionary<string, MarkingPrototype>();

        return GetOffered(data.Group, data.Layers, layer, sex);
    }

    /// <summary>
    /// The same for an organ that takes markings of a group on some layers.
    /// </summary>
    public IReadOnlyDictionary<string, MarkingPrototype> GetOffered(ProtoId<MarkingsGroupPrototype> group,
        HashSet<HumanoidVisualLayers> layers,
        HumanoidVisualLayers layer,
        Sex sex)
    {
        var groupProto = _prototype.Index(group);
        if (!layers.Contains(layer)
            || groupProto.NotOffered.Contains(layer)
            || groupProto.Limits.TryGetValue(layer, out var limit) && limit.Limit <= 0)
        {
            return new Dictionary<string, MarkingPrototype>();
        }

        return WithoutWaggingVariants(MarkingsByLayerAndGroupAndSex(layer, group, sex));
    }

    /// <summary>
    /// The hair styles or beards among <see cref="GetOffered(ProtoId{SpeciesPrototype}, HumanoidVisualLayers, Sex)"/>. Vox combs and
    /// wattles are on the same layers, but go with any hair.
    /// </summary>
    public List<string> GetOfferedStyles(ProtoId<SpeciesPrototype> species, HumanoidVisualLayers layer, Sex sex)
    {
        var category = MarkingCategoriesConversion.FromHumanoidVisualLayers(layer);
        return GetOffered(species, layer, sex).Values.Where(marking => marking.MarkingCategory == category).Select(marking => marking.ID).ToList();
    }
}
