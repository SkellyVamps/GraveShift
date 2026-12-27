// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._GraveShift.Humanoid;

/// <summary>
/// Turns the looks of saved characters from the old form into official's form and back. Needs no round and writes nothing.
/// The rules are in section 12 of Docs/Designs/body-system-port.md.
/// </summary>
/// <remarks>
/// The game doesn't use it yet: it still reads and writes the old form. Only the command "checksavedlooks" and the tests do.
/// An instance remembers what it worked out about a species, so make a new one after prototypes were reloaded.
/// </remarks>
public sealed partial class LooksConverter(IPrototypeManager prototypes, MarkingManager markings, IComponentFactory components)
{
    private static readonly ProtoId<OrganCategoryPrototype> Torso = "Torso";
    private static readonly ProtoId<OrganCategoryPrototype> Head = "Head";
    private static readonly ProtoId<OrganCategoryPrototype> Groin = "Groin";
    private static readonly ProtoId<OrganCategoryPrototype> Eyes = "Eyes";
    private static readonly ProtoId<OrganCategoryPrototype> ArmLeft = "ArmLeft";
    private static readonly ProtoId<OrganCategoryPrototype> ArmRight = "ArmRight";
    private static readonly ProtoId<OrganCategoryPrototype> HandLeft = "HandLeft";
    private static readonly ProtoId<OrganCategoryPrototype> HandRight = "HandRight";
    private static readonly ProtoId<OrganCategoryPrototype> LegLeft = "LegLeft";
    private static readonly ProtoId<OrganCategoryPrototype> LegRight = "LegRight";
    private static readonly ProtoId<OrganCategoryPrototype> FootLeft = "FootLeft";
    private static readonly ProtoId<OrganCategoryPrototype> FootRight = "FootRight";

    /// <summary>
    /// Which organ owns which layer. In stage 8 the VisualOrganMarkings of the organs say this, see <see cref="GetOwners"/>.
    /// </summary>
    private static readonly Dictionary<HumanoidVisualLayers, ProtoId<OrganCategoryPrototype>> Owners = new()
    {
        [HumanoidVisualLayers.Special] = Torso,
        [HumanoidVisualLayers.Tail] = Torso,
        [HumanoidVisualLayers.TailBehind] = Torso,
        [HumanoidVisualLayers.TailBehindBackpack] = Torso,
        [HumanoidVisualLayers.TailOversuit] = Torso,
        [HumanoidVisualLayers.Wings] = Torso,
        [HumanoidVisualLayers.Chest] = Torso,
        [HumanoidVisualLayers.UndergarmentTop] = Torso,
        [HumanoidVisualLayers.UndergarmentBottom] = Torso,
        [HumanoidVisualLayers.Groin] = Groin,
        [HumanoidVisualLayers.Hair] = Head,
        [HumanoidVisualLayers.FacialHair] = Head,
        [HumanoidVisualLayers.Face] = Head,
        [HumanoidVisualLayers.Head] = Head,
        [HumanoidVisualLayers.Snout] = Head,
        [HumanoidVisualLayers.SnoutCover] = Head,
        [HumanoidVisualLayers.HeadSide] = Head,
        [HumanoidVisualLayers.HeadTop] = Head,
        [HumanoidVisualLayers.Eyes] = Eyes,
        [HumanoidVisualLayers.OverEyes] = Eyes,
        [HumanoidVisualLayers.LArm] = ArmLeft,
        [HumanoidVisualLayers.RArm] = ArmRight,
        [HumanoidVisualLayers.LHand] = HandLeft,
        [HumanoidVisualLayers.RHand] = HandRight,
        [HumanoidVisualLayers.LLeg] = LegLeft,
        [HumanoidVisualLayers.RLeg] = LegRight,
        [HumanoidVisualLayers.LFoot] = FootLeft,
        [HumanoidVisualLayers.RFoot] = FootRight,
    };

    private readonly Dictionary<string, Dictionary<HumanoidVisualLayers, ProtoId<OrganCategoryPrototype>>> _owners = new();
    private readonly Dictionary<string, Dictionary<HumanoidVisualLayers, int>> _limits = new();

    /// <summary>
    /// The organ that owns each layer in the body of a species. Every layer has one owner at most.
    /// </summary>
    public IReadOnlyDictionary<HumanoidVisualLayers, ProtoId<OrganCategoryPrototype>> GetOwners(string species)
    {
        if (_owners.TryGetValue(species, out var owners))
            return owners;

        var organs = GetOrgans(species)
                     // No body to go by, for example an unknown species or a borg. The game makes humans of them.
                     ?? GetOrgans(SharedHumanoidAppearanceSystem.DefaultSpecies)
                     ?? [];

        owners = new();
        foreach (var (layer, owner) in Owners)
        {
            if (organs.Contains(owner))
                owners[layer] = owner;
            else if (owner == Eyes && organs.Contains(Head))
                owners[layer] = Head; // Slimes, Diona and others have no eyes to lose, but may wear markings there.
        }

        _owners[species] = owners;
        return owners;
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

    private HashSet<ProtoId<OrganCategoryPrototype>>? GetOrgans(string species)
    {
        if (!prototypes.TryIndex<SpeciesPrototype>(species, out var speciesPrototype)
            || !prototypes.TryIndex(speciesPrototype.Prototype, out var mob)
            || !mob.TryComp<InitialBodyComponent>(out var body, components))
        {
            return null;
        }

        return body.Organs.Keys.ToHashSet();
    }

    /// <summary>
    /// How many markings a layer may hold: today's limits of all categories that can put a marking there, added up.
    /// Null means no limit, as soon as one of these categories has none.
    /// </summary>
    public int? GetLimit(string species, HumanoidVisualLayers layer)
    {
        if (!_limits.TryGetValue(species, out var limits))
        {
            limits = MakeLimits(species);
            _limits[species] = limits;
        }

        return limits.TryGetValue(layer, out var limit) ? limit : null;
    }

    private Dictionary<HumanoidVisualLayers, int> MakeLimits(string species)
    {
        var limits = new Dictionary<HumanoidVisualLayers, int>();
        if (!prototypes.TryIndex<SpeciesPrototype>(species, out var speciesPrototype))
            return limits;

        var points = prototypes.Index(speciesPrototype.MarkingPoints).Points;
        var sources = new HashSet<(HumanoidVisualLayers Layer, MarkingCategories Category)>();
        foreach (var marking in markings.Markings.Values)
        {
            if (Enum.GetValues<Sex>().Any(sex => markings.CanBeApplied(species, sex, marking, prototypes)))
                sources.Add((marking.BodyPart, marking.MarkingCategory));
        }

        // A default marking counts for the category that names it, which can be another than its own.
        foreach (var (category, limit) in points)
        {
            foreach (var id in limit.DefaultMarkings)
            {
                if (markings.Markings.TryGetValue(id, out var marking))
                    sources.Add((marking.BodyPart, category));
            }
        }

        foreach (var layer in sources.GroupBy(source => source.Layer))
        {
            if (layer.All(source => points.ContainsKey(source.Category)))
                limits[layer.Key] = layer.Sum(source => points[source.Category].Points);
        }

        return limits;
    }

    /// <summary>
    /// From the old form to official's. Keeps everything that has a place, also what is over a limit or not for the species:
    /// that is for <see cref="EnsureValid"/>.
    /// </summary>
    /// <param name="old">The looks in the old form.</param>
    /// <param name="species">The species of the character.</param>
    /// <param name="faults">Gets what has no place. Log it, see <see cref="Log"/>, and keep the old values.</param>
    public OrganLooks Convert(OldLooks old, string species, List<LooksFault> faults)
    {
        var all = new List<Marking>(old.Markings);
        AddStyle(old.Hair, old.HairColor, MarkingCategories.Hair, HairStyles.DefaultHairStyle);
        AddStyle(old.Beard, old.BeardColor, MarkingCategories.FacialHair, HairStyles.DefaultFacialHairStyle);
        return new OrganLooks(HumanoidCharacterAppearance.ClampColor(old.Eyes),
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
        var owners = GetOwners(species);
        var result = new Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>();
        foreach (var marking in list)
        {
            if (!markings.TryGetMarking(marking, out var prototype))
            {
                faults.Add(new LooksFault(LooksFaultKind.UnknownMarking, ToText(marking)));
                continue;
            }

            if (!owners.TryGetValue(prototype.BodyPart, out var organ))
            {
                faults.Add(new LooksFault(LooksFaultKind.NoOrgan, ToText(marking)));
                continue;
            }

            GetLayer(result, organ, prototype.BodyPart).Add(new Marking(marking));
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
    public OldLooks ConvertBack(OrganLooks looks, OldLooks? before = null)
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
            return HumanoidCharacterAppearance.ClampColor(style is { MarkingColors.Count: > 0 } ? style.MarkingColors[0] : without ?? Color.Black);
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
    public OrganLooks EnsureValid(OrganLooks looks, string species, Sex sex, List<LooksFault> faults)
    {
        var skin = HumanoidCharacterAppearance.ClampColor(looks.SkinColor);
        var eyes = HumanoidCharacterAppearance.ClampColor(looks.EyeColor);
        var all = ConvertMarkings(Flatten(looks.Markings), species, faults);
        if (!prototypes.TryIndex<SpeciesPrototype>(species, out var speciesPrototype))
            return new OrganLooks(eyes, skin, all);

        skin = prototypes.Index(speciesPrototype.SkinColoration).Strategy.EnsureVerified(skin);
        foreach (var (organ, layers) in all)
        {
            foreach (var (layer, list) in layers)
            {
                list.RemoveAll(marking => !markings.TryGetMarking(marking, out var prototype)
                                          || !markings.CanBeApplied(species, sex, prototype, prototypes));
                Trim(list, layer, species, speciesPrototype);
                for (var i = 0; i < list.Count; i++)
                {
                    list[i] = FixColors(list[i]);
                }

                if (list.Count == 0)
                    layers.Remove(layer);
            }

            if (layers.Count == 0)
                all.Remove(organ);
        }

        return new OrganLooks(eyes, skin, all);
    }

    /// <summary>
    /// Takes markings off a layer that holds more than its limit. Only those go that are above today's limit of their own category,
    /// the last ones first. So nothing goes that is worn today.
    /// </summary>
    private void Trim(List<Marking> list, HumanoidVisualLayers layer, string species, SpeciesPrototype speciesPrototype)
    {
        if (GetLimit(species, layer) is not { } limit || list.Count <= limit)
            return;

        // A layer only has a limit if all its categories have one.
        var points = prototypes.Index(speciesPrototype.MarkingPoints).Points;
        var counts = list.GroupBy(GetCategory).ToDictionary(category => category.Key, category => category.Count());
        for (var i = list.Count - 1; i >= 0 && list.Count > limit; i--)
        {
            var category = GetCategory(list[i]);
            if (counts[category] <= points[category].Points)
                continue;

            counts[category]--;
            list.RemoveAt(i);
        }
    }

    private MarkingCategories GetCategory(Marking marking) => markings.Markings[marking.MarkingId].MarkingCategory;

    /// <summary>
    /// The colours that are there stay. Missing ones become like the last one, or white if there is none. Surplus ones go.
    /// </summary>
    private Marking FixColors(Marking marking)
    {
        var count = markings.Markings[marking.MarkingId].Sprites.Count;
        if (marking.MarkingColors.Count == count)
            return marking;

        var colors = marking.MarkingColors.Take(count).ToList();
        var last = colors.Count > 0 ? colors[^1] : Color.White;
        while (colors.Count < count)
        {
            colors.Add(last);
        }

        return new Marking(marking.MarkingId, colors);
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
    public OrganLooks Dress(OrganLooks looks, string species)
    {
        if (!prototypes.TryIndex<SpeciesPrototype>(species, out var speciesPrototype))
            return looks;

        var list = Flatten(looks.Markings).Where(marking => markings.TryGetMarking(marking, out _)).ToList();
        var free = list.Where(marking => !IsForced(marking)).Select(GetCategory).ToHashSet();
        var categories = list.GroupBy(GetPlace).ToDictionary(place => place.Key, place => new Queue<Marking>(place.OrderBy(IsForced)));
        list = list.ConvertAll(marking => categories[GetPlace(marking)].Dequeue()).OrderBy(marking => !free.Contains(GetCategory(marking))).ToList();

        var worn = new MarkingSet();
        // A forced colour can depend on the colours of the others.
        foreach (var i in Enumerable.Range(0, list.Count).OrderBy(i => IsForced(list[i])))
        {
            list[i] = IsForced(list[i])
                ? new Marking(list[i].MarkingId, GetColors(list[i].MarkingId))
                : ShowSkin(list[i], species, looks.SkinColor);
            worn.AddBack(GetCategory(list[i]), list[i]);
        }

        // The same as MarkingSet.EnsureDefault, but nothing is added a second time.
        foreach (var (category, limit) in prototypes.Index(speciesPrototype.MarkingPoints).Points.OrderBy(points => points.Key))
        {
            var count = worn.TryGetCategory(category, out var present) ? present.Count : 0;
            for (var i = count; i < Math.Min(limit.DefaultMarkings.Count, limit.Points); i++)
            {
                var id = limit.DefaultMarkings[i];
                if (!markings.Markings.ContainsKey(id) || list.Any(marking => marking.MarkingId == id))
                    continue;

                var marking = new Marking(id, GetColors(id));
                worn.AddBack(category, marking);
                list.Add(marking);
            }
        }

        return looks with { Markings = ConvertMarkings(list, species, []) };

        List<Color> GetColors(string id) => MarkingColoring.GetMarkingLayerColors(markings.Markings[id], looks.SkinColor, looks.EyeColor, worn);

        bool IsForced(Marking marking) => markings.Markings[marking.MarkingId].ForcedColoring;

        (HumanoidVisualLayers, MarkingCategories) GetPlace(Marking marking) => (markings.Markings[marking.MarkingId].BodyPart, GetCategory(marking));
    }

    /// <summary>
    /// Some species show their skin colour on a marking, whatever was chosen.
    /// </summary>
    private Marking ShowSkin(Marking marking, string species, Color skin)
    {
        var shown = new Marking(marking);
        if (markings.MustMatchSkin(species, markings.Markings[marking.MarkingId].BodyPart, out var alpha, prototypes))
            shown.SetColor(skin.WithAlpha(alpha));
        return shown;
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
