// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;

namespace Content.Shared._GraveShift.Humanoid;

/// <summary>
/// One difference between a character as the game has it now and after the conversion.
/// </summary>
/// <param name="Kind">What is different.</param>
/// <param name="Layer">The layer of the marking, or null for everything else.</param>
/// <param name="Before">Now.</param>
/// <param name="After">After the conversion.</param>
public readonly record struct LooksDifference(LooksDifferenceKind Kind, HumanoidVisualLayers? Layer, string Before, string After)
{
    public override string ToString() => $"{Kind} {Layer}: {Before} -> {After}";
}

public enum LooksDifferenceKind : byte
{
    /// <summary>The conversion there and back doesn't give the same.</summary>
    NotTheSameBack,

    /// <summary>A layer that is shown now and shown otherwise after the conversion.</summary>
    ShownOtherwise,

    /// <summary>
    /// A layer with the same markings, but another one lies on top. Only counts for the round: the lobby has an order of its own today.
    /// </summary>
    OrderOtherwise,

    EyeColor,
    SkinColor,
}

// The comparison before the new form goes live. It can go when no old characters are left.
public sealed partial class LooksConverter
{
    /// <summary>
    /// Compares old looks with what comes back after a conversion there and back. The order matters within a layer only.
    /// </summary>
    public List<LooksDifference> CompareBack(OldLooks old, OldLooks back)
    {
        var result = new List<LooksDifference>();
        Compare("hair", DescribeStyle(old.Hair, old.HairColor), DescribeStyle(back.Hair, back.HairColor));
        Compare("beard", DescribeStyle(old.Beard, old.BeardColor), DescribeStyle(back.Beard, back.BeardColor));
        Compare("eyes", HumanoidCharacterAppearance.ClampColor(old.Eyes).ToHex(), back.Eyes.ToHex());
        Compare("skin", HumanoidCharacterAppearance.ClampColor(old.Skin).ToHex(), back.Skin.ToHex());
        CompareLayers(ByLayer(old.Markings), ByLayer(back.Markings), LooksDifferenceKind.NotTheSameBack, result);
        return result;

        void Compare(string name, string before, string after)
        {
            if (before != after)
                result.Add(new LooksDifference(LooksDifferenceKind.NotTheSameBack, null, $"{name} {before}", $"{name} {after}"));
        }

        string DescribeStyle(string style, Color color) => $"{style} {HumanoidCharacterAppearance.ClampColor(color).ToHex()}";
    }

    /// <summary>
    /// Compares what is worn now with what is worn after the conversion, each after its own checks and as it is drawn.
    /// </summary>
    /// <param name="old">The looks in the old form.</param>
    /// <param name="converted">The same looks in official's form.</param>
    /// <param name="species">The species that is played.</param>
    /// <param name="sex">The sex that is played.</param>
    /// <param name="lobby">Compare with the picture in the lobby and not with the body in a round.</param>
    public List<LooksDifference> CompareWorn(OldLooks old, OrganLooks converted, string species, Sex sex, bool lobby = false)
    {
        var result = new List<LooksDifference>();
        var (eyes, skin, before) = GetWornNow(old, species, sex, lobby);
        var looks = Dress(EnsureValid(converted, species, sex, []), species);
        // As text, because the text is saved. The check of a skin colour also moves digits that no colour on a screen has.
        if (eyes.ToHex() != looks.EyeColor.ToHex())
            result.Add(new LooksDifference(LooksDifferenceKind.EyeColor, null, eyes.ToHex(), looks.EyeColor.ToHex()));
        if (skin.ToHex() != looks.SkinColor.ToHex())
            result.Add(new LooksDifference(LooksDifferenceKind.SkinColor, null, skin.ToHex(), looks.SkinColor.ToHex()));

        CompareLayers(ByLayer(before), ByLayer(Flatten(looks.Markings)), LooksDifferenceKind.ShownOtherwise, result);
        return result;
    }

    /// <summary>
    /// What a character shows today, without a body: the markings in the order in which they are drawn.
    /// </summary>
    /// <param name="old">The looks in the old form.</param>
    /// <param name="species">The species that is played.</param>
    /// <param name="sex">The sex that is played.</param>
    /// <param name="lobby">
    /// The picture in the lobby starts with an empty list of markings. A body in a round had the default looks before, and what is
    /// left of them mixes up the order of the categories.
    /// </param>
    public (Color Eyes, Color Skin, List<Marking> Markings) GetWornNow(OldLooks old, string species, Sex sex, bool lobby = false)
    {
        var looks = HumanoidCharacterAppearance.EnsureValid(
            new HumanoidCharacterAppearance(old.Hair,
                old.HairColor,
                old.Beard,
                old.BeardColor,
                old.Eyes,
                old.Skin,
                old.Markings.Select(marking => new Marking(marking)).ToList()),
            species,
            sex);
        var set = new MarkingSet();
        if (!lobby)
        {
            var first = HumanoidCharacterProfile.DefaultWithSpecies(species);
            set = LoadNow(set, first.Appearance, species, first.Sex);
        }

        return (looks.EyeColor, looks.SkinColor, LoadNow(set, looks, species, sex).GetForwardEnumerator().ToList());
    }

    /// <summary>
    /// The steps of SharedHumanoidAppearanceSystem.LoadProfile that change the markings.
    /// </summary>
    private MarkingSet LoadNow(MarkingSet before, HumanoidCharacterAppearance looks, string species, Sex sex)
    {
        var set = new MarkingSet(before.GetForwardEnumerator().ToList(), prototypes.Index<SpeciesPrototype>(species).MarkingPoints, markings, prototypes);
        set.Clear();
        var forced = new List<Marking>();
        foreach (var marking in looks.Markings)
        {
            if (!markings.TryGetMarking(marking, out var prototype))
                continue;

            if (prototype.ForcedColoring)
                forced.Add(marking);
            else
                set.AddBack(prototype.MarkingCategory, new Marking(marking));
        }

        AddStyle(looks.HairStyleId, looks.HairColor);
        AddStyle(looks.FacialHairStyleId, looks.FacialHairColor);
        set.EnsureSpecies(species, looks.SkinColor, markings, prototypes);
        foreach (var marking in forced)
        {
            var prototype = markings.Markings[marking.MarkingId];
            set.AddBack(prototype.MarkingCategory,
                new Marking(marking.MarkingId, MarkingColoring.GetMarkingLayerColors(prototype, looks.SkinColor, looks.EyeColor, set)));
        }

        set.EnsureDefault(looks.SkinColor, looks.EyeColor, markings);
        return set;

        void AddStyle(string style, Color color)
        {
            if (!markings.Markings.TryGetValue(style, out var prototype) || !markings.CanBeApplied(species, sex, prototype, prototypes))
                return;

            var marking = prototype.AsMarking();
            marking.SetColor(color);
            set.AddBack(prototype.MarkingCategory, marking);
        }
    }

    private Dictionary<HumanoidVisualLayers, List<string>> ByLayer(IEnumerable<Marking> list)
    {
        return list
            .Where(marking => markings.TryGetMarking(marking, out _)) // The unknown ones are reported as faults.
            .GroupBy(marking => markings.Markings[marking.MarkingId].BodyPart)
            .ToDictionary(layer => layer.Key, layer => layer.Select(ToText).ToList());
    }

    private static void CompareLayers(
        Dictionary<HumanoidVisualLayers, List<string>> before,
        Dictionary<HumanoidVisualLayers, List<string>> after,
        LooksDifferenceKind kind,
        List<LooksDifference> result)
    {
        foreach (var layer in before.Keys.Union(after.Keys).Order())
        {
            var old = before.GetValueOrDefault(layer) ?? [];
            var now = after.GetValueOrDefault(layer) ?? [];
            if (old.SequenceEqual(now))
                continue;

            var same = kind == LooksDifferenceKind.ShownOtherwise && old.Order(StringComparer.Ordinal).SequenceEqual(now.Order(StringComparer.Ordinal));
            result.Add(new LooksDifference(same ? LooksDifferenceKind.OrderOtherwise : kind, layer, string.Join("; ", old), string.Join("; ", now)));
        }
    }
}
