// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Body;
using Content.Shared._GraveShift.Humanoid;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._GraveShift.Body;

/// <summary>
/// The only place that reads and writes the markings on the organs of a body as a whole.
/// </summary>
public sealed partial class MarkingLayoutSystem : EntitySystem
{
    [Dependency] private MarkingManager _marking = default!;
    [Dependency] private SharedVisualBodySystem _visual = default!;

    private static readonly ProtoId<OrganCategoryPrototype> Eyes = "Eyes";

    /// <summary>
    /// Gives a body exactly these markings, with their colours as they are. Each goes to the organ of this body that has its layer.
    /// Markings for organs that the body doesn't have are lost. Sends only organs that changed.
    /// </summary>
    public void ToOrgans(EntityUid body, Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> markings)
    {
        var organs = _visual.GetOrgans<VisualOrganMarkingsComponent>(body)
            .ToDictionary(organ => organ.Organ.Owner, _ => new Dictionary<HumanoidVisualLayers, List<Marking>>());
        var owners = GetOwners(body);
        foreach (var marking in LooksConverter.Flatten(markings))
        {
            if (!_marking.TryGetMarking(marking, out var prototype) || !owners.TryGetValue(prototype.BodyPart, out var list))
                continue;

            foreach (var organ in list)
                organs[organ].GetOrNew(prototype.BodyPart).Add(marking);
        }

        foreach (var (_, organ) in _visual.GetOrgans<VisualOrganMarkingsComponent>(body))
            SetOrgan(organ, organs[organ]);
    }

    /// <summary>
    /// What a body wears, by organ and layer. Empty layers are left out. Changing it changes nothing.
    /// </summary>
    public Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> GetMarkings(EntityUid body)
    {
        var categories = _visual.GetOrgans<VisualOrganMarkingsComponent>(body).ToDictionary(organ => organ.Organ.Owner, organ => organ.Category);
        var result = new Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>();
        foreach (var (layer, organs) in GetOwners(body))
        {
            if (_visual.GetOrganMarkings(organs[0].Comp).TryGetValue(layer, out var markings) && markings.Count > 0)
                result.GetOrNew(categories[organs[0]])[layer] = markings.ToList();
        }

        return result;
    }

    /// <summary>
    /// A copy of the markings on one layer of a body. Null if there never were any.
    /// </summary>
    public List<Marking>? GetLayer(EntityUid body, HumanoidVisualLayers layer)
    {
        return GetOwners(body).TryGetValue(layer, out var organs) && _visual.GetOrganMarkings(organs[0].Comp).TryGetValue(layer, out var markings)
            ? markings.ToList()
            : null;
    }

    /// <summary>
    /// Replaces only these layers of these organs, with the colours as they are.
    /// </summary>
    public void SetLayers(EntityUid body, Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> markings)
    {
        foreach (var (category, organ) in _visual.GetOrgans<VisualOrganMarkingsComponent>(body))
        {
            if (!markings.TryGetValue(category, out var layers))
                continue;

            var all = _visual.GetOrganMarkings(organ.Comp).ToDictionary(layer => layer.Key, layer => layer.Value);
            foreach (var (layer, list) in layers)
                all[layer] = list;

            SetOrgan(organ, all);
        }
    }

    /// <summary>
    /// Replaces one layer, on every organ that owns it. Nothing happens if none does.
    /// </summary>
    public void SetLayer(EntityUid body, HumanoidVisualLayers layer, List<Marking> markings)
    {
        foreach (var organ in GetOwners(body).GetValueOrDefault(layer) ?? new())
        {
            var all = _visual.GetOrganMarkings(organ.Comp).ToDictionary(other => other.Key, other => other.Value);
            all[layer] = markings.ToList();
            SetOrgan(organ, all);
        }
    }

    /// <summary>
    /// Takes off the markings that aren't wanted. A layer stays in the list when it is empty: that says that there once was a marking.
    /// </summary>
    public void Keep(EntityUid body, Func<MarkingPrototype, bool> wanted)
    {
        foreach (var (_, organ) in _visual.GetOrgans<VisualOrganMarkingsComponent>(body))
        {
            SetOrgan(organ,
                _visual.GetOrganMarkings(organ.Comp)
                    .ToDictionary(layer => layer.Key,
                        layer => layer.Value.Where(marking => _marking.TryGetMarking(marking, out var prototype) && wanted(prototype)).ToList()));
        }
    }

    /// <summary>
    /// Changes each marking of a body for itself. The new one has to belong to the same layer.
    /// </summary>
    public void ChangeEach(EntityUid body, Func<HumanoidVisualLayers, Marking, Marking> change)
    {
        foreach (var (_, organ) in _visual.GetOrgans<VisualOrganMarkingsComponent>(body))
        {
            var all = _visual.GetOrganMarkings(organ.Comp)
                .ToDictionary(layer => layer.Key, layer => layer.Value.Select(marking => change(layer.Key, marking)).ToList());
            SetOrgan(organ, all);
        }
    }

    private void SetOrgan(Entity<VisualOrganMarkingsComponent> organ, Dictionary<HumanoidVisualLayers, List<Marking>> markings)
    {
        if (!AreEqual(_visual.GetOrganMarkings(organ.Comp), markings))
            _visual.SetFinishedMarkings(organ.AsNullable(), markings);
    }

    /// <summary>
    /// The organs that own each layer of a body. Usually one, but some bodies have a limb twice. Real eyes go before a head that
    /// can have markings on the eyes, too.
    /// </summary>
    private Dictionary<HumanoidVisualLayers, List<Entity<VisualOrganMarkingsComponent>>> GetOwners(EntityUid body)
    {
        var owners = new Dictionary<HumanoidVisualLayers, (ProtoId<OrganCategoryPrototype> Category, List<Entity<VisualOrganMarkingsComponent>> Organs)>();
        foreach (var (category, organ) in _visual.GetOrgans<VisualOrganMarkingsComponent>(body))
        {
            foreach (var layer in organ.Comp.MarkingData.Layers)
            {
                if (!owners.TryGetValue(layer, out var owner) || owner.Category != category && category == Eyes)
                    owners[layer] = (category, new List<Entity<VisualOrganMarkingsComponent>> { organ });
                else if (owner.Category == category)
                    owner.Organs.Add(organ);
            }
        }

        // Copied looks can have markings on layers that no organ of this body owns. They stay where they are.
        var copied = new Dictionary<HumanoidVisualLayers, (ProtoId<OrganCategoryPrototype> Category, List<Entity<VisualOrganMarkingsComponent>> Organs)>();
        foreach (var (category, organ) in _visual.GetOrgans<VisualOrganMarkingsComponent>(body))
        {
            foreach (var layer in _visual.GetOrganMarkings(organ.Comp).Keys)
            {
                if (owners.ContainsKey(layer))
                    continue;

                if (!copied.TryGetValue(layer, out var owner))
                    copied[layer] = (category, new List<Entity<VisualOrganMarkingsComponent>> { organ });
                else if (owner.Category == category)
                    owner.Organs.Add(organ);
            }
        }

        foreach (var (layer, owner) in copied)
            owners[layer] = owner;

        return owners.ToDictionary(owner => owner.Key, owner => owner.Value.Organs);
    }

    private static bool AreEqual(IReadOnlyDictionary<HumanoidVisualLayers, List<Marking>> a, Dictionary<HumanoidVisualLayers, List<Marking>> b)
    {
        return a.Count == b.Count
            && a.All(layer => b.TryGetValue(layer.Key, out var other) && layer.Value.SequenceEqual(other));
    }
}
