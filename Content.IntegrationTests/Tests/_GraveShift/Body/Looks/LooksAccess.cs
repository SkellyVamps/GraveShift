// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.Body.Looks;

/// <summary>
/// The only place in the looks tests that reads fields of the appearance component, the marking prototypes and the
/// limits of markings. When those move, only this file has to follow. What it returns must stay the same.
/// </summary>
public sealed class LooksAccess(IEntityManager entMan, IPrototypeManager protoMan, MarkingManager markings)
{
    /// <summary>One picture of a marking, and where it is drawn.</summary>
    public readonly record struct Picture(string Slot, string Path, string State, string? ColorFrom);

    private readonly Dictionary<(MarkingCategories, string, Sex), HashSet<string>> _offered = [];

    public bool HasLooks(EntityUid uid)
    {
        return entMan.HasComponent<HumanoidAppearanceComponent>(uid);
    }

    public void SetEyeColor(EntityUid uid, Color color)
    {
        var looks = entMan.GetComponent<HumanoidAppearanceComponent>(uid);
        looks.EyeColor = color;
        entMan.Dirty(uid, looks);
    }

    public (float Width, float Height) Size(EntityUid uid)
    {
        var looks = entMan.GetComponent<HumanoidAppearanceComponent>(uid);
        return (looks.Width, looks.Height);
    }

    /// <summary>
    /// The parts of a body that depend on its size.
    /// </summary>
    public (float Hitbox, float Zoom) Body(EntityUid uid)
    {
        var hitbox = entMan.GetComponent<FixturesComponent>(uid).Fixtures.Values.Max(f => f.Shape.Radius);
        return (hitbox, entMan.GetComponent<ContentEyeComponent>(uid).MaxZoom.X);
    }

    public IEnumerable<Marking> Markings(EntityUid uid)
    {
        return entMan.GetComponent<HumanoidAppearanceComponent>(uid).MarkingSet.GetForwardEnumerator();
    }

    public void SetCustomLayer(EntityUid uid, HumanoidVisualLayers layer, Color? color, string? shader)
    {
        var looks = entMan.GetComponent<HumanoidAppearanceComponent>(uid);
        // Without the usual picture of the species the limb would vanish.
        var pictures = protoMan.Index(protoMan.Index(looks.Species).SpriteSet).Sprites;
        looks.CustomBaseLayers[layer] = new CustomBaseLayerInfo(pictures.GetValueOrDefault(layer), color, shader);
        entMan.Dirty(uid, looks);
    }

    public void RemoveCustomLayer(EntityUid uid, HumanoidVisualLayers layer)
    {
        var looks = entMan.GetComponent<HumanoidAppearanceComponent>(uid);
        looks.CustomBaseLayers.Remove(layer);
        entMan.Dirty(uid, looks);
    }

    /// <summary>
    /// The markings the character editor and the mirrors offer.
    /// </summary>
    public HashSet<string> Offered(MarkingCategories category, string species, Sex sex)
    {
        if (_offered.TryGetValue((category, species, sex), out var offered))
            return offered;

        return _offered[(category, species, sex)] = category is MarkingCategories.Hair or MarkingCategories.FacialHair
            ? markings.MarkingsByCategoryAndSpecies(category, species).Keys.ToHashSet()
            : markings.MarkingsByCategoryAndSpeciesAndSex(category, species, sex).Keys.ToHashSet();
    }

    /// <summary>
    /// Whether a character of the species is given this hair or beard when it enters the game.
    /// </summary>
    public bool CanWear(MarkingPrototype marking, string species, Sex sex)
    {
        return markings.CanBeApplied(species, sex, marking, protoMan);
    }

    /// <summary>
    /// Whether a player can choose the marking and keeps it.
    /// </summary>
    public bool CanChoose(MarkingPrototype marking, string species, Sex sex)
    {
        return Offered(marking.MarkingCategory, species, sex).Contains(marking.ID)
               && CanWear(marking, species, sex)
               && Limit(marking.MarkingCategory, species) != 0;
    }

    /// <summary>
    /// How many markings of a category fit, or null if the species has no limit for it.
    /// </summary>
    public int? Limit(MarkingCategories category, string species)
    {
        return Points(species).TryGetValue(category, out var points) ? points.Points : null;
    }

    public bool Required(MarkingCategories category, string species)
    {
        return Points(species).TryGetValue(category, out var points) && points.Required;
    }

    private Dictionary<MarkingCategories, MarkingPoints> Points(string species)
    {
        return protoMan.Index(protoMan.Index<SpeciesPrototype>(species).MarkingPoints).Points;
    }

    public ISkinColorationStrategy Skin(SpeciesPrototype species)
    {
        return protoMan.Index(species.SkinColoration).Strategy;
    }

    public Picture[] Pictures(MarkingPrototype marking)
    {
        return marking.Sprites.OfType<SpriteSpecifier.Rsi>()
            .Select(sprite => new Picture(
                marking.Layering?.GetValueOrDefault(sprite.RsiState) ?? marking.BodyPart.ToString(),
                sprite.RsiPath.ToString(),
                sprite.RsiState,
                marking.ColorLinks?.GetValueOrDefault(sprite.RsiState)))
            .ToArray();
    }

    /// <summary>
    /// Whether a picture of the marking takes its colour from another one or has a shader. Severed limbs lose both.
    /// </summary>
    public bool ChangesWhenSevered(MarkingPrototype marking, string state)
    {
        return marking.Shader != null || Pictures(marking).Any(p => p.State == state && p.ColorFrom != null);
    }

    /// <summary>
    /// Everything that decides whether a creature shows a marking at all.
    /// </summary>
    public string Places(MarkingPrototype marking)
    {
        var slots = Pictures(marking).Select(p => p.Slot).Distinct().Order(StringComparer.Ordinal);
        return $"{marking.BodyPart} / {string.Join(" ", slots)}";
    }

    /// <summary>
    /// The colours a marking gets when it is picked in the character editor.
    /// </summary>
    public List<Color> FirstColors(MarkingPrototype marking, Color skin, Color eyes, IEnumerable<Marking> others)
    {
        return MarkingColoring.GetMarkingLayerColors(marking, skin, eyes, new MarkingSet(others.ToList(), markings));
    }

    public string? WaggingVariant(string marking)
    {
        return markings.TryGetWaggingMarking(marking, out var wagging) ? wagging : null;
    }

    /// <summary>
    /// What is special about a marking. Used to show one of every kind for every species.
    /// </summary>
    public SortedSet<string> Kinds(MarkingPrototype marking)
    {
        var kinds = new SortedSet<string>(StringComparer.Ordinal) { $"kind {marking.MarkingCategory}" };
        var pictures = Pictures(marking);
        foreach (var picture in pictures)
            kinds.Add($"over {picture.Slot}");
        if (pictures.Length > 1)
            kinds.Add("several pictures");
        if (pictures.Any(picture => picture.ColorFrom != null))
            kinds.Add("linked colours");
        if (marking.Shader != null)
            kinds.Add($"shader {marking.Shader}");
        if (marking.ForcedColoring)
            kinds.Add("forced colours");
        if (WaggingVariant(marking.ID) != null)
            kinds.Add("wags");
        return kinds;
    }
}
