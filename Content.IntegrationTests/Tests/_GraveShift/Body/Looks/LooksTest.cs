// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Humanoid;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Systems;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared._GraveShift.Humanoid;
using Content.Shared.Eye.Blinking;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Sprite;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Reflection;

namespace Content.IntegrationTests.Tests._GraveShift.Body.Looks;

/// <summary>
/// Shared by the tests that record looks. The looks are read from a connected client, after the server made the change.
/// </summary>
public abstract class LooksTest : GameTest
{
    protected static readonly Color HairColor = Color.FromHex("#C8641E");
    protected static readonly Color BeardColor = Color.FromHex("#1E64C8");
    protected static readonly Color EyeColor = Color.FromHex("#1EC864");

    /// <summary>
    /// Every picture of a marking gets its own colour, so that a mix-up shows.
    /// </summary>
    protected static readonly Color[] PictureColors =
    [
        Color.FromHex("#AA1111"), Color.FromHex("#11AA11"), Color.FromHex("#1111AA"), Color.FromHex("#AAAA11"),
        Color.FromHex("#AA11AA"), Color.FromHex("#11AAAA"), Color.FromHex("#777777"), Color.FromHex("#AA7711"),
    ];

    protected const string SpeciesFolder = "Species";
    protected const string NotSeenFile = "Markings/_NotSeen.txt";
    public const string NoName = "unnamed";
    public const string Empty = ": empty";
    public const string Limb = "limb: ";
    public const string OtherPicture = " (ANOTHER PICTURE than on the body, probably a fault)";
    private const string MarkingTitle = "== marking ";

    [SidedDependency(Side.Client)] protected readonly IReflectionManager CReflection = default!;
    [SidedDependency(Side.Client)] protected readonly SpriteSystem Sprites = default!;
    [SidedDependency(Side.Server)] protected readonly HumanoidAppearanceSystem Humanoids = default!;
    [SidedDependency(Side.Server)] protected readonly SharedBodySystem Body = default!;
    [SidedDependency(Side.Server)] protected readonly WoundSystem Wounds = default!;
    [SidedDependency(Side.Server)] protected readonly MarkingManager MarkingMan = default!;

    protected LooksAccess Looks = default!;
    protected EntityCoordinates Coords;

    public override async Task DoSetup()
    {
        await base.DoSetup();
        Looks = new LooksAccess(SEntMan, SProtoMan, MarkingMan);
        Coords = (await Pair.CreateTestMap()).GridCoords;
    }

    protected static string Hex(Color color)
    {
        return color.ToHex();
    }

    protected static string Number(float number)
    {
        return Math.Round(number, 3).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Every species, in an order that doesn't depend on how the prototypes were loaded.
    /// </summary>
    protected List<SpeciesPrototype> AllSpecies()
    {
        return SProtoMan.EnumeratePrototypes<SpeciesPrototype>().OrderBy(s => s.ID, StringComparer.Ordinal).ToList();
    }

    protected bool HasLooks(SpeciesPrototype species)
    {
        var probe = SEntMan.SpawnAtPosition(species.Prototype, Coords);
        var looks = Looks.HasLooks(probe);
        SEntMan.DeleteEntity(probe);
        return looks;
    }

    protected Color SkinFor(SpeciesPrototype species)
    {
        var skin = Looks.Skin(species);
        return skin.InputType == SkinColorationStrategyInput.Unary
            ? skin.FromUnary(60)
            : skin.ClosestSkinColor(Color.FromHex("#7F55AA"));
    }

    protected HumanoidCharacterProfile BareProfile(SpeciesPrototype species, Sex sex)
    {
        var looks = new HumanoidCharacterAppearance(EyeColor, SkinFor(species), []);
        return HumanoidCharacterProfile.DefaultWithSpecies(species.ID).WithSex(sex).WithCharacterAppearance(looks);
    }

    protected Marking Colored(string id)
    {
        var count = MarkingMan.Markings[id].Sprites.Count;
        return new Marking(id, Enumerable.Range(0, count).Select(i => PictureColors[i % PictureColors.Length]).ToList());
    }

    /// <summary>
    /// The markings to show: those named in the file, or a small choice that has every kind the species may wear.
    /// </summary>
    protected List<(string Id, string Kinds)> ChooseMarkings(SpeciesPrototype species)
    {
        var recorded = LooksRecord.Read($"{SpeciesFolder}/{species.ID}.txt");
        if (recorded != null)
        {
            return recorded.Where(line => line.StartsWith(MarkingTitle, StringComparison.Ordinal))
                .Select(line => line[MarkingTitle.Length..].Split(" (compared with")[0].Split(" - ", 2))
                .Select(parts => (parts[0], parts[1]))
                .ToList();
        }

        // Markings that this species can't show are left out: they are listed as faults elsewhere. So is hair with
        // several pictures, because the character editor colours only the first of them.
        var unseen = UnseenPlaces(species.ID);
        var candidates = MarkingMan.Markings.Values
            .Where(m => !unseen.Contains(Looks.Places(m))
                        && (m.MarkingCategory is not (MarkingCategories.Hair or MarkingCategories.FacialHair) || Looks.Pictures(m).Length == 1)
                        && m.ID != HairStyles.DefaultHairStyle.Id
                        && m.ID != HairStyles.DefaultFacialHairStyle.Id
                        && species.Sexes.Any(sex => Looks.CanChoose(m, species.ID, sex)))
            .OrderBy(m => m.ID, StringComparer.Ordinal)
            .Select(m => (m.ID, Kinds: Looks.Kinds(m)))
            .ToList();

        var missing = candidates.SelectMany(c => c.Kinds).ToHashSet();
        var chosen = new List<(string, string)>();
        while (missing.Count > 0)
        {
            var best = candidates.MaxBy(c => c.Kinds.Count(missing.Contains));
            chosen.Add((best.ID, string.Join(", ", best.Kinds)));
            missing.ExceptWith(best.Kinds);
        }

        return chosen.OrderBy(c => c.Item1, StringComparer.Ordinal).ToList();
    }

    private static HashSet<string> UnseenPlaces(string species)
    {
        return (LooksRecord.Read(NotSeenFile) ?? [])
            .SkipWhile(line => line != $"== {species}")
            .Skip(1)
            .TakeWhile(line => line != string.Empty)
            .Select(line => line.Split(": ")[0])
            .ToHashSet();
    }

    protected Sex SexFor(string marking, SpeciesPrototype species)
    {
        return species.Sexes.FirstOrDefault(
            sex => Looks.CanChoose(MarkingMan.Markings[marking], species.ID, sex),
            species.Sexes[0]);
    }

    protected HumanoidCharacterProfile WithMarkings(HumanoidCharacterProfile profile, IEnumerable<string> ids)
    {
        // In the old form, so that everything comes in the order of a saved character.
        var looks = MarkingMan.Looks.ConvertBack(profile.Appearance);
        foreach (var id in ids)
        {
            looks = MarkingMan.Markings[id].MarkingCategory switch
            {
                MarkingCategories.Hair => looks with { Hair = id, HairColor = HairColor },
                MarkingCategories.FacialHair => looks with { Beard = id, BeardColor = BeardColor },
                _ => looks with { Markings = [.. looks.Markings, Colored(id)] },
            };
        }

        return profile.WithCharacterAppearance(MarkingMan.Looks.Convert(looks, profile.Species, []));
    }

    /// <summary>
    /// A character with one marking of each category, as far as the first sex may wear them.
    /// </summary>
    protected HumanoidCharacterProfile DressedProfile(SpeciesPrototype species, List<(string Id, string Kinds)> chosen)
    {
        var sex = species.Sexes[0];
        return WithMarkings(BareProfile(species, sex), chosen
            .Where(c => SexFor(c.Id, species) == sex)
            .DistinctBy(c => MarkingMan.Markings[c.Id].MarkingCategory)
            .Select(c => c.Id));
    }

    /// <summary>
    /// Makes a creature on the server the way a player's character is made.
    /// </summary>
    protected EntityUid SpawnCharacter(HumanoidCharacterProfile profile)
    {
        var uid = SEntMan.SpawnAtPosition(SProtoMan.Index(profile.Species).Prototype, Coords);
        Humanoids.LoadProfile(uid, profile);
        return uid;
    }

    protected List<(EntityUid Id, string Name)> Limbs(EntityUid uid)
    {
        if (!Body.TryGetRootPart(uid, out var root))
            return [];

        var names = new Dictionary<string, int>();
        var limbs = new List<(EntityUid, string)>();
        foreach (var (id, part) in Body.GetBodyChildren(uid))
        {
            if (id == root.Value.Owner)
                continue;
            var name = part.Symmetry == BodyPartSymmetry.None ? $"{part.PartType}" : $"{part.Symmetry} {part.PartType}";
            name = name.ToLowerInvariant();
            var number = names[name] = names.GetValueOrDefault(name) + 1;
            limbs.Add((id, number == 1 ? name : $"{name} {number}"));
        }

        return limbs.OrderBy(l => l.Item2, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Takes a limb off the way surgery does, with everything that hangs on it. Returns what came off, the limb first.
    /// </summary>
    protected List<(EntityUid Part, EntityUid Parent, string Slot)> TakeOff(EntityUid limb)
    {
        var lost = new List<(EntityUid, EntityUid, string)>();
        foreach (var (part, _) in Body.GetBodyPartChildren(limb).ToArray())
        {
            if (Body.GetParentPartAndSlotOrNull(part) is { } parent)
                lost.Add((part, parent.Parent, parent.Slot));
        }

        Wounds.AmputateWoundableSafely(lost[0].Item2, limb, amputateChildrenSafely: true);
        return lost;
    }

    protected async Task LetClientSee()
    {
        await RunTicksSync(3);
        await RunUntilSynced();
    }

    /// <summary>
    /// What the client draws for something on the server, after everything has arrived.
    /// </summary>
    protected async Task<List<string>> Look(EntityUid uid)
    {
        await LetClientSee();
        List<string> look = [];
        await Client.WaitPost(() => look = SnapshotServerEntity(uid));
        return look;
    }

    protected List<string> SnapshotServerEntity(EntityUid uid)
    {
        return Snapshot(ToClientUid(uid));
    }

    /// <summary>
    /// Writes down everything the client draws for an entity, from the back to the front.
    /// </summary>
    /// <remarks>
    /// Places that show nothing are only named, because clothes are put there later. It makes no difference whether they
    /// are hidden or have no picture. Markings, clothes, wounds and typing signs that aren't seen are left out. So is
    /// the offset of the whole sprite, because floating and shivering creatures move all the time.
    /// </remarks>
    protected List<string> Snapshot(EntityUid clientUid)
    {
        var sprite = CEntMan.GetComponent<SpriteComponent>(clientUid);
        var names = new Dictionary<int, SortedSet<string>>();
        foreach (var key in Sprites.LayerMapKeys((clientUid, sprite)))
        {
            var (name, index) = key switch
            {
                HumanoidVisualLayers layer => (layer.ToString(), Sprites.LayerMapGet((clientUid, sprite), layer)),
                Enum other => ($"{other.GetType().Name}.{other}", Sprites.LayerMapGet((clientUid, sprite), other)),
                _ => ((string) key, Sprites.LayerMapGet((clientUid, sprite), (string) key)),
            };
            if (!names.TryGetValue(index, out var set))
                names[index] = set = new SortedSet<string>(StringComparer.Ordinal);
            set.Add(name);
        }

        var random = new HashSet<int>();
        if (CEntMan.TryGetComponent<RandomSpriteComponent>(clientUid, out var chance))
        {
            foreach (var key in chance.Selected.Keys)
            {
                if (CReflection.TryParseEnumReference(key, out var parsed)
                        ? Sprites.LayerMapTryGet((clientUid, sprite), parsed, out var index, false)
                        : Sprites.LayerMapTryGet((clientUid, sprite), key, out index, false))
                    random.Add(index);
            }
        }

        // Whoever blinks right now does so by chance.
        var eyelids = CEntMan.TryGetComponent<EyeBlinkingComponent>(clientUid, out var eyes) && eyes.Status == BlinkStatus.Normal && eyes.BlinkInProgress
            ? eyes.Eyelids.Select(e => e.LayerKey).ToHashSet()
            : [];

        var lines = new List<string>();
        var whole = new List<string>();
        if (sprite.Scale != System.Numerics.Vector2.One)
            whole.Add($"scale {Number(sprite.Scale.X)} x {Number(sprite.Scale.Y)}");
        if (sprite.Color != Color.White)
            whole.Add($"colour {Hex(sprite.Color)}");
        if (!sprite.Visible)
            whole.Add("invisible");
        if (whole.Count > 0)
            lines.Add($"whole sprite: {string.Join(", ", whole)}");

        for (var i = 0; i < sprite.LayerData.Count; i++)
        {
            var name = names.TryGetValue(i, out var keys) ? string.Join(" = ", keys) : NoName;
            var layer = sprite.LayerData[i];
            if (eyelids.Contains(name))
                continue;
            if (random.Contains(i))
                lines.Add($"{name}: a picture and colour by chance");
            else if (!layer.Blank && layer.Visible)
                lines.Add($"{name}: {Describe(layer, layer.Color)}");
            else if (IsPlace(name))
                lines.Add($"{name}{Empty}");
        }

        return lines;
    }

    private static bool IsPlace(string name)
    {
        return name != NoName
               && !name.Contains('-')
               && !name.EndsWith("Brute", StringComparison.Ordinal)
               && !name.EndsWith("Burn", StringComparison.Ordinal)
               && !name.EndsWith("Bleeding", StringComparison.Ordinal)
               && !name.StartsWith("TypingIndicator", StringComparison.Ordinal);
    }

    /// <summary>
    /// Writes down what a severed limb looks like: the limb with its colour, and its markings.
    /// </summary>
    /// <remarks>
    /// Some things about the markings are left out, because they were wrong when the pages were first recorded: they were tinted
    /// with the skin colour, lay over each other in another order than on the body, and lost linked colours and shaders.
    /// <see cref="OrganDrawingTest"/> checks that they are right now.
    /// </remarks>
    /// <param name="uid">The limb</param>
    /// <param name="body">What the whole body looked like</param>
    protected List<string> SnapshotSevered(EntityUid uid, List<string> body)
    {
        var client = ToClientUid(uid);
        var sprite = CEntMan.GetComponent<SpriteComponent>(client);
        var limbs = new List<string>();
        var markings = new List<string>();
        for (var i = 0; i < sprite.LayerData.Count; i++)
        {
            var layer = sprite.LayerData[i];
            if (layer.Blank || !layer.Visible)
                continue;

            var name = Sprites.LayerMapKeys((client, sprite)).OfType<string>()
                .FirstOrDefault(key => Sprites.LayerMapGet((client, sprite), key) == i);
            var marking = name == null ? null : MarkingMan.Markings.GetValueOrDefault(name.Split('-')[0]);
            if (marking == null)
            {
                if (markings.Count > 0)
                    limbs.Add("over the markings:");
                var look = Describe(layer, layer.Color * sprite.Color);
                var known = name != null || body.Any(line => line.Contains($"{look.Split(',')[0]},") || line.EndsWith(look.Split(',')[0]));
                limbs.Add($"{Limb}{look}{(known ? "" : OtherPicture)}");
            }
            else if (Looks.ChangesWhenSevered(marking, layer.State.Name!))
                markings.Add($"{name}: colours not compared");
            else
                markings.Add($"{name}: {Describe(layer, layer.Color)}");
        }

        return [.. limbs, .. markings.Order(StringComparer.Ordinal)];
    }

    private static string Describe(SpriteComponent.Layer layer, Color color)
    {
        var parts = new List<string>();
        if (layer.State.IsValid)
        {
            // A bleeding limb sometimes uses its second picture, by chance.
            var state = layer.State.Name!;
            if (state.EndsWith("_alt", StringComparison.Ordinal))
                state = state[..^4];
            var path = layer.ActualRsi?.Path.ToString().Replace("/Textures/", string.Empty) ?? "no file";
            parts.Add($"{path} {state}");
            if (layer.ActualState == null)
                parts.Add("MISSING PICTURE");
        }
        else
            parts.Add("loose texture");

        if (layer.CopyToShaderParameters is { } target)
            parts.Add($"bends {target.LayerKey}");
        if (color != Color.White)
            parts.Add(Hex(color));
        if (layer.ShaderPrototype is { } shader)
            parts.Add($"shader {shader}");
        else if (layer.Shader != null)
            parts.Add("own shader");
        if (layer.Scale != System.Numerics.Vector2.One)
            parts.Add($"scale {Number(layer.Scale.X)} x {Number(layer.Scale.Y)}");
        if (layer.Offset != System.Numerics.Vector2.Zero)
            parts.Add($"offset {Number(layer.Offset.X)}, {Number(layer.Offset.Y)}");
        return string.Join(", ", parts);
    }

    /// <summary>
    /// Leaves out what nobody can see.
    /// </summary>
    protected static List<string> OnlySeen(IEnumerable<string> lines)
    {
        return lines.Where(l => !l.EndsWith(Empty, StringComparison.Ordinal)).ToList();
    }
}
