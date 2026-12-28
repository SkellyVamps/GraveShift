// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._GraveShift.Humanoid;

/// <summary>
/// The rules for the looks of characters: what is allowed, how they are shown, and how to get from the old form of saved characters
/// to official's and back. Needs no round and writes nothing. The rules are in section 12 of Docs/Designs/body-system-port.md.
/// </summary>
/// <remarks>
/// Take the one in <see cref="MarkingManager.Looks"/>. It remembers what it worked out about a species, so it is a new one after
/// prototypes were reloaded.
/// </remarks>
public sealed partial class LooksConverter(IPrototypeManager prototypes, MarkingManager markings)
{
    private static readonly ProtoId<OrganCategoryPrototype> Eyes = "Eyes";
    private static readonly ProtoId<OrganCategoryPrototype> Torso = "Torso";

    /// <summary>
    /// How often the same marking may be on a layer without a limit. No window puts one there twice, but a changed client could send any
    /// number, and all would be saved and sent to everybody.
    /// </summary>
    public const int MaxCopies = 10;

    // Replaced and never changed, because the database reads them on other threads.
    private Dictionary<string, Dictionary<HumanoidVisualLayers, ProtoId<OrganCategoryPrototype>>> _owners = new();

    /// <summary>
    /// The organ that owns each layer in the body of a species, as the organs say. A layer that isn't in it is closed for the species.
    /// </summary>
    public IReadOnlyDictionary<HumanoidVisualLayers, ProtoId<OrganCategoryPrototype>> GetOwners(string species)
    {
        if (_owners.TryGetValue(species, out var owners))
            return owners;

        owners = MakeOwners(species);
        // No body to go by, for example an unknown species or a borg. The game makes humans of them.
        if (owners.Count == 0 && species != SharedHumanoidAppearanceSystem.DefaultSpecies)
            owners = MakeOwners(SharedHumanoidAppearanceSystem.DefaultSpecies);

        _owners = new(_owners) { [species] = owners };
        return owners;
    }

    private Dictionary<HumanoidVisualLayers, ProtoId<OrganCategoryPrototype>> MakeOwners(string species)
    {
        var owners = new Dictionary<HumanoidVisualLayers, ProtoId<OrganCategoryPrototype>>();
        if (!prototypes.HasIndex<SpeciesPrototype>(species))
            return owners;

        foreach (var (organ, data) in markings.GetMarkingData(species))
        {
            foreach (var layer in data.Layers)
            {
                // Real eyes go before a head that can have markings on the eyes, too.
                if (organ == Eyes || !owners.ContainsKey(layer))
                    owners[layer] = organ;
            }
        }

        return owners;
    }

    /// <summary>
    /// Where a saved marking is kept. If the layer is closed for the species, nobody sees it, but it isn't lost: it stays where a
    /// human has it. A species that nobody can play any more is often played as a human.
    /// </summary>
    private ProtoId<OrganCategoryPrototype> GetPlace(string species, HumanoidVisualLayers layer)
    {
        if (GetOwners(species).TryGetValue(layer, out var organ) || GetOwners(SharedHumanoidAppearanceSystem.DefaultSpecies).TryGetValue(layer, out organ))
            return organ;

        return Torso;
    }

    /// <summary>
    /// As what the game lets a character play, the same as HumanoidCharacterProfile.EnsureValid.
    /// </summary>
    public (string Species, Sex Sex) GetPlayed(string? species, Sex sex)
    {
        if (species == null || !prototypes.TryIndex<SpeciesPrototype>(species, out var prototype) || !prototype.RoundStart)
            prototype = prototypes.Index(SharedHumanoidAppearanceSystem.DefaultSpecies);
        return (prototype.ID, prototype.Sexes.Contains(sex) ? sex : prototype.Sexes[0]);
    }

    /// <summary>
    /// How many markings a layer may hold, or null for no limit. It's what all categories that can put a marking there had together
    /// before, and one for each marking that had no limit.
    /// </summary>
    public int? GetLimit(string species, HumanoidVisualLayers layer)
    {
        return prototypes.TryIndex<SpeciesPrototype>(species, out var prototype)
               && prototypes.TryIndex(prototype.MarkingsGroup, out var group)
               && group.Limits.TryGetValue(layer, out var limit)
            ? limit.Limit
            : null;
    }

    /// <summary>
    /// How many markings of each kind a species could have before the limits counted by layer, and what it never goes without. A newer
    /// species gets the same from the limits of its group.
    /// </summary>
    public OldLimits GetOldLimits(string species)
    {
        var group = GetGroup(species);
        if (group.OldLimits is { } id)
        {
            var old = prototypes.Index(id);
            return new OldLimits(old.Limits, old.Defaults);
        }

        var limits = new Dictionary<MarkingCategories, int>();
        var defaults = new Dictionary<MarkingCategories, List<ProtoId<MarkingPrototype>>>();
        foreach (var (key, limit) in group.Limits)
        {
            if (key is not HumanoidVisualLayers layer)
                continue;

            var category = MarkingCategoriesConversion.FromHumanoidVisualLayers(layer);
            limits[category] = limits.GetValueOrDefault(category) + limit.Limit;
            if (limit.Default.Count > 0)
                defaults[category] = (defaults.GetValueOrDefault(category) ?? new()).Concat(limit.Default).ToList();
        }

        return new OldLimits(limits, defaults);
    }

    private MarkingsGroupPrototype GetGroup(string species) => prototypes.Index(prototypes.Index<SpeciesPrototype>(species).MarkingsGroup);

    /// <summary>
    /// Whether a species shows its skin colour on the markings of a layer, whatever was chosen.
    /// </summary>
    public bool MustMatchSkin(string species, HumanoidVisualLayers layer, out float alpha)
    {
        var appearance = GetGroup(species).Appearances.GetValueOrDefault(layer);
        alpha = appearance?.LayerAlpha ?? 1f;
        return appearance is { MatchSkin: true };
    }

    /// <summary>
    /// From the old form to official's. Keeps everything that has a place, also what is over a limit or not for the species:
    /// that is for <see cref="EnsureValid"/>.
    /// </summary>
    /// <param name="old">The looks in the old form.</param>
    /// <param name="species">The species of the character.</param>
    /// <param name="faults">Gets what has no place. Log it, see <see cref="Log"/>, and keep the old values.</param>
    public HumanoidCharacterAppearance Convert(OldLooks old, string species, List<LooksFault> faults)
    {
        var all = new List<Marking>(old.Markings);
        AddStyle(old.Hair, old.HairColor, MarkingCategories.Hair, HairStyles.DefaultHairStyle);
        AddStyle(old.Beard, old.BeardColor, MarkingCategories.FacialHair, HairStyles.DefaultFacialHairStyle);
        return new HumanoidCharacterAppearance(HumanoidCharacterAppearance.ClampColor(old.Eyes),
            HumanoidCharacterAppearance.ClampColor(old.Skin),
            ConvertMarkings(all, species, faults));

        void AddStyle(string style, Color color, MarkingCategories category, string none)
        {
            if (style == none || style == string.Empty)
                return;

            if (!markings.Markings.TryGetValue(style, out var prototype))
            {
                faults.Add(new LooksFault(LooksFaultKind.UnknownMarking, style));
                return;
            }

            if (prototype.MarkingCategory != category)
            {
                faults.Add(new LooksFault(LooksFaultKind.WrongStyle, style));
                return;
            }

            // Official's versions also write hair and beard into the list. They must not appear twice.
            if (old.Markings.Any(marking => marking.MarkingId == style))
                return;

            // A style has one colour for all its pictures.
            var opaque = HumanoidCharacterAppearance.ClampColor(color);
            all.Add(new Marking(style, Enumerable.Repeat(opaque, prototype.Sprites.Count).ToList()));
        }
    }

    /// <summary>
    /// Puts each marking of a list into the organ that owns its layer. The order within a layer stays.
    /// Takes the place of the function with this name in official's MarkingManager, which drops markings without a word.
    /// </summary>
    public Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> ConvertMarkings(
        IEnumerable<Marking> list,
        string species,
        List<LooksFault> faults)
    {
        var result = new Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>();
        foreach (var marking in list)
        {
            if (!markings.TryGetMarking(marking, out var prototype))
            {
                faults.Add(new LooksFault(LooksFaultKind.UnknownMarking, ToText(marking)));
                continue;
            }

            GetLayer(result, GetPlace(species, prototype.BodyPart), prototype.BodyPart).Add(marking);
        }

        return result;
    }

    private static List<Marking> GetLayer(
        Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> all,
        ProtoId<OrganCategoryPrototype> organ,
        HumanoidVisualLayers layer)
    {
        if (!all.TryGetValue(organ, out var layers))
            all[organ] = layers = new();
        if (!layers.TryGetValue(layer, out var list))
            layers[layer] = list = new();
        return list;
    }

    /// <summary>
    /// All markings in one list, layer by layer in a fixed order. A database doesn't keep the order of organs and layers.
    /// </summary>
    public static List<Marking> Flatten(Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> all)
    {
        return all
            .OrderBy(organ => organ.Key.Id, StringComparer.Ordinal)
            .SelectMany(organ => organ.Value)
            .OrderBy(layer => layer.Key)
            .SelectMany(layer => layer.Value)
            .ToList();
    }

    /// <summary>
    /// From official's form to the old one, for the old columns. Hair and beard only go into their own place, not into the list,
    /// or the version before would show them twice.
    /// </summary>
    /// <param name="looks">The looks in official's form.</param>
    /// <param name="before">
    /// The old values from before. Official's form has no place for the hair colour of somebody without hair, nor for the order of
    /// markings on different layers, so both are taken from here. The version before draws the categories in the order of the list.
    /// </param>
    public OldLooks ConvertBack(HumanoidCharacterAppearance looks, OldLooks? before = null)
    {
        var list = Flatten(looks.Markings);
        if (before != null)
            list = OrderAs(list, before.Markings);
        var hair = TakeStyle(MarkingCategories.Hair);
        var beard = TakeStyle(MarkingCategories.FacialHair);
        return new OldLooks(
            hair?.MarkingId ?? HairStyles.DefaultHairStyle,
            GetColor(hair, before?.HairColor),
            beard?.MarkingId ?? HairStyles.DefaultFacialHairStyle,
            GetColor(beard, before?.BeardColor),
            looks.EyeColor,
            looks.SkinColor,
            list);

        // The last one, because that is where Convert puts it. It's the only one unless somebody has several.
        Marking? TakeStyle(MarkingCategories category)
        {
            var index = list.FindLastIndex(marking => markings.TryGetMarking(marking, out var prototype) && prototype.MarkingCategory == category);
            if (index < 0)
                return null;

            var style = list[index];
            list.RemoveAt(index);
            return style;
        }

        Color GetColor(Marking? style, Color? without)
        {
            return HumanoidCharacterAppearance.ClampColor(style is { MarkingColors.Count: > 0 } worn ? worn.MarkingColors[0] : without ?? Color.Black);
        }
    }

    /// <summary>
    /// Puts a list in the order of an older one, as far as the order within each layer allows it. What is new comes last.
    /// </summary>
    private List<Marking> OrderAs(List<Marking> list, List<Marking> before)
    {
        // A name that doesn't exist is only there if somebody made the looks by hand.
        var unknown = list.Where(marking => !markings.TryGetMarking(marking, out _)).ToList();
        var layers = list.Where(marking => markings.TryGetMarking(marking, out _))
            .GroupBy(marking => markings.Markings[marking.MarkingId].BodyPart)
            .ToDictionary(layer => layer.Key, layer => new Queue<Marking>(layer));
        var result = new List<Marking>();
        foreach (var marking in before)
        {
            if (markings.TryGetMarking(marking, out var prototype)
                && layers.TryGetValue(prototype.BodyPart, out var layer)
                && layer.TryPeek(out var next)
                && next.MarkingId == marking.MarkingId)
            {
                result.Add(layer.Dequeue());
            }
        }

        result.AddRange(layers.OrderBy(layer => layer.Key).SelectMany(layer => layer.Value));
        result.AddRange(unknown);
        return result;
    }

    /// <summary>
    /// The checks before a character is saved or played: everything in its place, only what the species and sex may wear, the right
    /// number of colours and no more than the limits. Doing it twice changes nothing more.
    /// </summary>
    /// <remarks>
    /// Colours stay as they were chosen, and nothing is added that nobody chose. Both is for <see cref="Dress"/>.
    /// </remarks>
    public HumanoidCharacterAppearance EnsureValid(HumanoidCharacterAppearance looks, string species, Sex sex, List<LooksFault> faults)
    {
        var skin = HumanoidCharacterAppearance.ClampColor(looks.SkinColor);
        if (prototypes.TryIndex<SpeciesPrototype>(species, out var speciesPrototype))
            skin = prototypes.Index(speciesPrototype.SkinColoration).Strategy.EnsureVerified(skin);

        return new HumanoidCharacterAppearance(looks.EyeColor, skin, EnsureValidMarkings(looks.Markings, species, sex, faults));
    }

    /// <summary>
    /// The part of <see cref="EnsureValid"/> about markings.
    /// </summary>
    /// <param name="all">The markings. They aren't changed.</param>
    /// <param name="species">The species that wears them.</param>
    /// <param name="sex">The sex, or null to allow the markings of every sex.</param>
    /// <param name="faults">Gets what has no place.</param>
    public Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> EnsureValidMarkings(
        Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> all,
        string species,
        Sex? sex,
        List<LooksFault> faults)
    {
        var result = ConvertMarkings(Flatten(all), species, faults);
        if (!prototypes.TryIndex<SpeciesPrototype>(species, out var speciesPrototype))
            return result;

        foreach (var (organ, layers) in result)
        {
            foreach (var (layer, list) in layers)
            {
                list.RemoveAll(marking => !markings.TryGetMarking(marking, out var prototype)
                                          || !markings.CanBeApplied(speciesPrototype.MarkingsGroup, sex ?? prototype.SexRestriction ?? Sex.Male, prototype));
                Trim(list, layer, species);
                for (var i = 0; i < list.Count; i++)
                {
                    list[i] = FixColors(list[i]);
                }

                if (list.Count == 0)
                    layers.Remove(layer);
            }

            if (layers.Count == 0)
                result.Remove(organ);
        }

        return result;
    }

    /// <summary>
    /// Takes markings off a layer that holds more than its limit. Only those go that are above the old limit of their own category,
    /// the last ones first. So nothing goes that was worn before. If a category had no limit, only a marking that is there twice goes.
    /// A layer without a limit keeps everything except for senseless numbers of the same marking.
    /// </summary>
    private void Trim(List<Marking> list, HumanoidVisualLayers layer, string species)
    {
        if (GetLimit(species, layer) is not { } limit)
        {
            var copies = new Dictionary<ProtoId<MarkingPrototype>, int>();
            list.RemoveAll(marking => (copies[marking.MarkingId] = copies.GetValueOrDefault(marking.MarkingId) + 1) > MaxCopies);
            return;
        }

        if (list.Count <= limit)
            return;

        if (GetGroup(species).OldLimits == null)
        {
            // Nobody has a character of this species from before.
            list.RemoveRange(limit, list.Count - limit);
            return;
        }

        var limits = GetOldLimits(species).Limits;
        var counts = list.GroupBy(GetCategory).ToDictionary(category => category.Key, category => category.Count());
        for (var i = list.Count - 1; i >= 0 && list.Count > limit; i--)
        {
            var category = GetCategory(list[i]);
            if (!limits.TryGetValue(category, out var categoryLimit) || counts[category] <= categoryLimit)
                continue;

            counts[category]--;
            list.RemoveAt(i);
        }

        for (var i = list.Count - 1; i >= 0 && list.Count > limit; i--)
        {
            if (!limits.ContainsKey(GetCategory(list[i])) && list.FindIndex(marking => marking.MarkingId == list[i].MarkingId) < i)
                list.RemoveAt(i);
        }
    }

    private MarkingCategories GetCategory(Marking marking) => markings.Markings[marking.MarkingId].MarkingCategory;

    /// <summary>
    /// The colours that are there stay. Missing ones become like the last one, or white if there is none. Surplus ones go.
    /// </summary>
    public Marking FixColors(Marking marking)
    {
        var count = markings.Markings[marking.MarkingId].Sprites.Count;
        if (marking.MarkingColors.Count == count && marking.MarkingColors.All(IsColor))
            return marking;

        var colors = marking.MarkingColors.Take(count).Select(color => new Color(Clamp(color.R), Clamp(color.G), Clamp(color.B), Clamp(color.A))).ToList();
        var last = colors.Count > 0 ? colors[^1] : Color.White;
        while (colors.Count < count)
        {
            colors.Add(last);
        }

        return new Marking(marking.MarkingId, colors);

        // A changed client can send anything.
        static bool IsColor(Color color) => color is { R: >= 0 and <= 1, G: >= 0 and <= 1, B: >= 0 and <= 1, A: >= 0 and <= 1 };

        static float Clamp(float channel) => channel >= 0 ? Math.Min(channel, 1) : 0; // Also what is no number.
    }

    /// <summary>
    /// The checked looks for a window in which somebody changes the species. What the new species can't show or isn't offered goes,
    /// too, because nobody has it "already".
    /// </summary>
    /// <param name="looks">The looks.</param>
    /// <param name="species">The new species.</param>
    /// <param name="sex">The new sex.</param>
    /// <param name="anySkin">Whether the skin may have any colour, as in the mirror of the wizard.</param>
    public HumanoidCharacterAppearance WithNewSpecies(HumanoidCharacterAppearance looks, string species, Sex sex, bool anySkin = false)
    {
        var group = prototypes.Index(prototypes.Index<SpeciesPrototype>(species).MarkingsGroup);
        looks = anySkin
            ? looks.WithMarkings(EnsureValidMarkings(looks.Markings, species, sex, new()))
            : EnsureValid(looks, species, sex, new());
        var owners = GetOwners(species);
        foreach (var layers in looks.Markings.Values)
        {
            foreach (var layer in layers.Keys.Where(layer => group.NotOffered.Contains(layer) || !owners.ContainsKey(layer)).ToList())
                layers.Remove(layer);
        }

        return looks;
    }

    /// <summary>
    /// Changes the hair or the beard, in one colour. Null for none. Combs and other things on the same layer stay.
    /// </summary>
    public HumanoidCharacterAppearance WithStyle(HumanoidCharacterAppearance looks, string species, HumanoidVisualLayers layer, string? style, Color color)
    {
        var category = MarkingCategoriesConversion.FromHumanoidVisualLayers(layer);
        var list = Flatten(looks.Markings).Where(marking => !markings.TryGetMarking(marking, out var prototype) || prototype.MarkingCategory != category).ToList();
        if (style != null
            && style != HairStyles.DefaultHairStyle
            && style != HairStyles.DefaultFacialHairStyle
            && markings.Markings.TryGetValue(style, out var prototype))
        {
            list.Add(prototype.AsMarking().WithColor(color));
        }

        return looks.WithMarkings(ConvertMarkings(list, species, new()));
    }

    /// <summary>
    /// What a body or the picture in the lobby shows: the checked looks, with the colours that the game sets itself and the markings
    /// that a species never goes without. Only for drawing. Never save it: a default marking would keep its colour when the player
    /// changes the skin colour afterwards.
    /// </summary>
    /// <remarks>
    /// Within a layer the first marking lies on top. The order is the saved one, but as in the lobby today a forced colour puts a marking
    /// behind the others of its category, and a category without any other colours behind the other categories. The default ones come
    /// last. Official puts a forced colour behind everything, which would hide more face paint under snouts than today.
    /// </remarks>
    /// <param name="looks">The checked looks.</param>
    /// <param name="species">The species that wears them.</param>
    /// <param name="painted">Whether they come from a body. Then the order and the forced colours are right already.</param>
    public HumanoidCharacterAppearance Dress(HumanoidCharacterAppearance looks, string species, bool painted = false)
    {
        if (!prototypes.HasIndex<SpeciesPrototype>(species))
            return looks;

        var list = Flatten(looks.Markings).Where(marking => markings.TryGetMarking(marking, out _)).ToList();
        if (!painted)
        {
            var free = list.Where(marking => !IsForced(marking)).Select(GetCategory).ToHashSet();
            var categories = list.GroupBy(GetPlace).ToDictionary(place => place.Key, place => new Queue<Marking>(place.OrderBy(IsForced)));
            list = list.ConvertAll(marking => categories[GetPlace(marking)].Dequeue()).OrderBy(marking => !free.Contains(GetCategory(marking))).ToList();
        }

        var worn = new List<Marking>();
        // A forced colour can depend on the colours of the others.
        foreach (var i in Enumerable.Range(0, list.Count).OrderBy(i => IsForced(list[i])))
        {
            list[i] = IsForced(list[i]) && !painted
                ? new Marking(list[i].MarkingId, GetColors(list[i].MarkingId))
                : ShowSkin(list[i], species, looks.SkinColor);
            worn.Add(list[i]);
        }

        // As many as before the change, but nothing is added a second time.
        var limits = GetOldLimits(species);
        var counts = list.GroupBy(GetCategory).ToDictionary(category => category.Key, category => category.Count());
        foreach (var (category, defaults) in limits.Defaults.OrderBy(defaults => defaults.Key))
        {
            for (var i = counts.GetValueOrDefault(category); i < Math.Min(defaults.Count, limits.Limits.GetValueOrDefault(category)); i++)
            {
                var id = defaults[i];
                if (!markings.Markings.ContainsKey(id) || list.Any(marking => marking.MarkingId == id))
                    continue;

                var marking = new Marking(id, GetColors(id));
                worn.Add(marking);
                list.Add(marking);
            }
        }

        return looks.WithMarkings(ConvertMarkings(list, species, new()));

        List<Color> GetColors(string id) => MarkingColoring.GetMarkingLayerColors(markings.Markings[id], looks.SkinColor, looks.EyeColor, worn);

        bool IsForced(Marking marking) => markings.Markings[marking.MarkingId].ForcedColoring;

        (HumanoidVisualLayers, MarkingCategories) GetPlace(Marking marking) => (markings.Markings[marking.MarkingId].BodyPart, GetCategory(marking));
    }

    /// <summary>
    /// What a body of another species shows of the looks that a body wears: only what it may have, with what it never goes without. The
    /// colours that the game gave stay, unless the species shows its skin colour there.
    /// </summary>
    public Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> FitWorn(HumanoidCharacterAppearance looks, string species, Sex? sex)
    {
        return Dress(looks.WithMarkings(EnsureValidMarkings(looks.Markings, species, sex, new())), species, true).Markings;
    }

    /// <summary>
    /// Some species show their skin colour on a marking, whatever was chosen.
    /// </summary>
    private Marking ShowSkin(Marking marking, string species, Color skin)
    {
        return MustMatchSkin(species, markings.Markings[marking.MarkingId].BodyPart, out var alpha)
            ? marking.WithColor(skin.WithAlpha(alpha))
            : marking;
    }

    /// <summary>
    /// Writes down what a conversion could not take over.
    /// </summary>
    public static void Log(ISawmill log, string character, IEnumerable<LooksFault> faults)
    {
        foreach (var fault in faults)
        {
            log.Warning($"Saved looks of {character}: {fault}");
        }
    }
}
