// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Shared._GraveShift.Humanoid;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;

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

    private SharedHumanoidAppearanceSystem Humanoids => entMan.System<SharedHumanoidAppearanceSystem>();

    public bool HasLooks(EntityUid uid)
    {
        return entMan.HasComponent<HumanoidAppearanceComponent>(uid);
    }

    public void SetEyeColor(EntityUid uid, Color color)
    {
        Humanoids.SetEyeColor(uid, color);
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
        return LooksConverter.Flatten(Humanoids.CopyMarkings(uid));
    }

    public void SetCustomLayer(EntityUid uid, HumanoidVisualLayers layer, Color? color, string? shader)
    {
        // Without a picture the limb keeps its own.
        Humanoids.SetCustomBaseLayer(uid, layer, new CustomBaseLayerInfo(null, color, shader));
    }

    public void RemoveCustomLayer(EntityUid uid, HumanoidVisualLayers layer)
    {
        Humanoids.SetCustomBaseLayer(uid, layer, null);
    }

    /// <summary>
    /// The markings the character editor and the mirrors offer.
    /// </summary>
    public HashSet<string> Offered(MarkingCategories category, string species, Sex sex)
    {
        if (_offered.TryGetValue((category, species, sex), out var offered))
            return offered;

        return _offered[(category, species, sex)] = Enum.GetValues<HumanoidVisualLayers>()
            .SelectMany(layer => markings.GetOffered(species, layer, sex).Values)
            .Where(marking => marking.MarkingCategory == category)
            // The wagging picture comes with the tail.
            .SelectMany(marking => marking.Wagging is { } wagging && CanWear(protoMan.Index(wagging), species, sex) ? new[] { marking.ID, wagging.Id } : [marking.ID])
            .ToHashSet();
    }

    /// <summary>
    /// Whether a character of the species is given this hair or beard when it enters the game.
    /// </summary>
    public bool CanWear(MarkingPrototype marking, string species, Sex sex)
    {
        return markings.CanBeApplied(protoMan.Index<SpeciesPrototype>(species).MarkingsGroup, sex, marking);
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
        return markings.Looks.GetOldLimits(species).Limits.TryGetValue(category, out var limit) ? limit : null;
    }

    public bool Required(MarkingCategories category, string species)
    {
        return protoMan.Index(protoMan.Index<SpeciesPrototype>(species).MarkingsGroup).OldLimits is { } old && protoMan.Index(old).Required.Contains(category);
    }

    public ISkinColorationStrategy Skin(SpeciesPrototype species)
    {
        return protoMan.Index(species.SkinColoration).Strategy;
    }

    public Picture[] Pictures(MarkingPrototype marking)
    {
        return marking.Sprites
            .Select(layer => new Picture(
                (layer.Layer ?? marking.BodyPart).ToString(),
                layer.Sprite.RsiPath.ToString(),
                layer.Sprite.RsiState,
                layer.ColorLink))
            .ToArray();
    }

    /// <summary>
    /// Whether a picture of the marking takes its colour from another one or has a shader. Severed limbs lose both.
    /// </summary>
    public bool ChangesWhenSevered(MarkingPrototype marking, string state)
    {
        return marking.Sprites.Any(l => l.Shader != null) || Pictures(marking).Any(p => p.State == state && p.ColorFrom != null);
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
        return MarkingColoring.GetMarkingLayerColors(marking, skin, eyes, others.ToList());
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
        foreach (var layer in marking.Sprites.Where(l => l.Shader != null))
            kinds.Add($"shader {layer.Shader}");
        if (marking.ForcedColoring)
            kinds.Add("forced colours");
        if (WaggingVariant(marking.ID) != null)
            kinds.Add("wags");
        return kinds;
    }
}
