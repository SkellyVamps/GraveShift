// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._GraveShift.Body;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;

namespace Content.IntegrationTests.Tests._GraveShift.Body.Looks;

/// <summary>
/// The looks of a creature are on its limbs: every limb has pictures and carries markings for some layers. Checks the
/// data of that for every species, in the game and in the character editor.
/// </summary>
/// <remarks>The data is in Prototypes/_GraveShift: Partial/limb_looks.yml, Partial/humanoid_components.yml and markings_groups.yml.</remarks>
[TestOf(typeof(VisualOrganComponent))]
public sealed class LayerOwnerTest : GameTest
{
    /// <summary>
    /// Layers on which markings were offered but never drawn. By the owner's decision they are no longer offered.
    /// </summary>
    private static readonly HashSet<(string Species, HumanoidVisualLayers Layer)> NoLongerOffered =
    [
        ("Abductor", HumanoidVisualLayers.FacialHair),
        ("Abductor", HumanoidVisualLayers.Hair),
        ("Diona", HumanoidVisualLayers.Tail),
        ("Gingerbread", HumanoidVisualLayers.FacialHair),
        ("Gingerbread", HumanoidVisualLayers.Hair),
        ("Harpy", HumanoidVisualLayers.Face),
        ("Harpy", HumanoidVisualLayers.Wings),
        ("Hydrakin", HumanoidVisualLayers.Eyes),
        ("IPC", HumanoidVisualLayers.Snout),
        ("Kobold", HumanoidVisualLayers.HeadSide),
        ("Plasmaman", HumanoidVisualLayers.Wings),
        ("Reptilian", HumanoidVisualLayers.Wings),
        ("Shadow", HumanoidVisualLayers.FacialHair),
        ("Shadowling", HumanoidVisualLayers.FacialHair),
        ("Shadowling", HumanoidVisualLayers.Hair),
        ("Skeleton", HumanoidVisualLayers.FacialHair),
        ("Skeleton", HumanoidVisualLayers.Hair),
        ("SlimePerson", HumanoidVisualLayers.HeadTop),
        ("SlimePerson", HumanoidVisualLayers.Snout),
        ("SlimePerson", HumanoidVisualLayers.Tail),
        ("Vox", HumanoidVisualLayers.HeadSide),
    ];

    [SidedDependency(Side.Client)] private readonly SpriteSystem _sprites = default!;
    [SidedDependency(Side.Client)] private readonly IResourceCache _resources = default!;

    private sealed record Limb(
        string Organ,
        VisualOrganComponent Visual,
        VisualOrganMarkingsComponent? Markings,
        Dictionary<HumanoidVisualLayers, ExtraLayer> Extra);

    /// <summary>
    /// Everything in the game, without what other tests bring along.
    /// </summary>
    private IEnumerable<EntityPrototype> Entities()
    {
        return CProtoMan.EnumeratePrototypes<EntityPrototype>().Where(p => !Pair.IsTestPrototype(p));
    }

    /// <summary>
    /// Every creature that can look like a character, with its species.
    /// </summary>
    private List<(EntityPrototype Prototype, SpeciesPrototype Species)> Creatures()
    {
        var creatures = new List<(EntityPrototype, SpeciesPrototype)>();
        foreach (var prototype in Entities().OrderBy(p => p.ID, StringComparer.Ordinal))
        {
            if (prototype.TryComp<HumanoidProfileComponent>(out var profile, CEntMan.ComponentFactory))
                creatures.Add((prototype, CProtoMan.Index(profile.Species)));
        }

        Assert.That(creatures, Is.Not.Empty);
        return creatures;
    }

    /// <summary>
    /// Every species that has a body, with its creature in the game.
    /// </summary>
    private List<(SpeciesPrototype Species, EntityPrototype Creature)> SpeciesWithBody()
    {
        var all = new List<(SpeciesPrototype, EntityPrototype)>();
        foreach (var species in CProtoMan.EnumeratePrototypes<SpeciesPrototype>().OrderBy(s => s.ID, StringComparer.Ordinal))
        {
            var creature = CProtoMan.Index(species.Prototype);
            // A cyborg has no body, and it has no character's looks today either.
            if (creature.TryComp<InitialBodyComponent>(out _, CEntMan.ComponentFactory))
                all.Add((species, creature));
        }

        Assert.That(all, Is.Not.Empty);
        return all;
    }

    private Dictionary<string, string> Organs(EntityPrototype creature)
    {
        return creature.TryComp<InitialBodyComponent>(out var body, CEntMan.ComponentFactory)
            ? body.Organs.ToDictionary(o => o.Key.Id, o => o.Value.Id)
            : [];
    }

    private List<Limb> Limbs(EntityPrototype creature)
    {
        var limbs = new List<Limb>();
        foreach (var organ in Organs(creature).Values)
        {
            var prototype = CProtoMan.Index(organ);
            var hasMarkings = prototype.TryComp<VisualOrganMarkingsComponent>(out var markings, CEntMan.ComponentFactory);
            var hasExtra = prototype.TryComp<ExtraVisualLayersComponent>(out var extra, CEntMan.ComponentFactory);
            if (prototype.TryComp<VisualOrganComponent>(out var visual, CEntMan.ComponentFactory))
                limbs.Add(new Limb(organ, visual, markings, hasExtra ? extra!.Layers : []));
            else
                Assert.That(!hasMarkings && !hasExtra, $"{organ} has markings or more pictures, but no picture of its own.");
        }

        return limbs;
    }

    private static HashSet<HumanoidVisualLayers> MarkedLayers(IEnumerable<Limb> limbs)
    {
        return limbs.SelectMany(l => l.Markings?.MarkingData.Layers ?? []).ToHashSet();
    }

    private static bool IsInGroup(MarkingPrototype marking, MarkingsGroupPrototype group)
    {
        return marking.GroupWhitelist?.Any(g => g.Id == group.ID) ?? !group.OnlyGroupWhitelisted;
    }

    /// <summary>
    /// The layers that the picture of a creature has. The prototype doesn't know them, only a creature that exists does.
    /// </summary>
    private HashSet<HumanoidVisualLayers> LayersOf(EntityPrototype prototype)
    {
        var creature = CEntMan.Spawn(prototype.ID);
        Entity<SpriteComponent?> sprite = (creature, CEntMan.GetComponent<SpriteComponent>(creature));
        var layers = Enum.GetValues<HumanoidVisualLayers>()
            .Where(layer => _sprites.LayerMapTryGet(sprite, layer, out _, false))
            .ToHashSet();
        CEntMan.DeleteEntity(creature);
        return layers;
    }

    [Test]
    [Description("Everything that can look like a character has official's components, and limbs that look like its species.")]
    public async Task EveryCharacterHasItsParts()
    {
        await Client.WaitAssertion(() => Assert.Multiple(() =>
        {
            var creatures = Creatures();
            foreach (var prototype in Entities())
            {
                if (prototype.HasComp<HumanoidAppearanceComponent>(CEntMan.ComponentFactory))
                    Assert.That(prototype.HasComp<HumanoidProfileComponent>(CEntMan.ComponentFactory), $"{prototype.ID} has no profile.");
            }

            foreach (var (prototype, species) in creatures)
            {
                Assert.That(prototype.HasComp<VisualBodyComponent>(CEntMan.ComponentFactory), $"{prototype.ID} doesn't show its limbs.");
                Assert.That(prototype.HasComp<HideableHumanoidLayersComponent>(CEntMan.ComponentFactory), $"{prototype.ID}: clothes can't hide anything.");

                var limbs = Limbs(prototype);
                Assert.That(limbs, Is.Not.Empty, $"{prototype.ID} has no limbs with a look.");
                foreach (var limb in limbs)
                {
                    Assert.That(limb.Markings?.MarkingData.Group.Id, Is.EqualTo(species.MarkingsGroup.Id), $"{prototype.ID}, {limb.Organ}: the look of another species");
                }
            }

            foreach (var species in CProtoMan.EnumeratePrototypes<SpeciesPrototype>())
            {
                foreach (var id in new[] { species.Prototype, species.DollPrototype })
                {
                    if (creatures.FirstOrDefault(c => c.Prototype.ID == id.Id).Species is { } found)
                        Assert.That(found.ID, Is.EqualTo(species.ID), $"{id} looks like another species.");
                }
            }
        }));
    }

    [Test]
    [Description("The figure in the character editor consists of the same limbs as the creature in the game.")]
    public async Task TheEditorShowsTheSameLimbs()
    {
        await Client.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var (species, creature) in SpeciesWithBody())
            {
                Assert.That(Organs(CProtoMan.Index(species.DollPrototype)), Is.EquivalentTo(Organs(creature)), species.ID);
            }
        }));
    }

    [Test]
    [Description("Two limbs never draw on the same layer, and every layer that is needed exists.")]
    public async Task EveryLayerHasOneOwner()
    {
        await Client.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var (prototype, species) in Creatures())
            {
                var limbs = Limbs(prototype);
                var pictures = limbs.SelectMany(l => l.Extra.Keys.Append((HumanoidVisualLayers) l.Visual.Layer).Select(layer => (Layer: layer, l.Organ))).ToList();
                var markings = limbs.SelectMany(l => (l.Markings?.MarkingData.Layers ?? []).Select(layer => (Layer: layer, l.Organ))).ToList();
                Assert.That(pictures.Select(p => p.Layer), Is.Unique, $"{prototype.ID}: layers with pictures");
                Assert.That(markings.Select(p => p.Layer), Is.Unique, $"{prototype.ID}: layers with markings");
                foreach (var (layer, organ) in pictures.Concat(markings).Distinct().GroupBy(p => p.Layer).Where(g => g.Count() > 1).Select(g => (g.Key, string.Join(" and ", g.Select(p => p.Organ)))))
                {
                    Assert.Fail($"{prototype.ID}: {layer} belongs to {organ}.");
                }

                // A marking can have pictures on other layers than its own.
                var group = CProtoMan.Index(species.MarkingsGroup);
                var marked = MarkedLayers(limbs);
                var needed = pictures.Select(p => p.Layer).Concat(marked).ToHashSet();
                foreach (var marking in CProtoMan.EnumeratePrototypes<MarkingPrototype>().Where(m => marked.Contains(m.BodyPart) && IsInGroup(m, group)))
                {
                    needed.UnionWith(marking.Sprites.Select(s => s.Layer).OfType<HumanoidVisualLayers>());
                }

                Assert.That(needed.Except(LayersOf(prototype)), Is.Empty, $"{prototype.ID}: missing layers");
            }
        }));
    }

    [Test]
    [Description("Looks are given to limbs by their category, so everything with a look needs the right one.")]
    public async Task EveryLimbHasItsCategory()
    {
        await Client.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var prototype in Entities().Where(p => p.HasComp<VisualOrganComponent>(CEntMan.ComponentFactory)))
                Assert.That(CategoryOf(prototype), Is.Not.Null, prototype.ID);

            foreach (var (prototype, _) in Creatures())
            {
                foreach (var (place, organ) in Organs(prototype).Where(o => CProtoMan.Index(o.Value).HasComp<VisualOrganComponent>(CEntMan.ComponentFactory)))
                {
                    // The second arm of somebody with three is the same limb as the first.
                    Assert.That(CategoryOf(CProtoMan.Index(organ)), Is.EqualTo(place.TrimEnd('2', '3', '4')), $"{prototype.ID}, {organ}");
                }
            }
        }));

        string? CategoryOf(EntityPrototype prototype)
        {
            return prototype.TryComp<OrganComponent>(out var organ, CEntMan.ComponentFactory) ? organ.Category?.Id : null;
        }
    }

    [Test]
    [Description("Every limb that a surgeon can attach to a character has a look, or it would be invisible there.")]
    public async Task EveryLimbForACharacterHasALook()
    {
        await Client.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var prototype in Entities())
            {
                if (!prototype.TryComp<BodyPartComponent>(out var part, CEntMan.ComponentFactory) || part.ToHumanoidLayers() == null)
                    continue;

                // Nobody can get a new chest, because everything else hangs on it. The tail of a carp has no picture on a character, and never had.
                if (part.PartType is not (BodyPartType.Chest or BodyPartType.Tail))
                    Assert.That(prototype.HasComp<VisualOrganComponent>(CEntMan.ComponentFactory), prototype.ID);
            }
        }));
    }

    [Test]
    [Description("Every picture of a limb exists, and a limb that looks different for a sex knows all sexes of its species.")]
    public async Task EveryPictureExists()
    {
        await Client.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var prototype in Entities())
            {
                if (prototype.TryComp<VisualOrganComponent>(out var visual, CEntMan.ComponentFactory))
                {
                    Check(prototype.ID, visual.Data);
                    foreach (var state in visual.SexStateOverrides?.Values.ToArray() ?? [])
                    {
                        Check(prototype.ID, new PrototypeLayerData { RsiPath = visual.Data.RsiPath, State = state });
                    }

                    // Without all of them, a change of sex wouldn't always take back the picture of the old one.
                    if (visual.SexStateOverrides is { } overrides)
                        Assert.That(overrides.Keys, Is.EquivalentTo(Enum.GetValues<Sex>()), prototype.ID);
                }

                if (!prototype.TryComp<ExtraVisualLayersComponent>(out var extra, CEntMan.ComponentFactory))
                    continue;

                Assert.That(extra.Layers, Is.Not.Empty, prototype.ID);
                foreach (var layer in extra.Layers.Values)
                {
                    Assert.That(layer.Data.State, Is.Not.Null, prototype.ID);
                    Check(prototype.ID, layer.Data);
                }
            }
        }));

        void Check(string id, PrototypeLayerData data)
        {
            Assert.That(data.State == null, Is.EqualTo(data.RsiPath == null), $"{id}: a picture without a file or a file without a picture");
            if (data.State == null || data.RsiPath == null)
                return;

            Assert.That(_resources.TryGetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / data.RsiPath, out var file), $"{id}: no file {data.RsiPath}");
            Assert.That(file?.RSI.TryGetState(data.State, out _), Is.True, $"{id}: no picture {data.State} in {data.RsiPath}");
        }
    }

    [Test]
    [Description("What a character gets without choosing it is allowed for the species, fits and is on the right layer.")]
    public async Task DefaultsAreAllowed()
    {
        await Client.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var (species, creature) in SpeciesWithBody())
            {
                var group = CProtoMan.Index(species.MarkingsGroup);
                var marked = MarkedLayers(Limbs(creature));
                foreach (var (key, limits) in group.Limits)
                {
                    var layer = (HumanoidVisualLayers) key;
                    Assert.That(marked, Does.Contain(layer), $"{species.ID} has limits for {layer}, but no limb with that layer.");
                    Assert.That(limits.Default, Has.Count.LessThanOrEqualTo(limits.Limit), $"{species.ID}, {layer}");
                    Assert.That(limits.NudityDefault, Has.Count.LessThanOrEqualTo(limits.Limit), $"{species.ID}, {layer}");
                    // Only layers that need a marking get one.
                    Assert.That(limits.Required || limits.Default.Count == 0, $"{species.ID}, {layer}: a default that is never given");
                    foreach (var marking in limits.Default.Select(id => CProtoMan.Index(id)))
                    {
                        Assert.That(marking.BodyPart, Is.EqualTo(layer), $"{species.ID}, {marking.ID}");
                        Assert.That(IsInGroup(marking, group), $"{marking.ID} isn't for {species.ID}.");
                    }

                    // Nobody chooses these, so they don't need to be offered.
                    foreach (var marking in limits.NudityDefault.Select(id => CProtoMan.Index(id)))
                    {
                        Assert.That(marking.BodyPart, Is.EqualTo(layer), $"{species.ID}, {marking.ID}");
                    }
                }
            }
        }));
    }

    /// <summary>
    /// The markings on a page of the records that a character can have.
    /// </summary>
    private static HashSet<string> RecordedNames(string[] page)
    {
        var names = new HashSet<string>();
        var none = false;
        foreach (var line in page)
        {
            // A heading says how many of a kind can be worn.
            if (line.StartsWith('['))
                none = line.EndsWith("limit 0", StringComparison.Ordinal);

            // Names have two spaces before them, or a sign where the sexes differ. One with "!" was offered but not kept.
            if (none || !line.StartsWith("  ", StringComparison.Ordinal) && !line.StartsWith("+ ", StringComparison.Ordinal))
                continue;

            names.UnionWith(line[2..]
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(word => !word.EndsWith('!') && !word.All(char.IsDigit))
                .Select(word => word.TrimEnd('*', '^')));
        }

        return names;
    }

    [Test]
    [Description("Every marking that a species was recorded with can still be worn, except on the layers that are no longer offered.")]
    public async Task RecordedMarkingsAreStillAllowed()
    {
        await Client.WaitAssertion(() => Assert.Multiple(() =>
        {
            var checkedNames = 0;
            foreach (var (species, creature) in SpeciesWithBody())
            {
                var page = LooksRecord.Read($"Allowed/{species.ID}.txt");
                Assert.That(page, Is.Not.Null, species.ID);

                var group = CProtoMan.Index(species.MarkingsGroup);
                var marked = MarkedLayers(Limbs(creature));
                foreach (var layer in NoLongerOffered.Where(p => p.Species == species.ID).Select(p => p.Layer))
                {
                    Assert.That(marked, Does.Not.Contain(layer), $"{species.ID}: {layer} is offered again.");
                }

                var names = RecordedNames(page!);
                checkedNames += names.Count;
                foreach (var name in names)
                {
                    if (!CProtoMan.TryIndex<MarkingPrototype>(name, out var marking))
                    {
                        Assert.Fail($"{species.ID}: {name} is gone.");
                        continue;
                    }

                    if (NoLongerOffered.Contains((species.ID, marking.BodyPart)))
                        continue;

                    Assert.That(IsInGroup(marking, group), $"{species.ID}: {name} is for others.");
                    Assert.That(marked, Does.Contain(marking.BodyPart), $"{species.ID}: no limb has {marking.BodyPart} for {name}.");
                    Assert.That(group.Limits.GetValueOrDefault(marking.BodyPart)?.Limit, Is.Not.EqualTo(0), $"{species.ID}: {name}, limit of {marking.BodyPart}");
                }
            }

            Assert.That(checkedNames, Is.GreaterThan(0));
        }));
    }
}
