// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;

namespace Content.Shared._GraveShift.Humanoid;

/// <summary>
/// One difference between a character as the game had it in the old form and after the conversion.
/// </summary>
/// <param name="Kind">What is different.</param>
/// <param name="Layer">The layer of the marking, or null for everything else.</param>
/// <param name="Before">In the old form.</param>
/// <param name="After">After the conversion.</param>
public readonly record struct LooksDifference(LooksDifferenceKind Kind, HumanoidVisualLayers? Layer, string Before, string After)
{
    public override string ToString() => $"{Kind} {Layer}: {Before} -> {After}";
}

public enum LooksDifferenceKind : byte
{
    /// <summary>The conversion there and back doesn't give the same.</summary>
    NotTheSameBack,

    /// <summary>A layer that was shown, and is shown otherwise after the conversion.</summary>
    ShownOtherwise,

    /// <summary>
    /// A layer with the same markings, but another one lies on top. Only counts for the round: the lobby had an order of its own.
    /// </summary>
    OrderOtherwise,

    EyeColor,
    SkinColor,
}

// The comparison before the new form goes live: the rules as they were with the old form. It can go when no old characters are left.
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
    /// Compares what was worn in the old form with what is worn after the conversion, each after its own checks and as it is drawn.
    /// </summary>
    /// <param name="old">The looks in the old form.</param>
    /// <param name="converted">The same looks in official's form.</param>
    /// <param name="species">The species that is played.</param>
    /// <param name="sex">The sex that is played.</param>
    /// <param name="lobby">Compare with the picture in the lobby and not with the body in a round.</param>
    public List<LooksDifference> CompareWorn(OldLooks old, HumanoidCharacterAppearance converted, string species, Sex sex, bool lobby = false)
    {
        var result = new List<LooksDifference>();
        var (eyes, skin, before) = GetWornNow(old, species, sex, lobby);
        var looks = Dress(EnsureValid(converted, species, sex, []), species);
        // As text, because the text is saved. The check of a skin colour also moves digits that no colour on a screen has.
        if (eyes.ToHex() != looks.EyeColor.ToHex())
            result.Add(new LooksDifference(LooksDifferenceKind.EyeColor, null, eyes.ToHex(), looks.EyeColor.ToHex()));
        if (skin.ToHex() != looks.SkinColor.ToHex())
            result.Add(new LooksDifference(LooksDifferenceKind.SkinColor, null, skin.ToHex(), looks.SkinColor.ToHex()));

        // Something on a layer that the species doesn't have stays saved, but nobody sees it.
        var (worn, now) = (ByLayer(before), ByLayer(Flatten(looks.Markings)));
        var owners = GetOwners(species);
        foreach (var layer in now.Keys.Where(layer => !owners.ContainsKey(layer) && !worn.ContainsKey(layer)).ToList())
            now.Remove(layer);

        CompareLayers(worn, now, LooksDifferenceKind.ShownOtherwise, result);
        return result;
    }

    /// <summary>
    /// What a character showed with the old form, without a body: the markings in the order in which they were drawn.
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
        var looks = EnsureValidOld(old, species, sex);
        var before = new List<Marking>();
        if (!lobby)
        {
            var first = HumanoidCharacterProfile.DefaultWithSpecies(species);
            before = LoadNow(before, ConvertBack(first.Appearance), species, first.Sex);
        }

        return (looks.Eyes, looks.Skin, LoadNow(before, looks, species, sex));
    }

    /// <summary>
    /// What HumanoidCharacterAppearance.EnsureValid did with the old form. The version before saved the result.
    /// </summary>
    public OldLooks EnsureValidOld(OldLooks old, string species, Sex sex)
    {
        var speciesPrototype = prototypes.Index<SpeciesPrototype>(species);
        var skin = prototypes.Index(speciesPrototype.SkinColoration).Strategy.EnsureVerified(old.Skin);
        var set = new OldMarkings(this, species, old.Markings);
        set.WhitenWrongColors();
        set.EnsureSpecies(skin);
        set.Remove(prototype => prototype.SexRestriction is { } only && only != sex);
        return new OldLooks(IsStyle(old.Hair, MarkingCategories.Hair) ? old.Hair : HairStyles.DefaultHairStyle,
            HumanoidCharacterAppearance.ClampColor(old.HairColor),
            IsStyle(old.Beard, MarkingCategories.FacialHair) ? old.Beard : HairStyles.DefaultFacialHairStyle,
            HumanoidCharacterAppearance.ClampColor(old.BeardColor),
            HumanoidCharacterAppearance.ClampColor(old.Eyes),
            HumanoidCharacterAppearance.ClampColor(skin),
            set.ToList());

        bool IsStyle(string style, MarkingCategories category) => markings.Markings.TryGetValue(style, out var prototype) && prototype.MarkingCategory == category;
    }

    /// <summary>
    /// The steps of the old SharedHumanoidAppearanceSystem.LoadProfile that changed the markings.
    /// </summary>
    private List<Marking> LoadNow(List<Marking> before, OldLooks looks, string species, Sex sex)
    {
        var set = new OldMarkings(this, species, before);
        set.Clear();
        var forced = new List<Marking>();
        foreach (var marking in looks.Markings)
        {
            if (!markings.TryGetMarking(marking, out var prototype))
                continue;

            if (prototype.ForcedColoring)
                forced.Add(marking);
            else
                set.Add(prototype.MarkingCategory, marking);
        }

        AddStyle(looks.Hair, looks.HairColor);
        AddStyle(looks.Beard, looks.BeardColor);
        set.EnsureSpecies(looks.Skin);
        foreach (var marking in forced)
        {
            var prototype = markings.Markings[marking.MarkingId];
            set.Add(prototype.MarkingCategory,
                new Marking(marking.MarkingId, MarkingColoring.GetMarkingLayerColors(prototype, looks.Skin, looks.Eyes, set.ToList())));
        }

        set.EnsureDefault(looks.Skin, looks.Eyes);
        return set.ToList();

        void AddStyle(string style, Color color)
        {
            if (!markings.Markings.TryGetValue(style, out var prototype) || !markings.CanBeApplied(GetGroup(species), sex, prototype))
                return;

            set.Add(prototype.MarkingCategory, prototype.AsMarking().WithColor(color));
        }
    }

    /// <summary>
    /// What is left of the old MarkingSet: markings by kind, with the limits of a species.
    /// </summary>
    private sealed class OldMarkings
    {
        private readonly LooksConverter _converter;
        private readonly string _species;
        private readonly OldLimits _limits;
        private readonly Dictionary<MarkingCategories, int> _left;

        // The order of the kinds is the order in which they were drawn. It must stay a Dictionary that is emptied by Clear: how that
        // one fills its gaps afterwards is a part of the old order.
        private readonly Dictionary<MarkingCategories, List<Marking>> _markings = new();

        public OldMarkings(LooksConverter converter, string species, List<Marking> list)
        {
            _converter = converter;
            _species = species;
            _limits = converter.GetOldLimits(species);
            _left = new Dictionary<MarkingCategories, int>(_limits.Limits);
            foreach (var marking in list)
            {
                if (converter.Find(marking.MarkingId) is { } prototype)
                    Add(prototype.MarkingCategory, marking);
            }
        }

        public List<Marking> ToList() => _markings.Values.SelectMany(list => list).ToList();

        public void Add(MarkingCategories category, Marking marking)
        {
            if (_left.TryGetValue(category, out var left))
            {
                if (left <= 0)
                    return;

                _left[category] = left - 1;
            }

            if (!_markings.TryGetValue(category, out var list))
                _markings[category] = list = new();
            list.Add(marking);
        }

        public void Clear()
        {
            foreach (var category in Enum.GetValues<MarkingCategories>())
            {
                if (_markings.Remove(category, out var list) && _left.TryGetValue(category, out var left))
                    _left[category] = left + list.Count;
            }
        }

        public void Remove(Func<MarkingPrototype, bool> wrong)
        {
            foreach (var (category, list) in _markings)
            {
                var count = list.RemoveAll(marking => _converter.Find(marking.MarkingId) is not { } prototype || wrong(prototype));
                if (_left.TryGetValue(category, out var left))
                    _left[category] = left + count;
            }
        }

        public void WhitenWrongColors()
        {
            Change(marking => _converter.Find(marking.MarkingId) is { } prototype && prototype.Sprites.Count != marking.MarkingColors.Count ? prototype.AsMarking() : marking);
        }

        public void EnsureSpecies(Color skin)
        {
            var group = _converter.GetGroup(_species);
            Remove(prototype => prototype.GroupWhitelist == null ? group.OnlyGroupWhitelisted : !prototype.GroupWhitelist.Contains(group));
            Change(marking => _converter.ShowSkin(marking, _species, skin));
        }

        public void EnsureDefault(Color skin, Color eyes)
        {
            foreach (var (category, defaults) in _limits.Defaults)
            {
                for (var i = _markings.GetValueOrDefault(category)?.Count ?? 0; _left.GetValueOrDefault(category) > 0 && i < defaults.Count; i++)
                {
                    if (_converter.Find(defaults[i]) is { } prototype)
                        Add(category, new Marking(defaults[i], MarkingColoring.GetMarkingLayerColors(prototype, skin, eyes, ToList())));
                }
            }
        }

        private void Change(Func<Marking, Marking> change)
        {
            foreach (var list in _markings.Values)
            {
                for (var i = 0; i < list.Count; i++)
                    list[i] = change(list[i]);
            }
        }
    }

    private MarkingPrototype? Find(string id) => markings.Markings.GetValueOrDefault(id);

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
