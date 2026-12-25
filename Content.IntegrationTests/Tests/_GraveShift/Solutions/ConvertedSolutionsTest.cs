// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.IO;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._GraveShift.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Components;
using Robust.Shared.Containers;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Solutions;

/// <summary>
/// The prototypes that had their solutions in the old "SolutionContainerManager" format hold what they held before, or
/// what their newer list says where they had both. Map files that still have the old format load as before.
/// </summary>
[TestFixture, TestOf(typeof(MapSolutionsComponent))]
public sealed class ConvertedSolutionsTest : GameTest
{
    // Entities as Barratry, Leonid, Consul and Chloris have them. The first has its solution as data, the others were saved
    // while the map ran and have an entity for it.
    private const string OldMap = """
        meta:
          format: 7
          category: Map
          engineVersion: 266.0.0
          forkId: ""
          forkVersion: ""
          time: 04/27/2026 06:24:34
          entityCount: 8
        maps:
        - 1
        grids: []
        orphans: []
        nullspace: []
        tilemap:
          0: Space
        entities:
        - proto: ""
          entities:
          - uid: 1
            components:
            - type: MetaData
              name: Map with old solutions
            - type: Transform
            - type: Map
              mapPaused: True
            - type: GridTree
            - type: Broadphase
            - type: OccluderTree
          - uid: 5
            components:
            - type: MetaData
              name: solution - beaker
            - type: Transform
              parent: 4
            - type: Solution
              solution:
                maxVol: 50
                name: beaker
                reagents:
                - data: []
                  ReagentId: Bleach
                  Quantity: 40
            - type: ContainedSolution
              containerName: beaker
              container: 4
          - uid: 7
            components:
            - type: MetaData
              name: solution - battery
            - type: Transform
              parent: 6
            - type: Solution
              solution:
                maxVol: 7
                name: battery
                reagents: []
            - type: ContainedSolution
              containerName: battery
              container: 6
          - uid: 9
            components:
            - type: MetaData
              name: solution - beaker
            - type: Transform
              parent: 8
            - type: Solution
              solution:
                maxVol: 30
                name: beaker
                reagents:
                - data: []
                  ReagentId: Sedin
                  Quantity: 20
            - type: ContainedSolution
              containerName: beaker
              container: 8
        - proto: Syringe
          entities:
          - uid: 2
            components:
            - type: Transform
              pos: 0.5,0.5
              parent: 1
            - type: SolutionContainerManager
              solutions:
                injector:
                  temperature: 293.15
                  canReact: True
                  maxVol: 15
                  name: null
                  reagents:
                  - data: null
                    ReagentId: Hyronalin
                    Quantity: 12
        - proto: Beaker
          entities:
          - uid: 4
            components:
            - type: Transform
              pos: 1.5,0.5
              parent: 1
            - type: SolutionContainerManager
              solutions: null
              containers:
              - beaker
            - type: ContainerContainer
              containers:
                solution@beaker: !type:ContainerSlot
                  ent: 5
        - proto: PowerCellSmall
          entities:
          - uid: 6
            components:
            - type: Transform
              pos: 2.5,0.5
              parent: 1
            - type: SolutionContainerManager
              solutions: null
              containers:
              - battery
            - type: ContainerContainer
              containers:
                solution@battery: !type:ContainerSlot
                  ent: 7
        - proto: ChemistryEmptyVial
          entities:
          - uid: 8
            components:
            - type: Transform
              pos: 3.5,0.5
              parent: 1
            - type: SolutionContainerManager
              solutions: null
              containers:
              - beaker
            - type: ContainerContainer
              containers:
                solution@beaker: !type:ContainerSlot
                  ent: 9
        """;

    /// <summary>
    /// What the entities of the map hold once it runs.
    /// </summary>
    private static readonly (string Id, string Solution, float MaxVolume, (string Reagent, float Quantity)[] Contents)[] Mapped =
    [
        ("Syringe", "injector", 15, [("Hyronalin", 12)]),
        ("Beaker", "beaker", 50, [("Bleach", 40)]),
        ("PowerCellSmall", "battery", 7, []),
        ("ChemistryEmptyVial", "beaker", 30, [("Sedin", 20)]), // Not a name the vial has itself, so it is added.
    ];

    private static readonly ProtoId<ReagentPrototype> Protein = "UncookedAnimalProteins";
    private static readonly ProtoId<ReagentPrototype> MouseBites = "MouseBites";

    [SidedDependency(Side.Server)] private SharedContainerSystem _containers = default!;
    [SidedDependency(Side.Server)] private MapLoaderSystem _loader = default!;
    [SidedDependency(Side.Server)] private SharedSolutionContainerSystem _solutions = default!;

    /// <summary>
    /// Some of the converted things, one of every kind: what they hold and how much fits.
    /// </summary>
    private static readonly (string Id, string Solution, float MaxVolume, bool CanReact, (string Reagent, float Quantity)[] Contents)[] Converted =
    [
        ("OrganHumanBrain", "organ", 20, true, [("UncookedAnimalProteins", 10), ("Cognizine", 5), ("GreyMatter", 5)]),
        ("OrganHumanBrain", "food", 15, true, [("UncookedAnimalProteins", 5), ("GreyMatter", 5), ("Cognizine", 5)]),
        ("OrganHumanLungs", "Lung", 100, false, []),
        ("OrganHumanLungs", "organ", 10, true, [("Nutriment", 10)]),
        ("OrganVoxStomach", "stomach", 50, true, []),
        ("OrganRatKingStomach", "stomach", 800, true, []),
        ("LeftArmHuman", "food", 15, true, [("UncookedAnimalProteins", 15)]),
        ("BookTruth", "food", 10, true, [("Fiber", 10)]),
        ("SpaceCash100", "food", 1, true, [("Fiber", 1)]),
        ("WallReinforced", "food", 40, true, [("Iron", 33), ("Carbon", 7)]),
        ("PaintCanRed", "paint", 30, true, [("PaintRed", 30)]),
        ("MedicalPatchLarge", "drink", 40, true, []),
        ("GreySlimeExtract", "extract", 100, true, []),
        ("GreySlimeExtract", "food", 10, true, [("Slime", 5)]),
        ("XenobioVolatileOrgan", "battery", 15, true, []),
        ("XenobioVolatileOrgan", "food", 15, true, [("Slime", 15)]),
        ("MaterialFlowersAsh", "food", 2, true, [("Fiber", 2)]),
        ("portableChemicalMixer", "buffer", 600, false, []),

        ("CigaretteSyndicate", "smokable", 30, true, [("Nicotine", 10), ("Omnizine", 20)]), // Official's mix
        ("CigaretteSyndicate", "grinded", 15, true, [("Nicotine", 10), ("Omnizine", 5)]), // Goob's limit

        // The old list hid a newer one, and the newer one counts.
        ("MobMouse", "food", 30, true, [("UncookedAnimalProteins", 15), ("MouseBites", 3)]), // The bites are from the old list.
        ("MobMouse", "melee", 5, true, []),
        ("MobMouseCancer", "food", 30, true, [("UncookedAnimalProteins", 5), ("Uranium", 10)]),
        ("MobMouseCancer", "melee", 5, true, []),
        ("OrganCakLungs", "food", 15, true, [("Nutriment", 7.5f), ("Vitamin", 1.25f), ("Sugar", 1.25f)]),
        ("OrganCakLungs", "Lung", 100, false, []),
        ("OrganBreadDogStomach", "food", 15, true, [("Nutriment", 12.5f), ("Protein", 1.25f)]),
        ("OrganBreadDogStomach", "stomach", 40, true, []),
        ("OrganBananaMenLungs", "food", 30, true, [("Nutriment", 8), ("Vitamin", 2), ("JuiceBanana", 5)]),
        ("OrganBananaMenLungs", "organ", 10, true, [("Nutriment", 10)]),
        ("OrganBananaMenLungs", "Lung", 100, false, []),
    ];

    [Test]
    public async Task ContentsAreRight()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var (id, name, maxVolume, canReact, contents) in Converted)
                {
                    var uid = SEntMan.SpawnAttachedTo(id, map.GridCoords);
                    var found = _solutions.TryGetSolution(uid, name, out _, out var solution);
                    Assert.That(found, Is.True, $"{id} has no solution {name}.");
                    if (solution != null)
                        AssertHolds(solution, maxVolume, canReact, contents, $"{id}, {name}");

                    SEntMan.DeleteEntity(uid);
                }

                var cigarette = SEntMan.SpawnAttachedTo("CigaretteSyndicate", map.GridCoords);
                Assert.That(_solutions.EnumerateSolutions(cigarette).Count(), Is.EqualTo(2), "The syndicate cigarette needs one solution to smoke and one to grind.");
            }
        });
    }

    /// <summary>
    /// The mice that had mouse bites before the conversion have them, and no other creature does.
    /// </summary>
    [Test]
    [RunOnSide(Side.Server)]
    public void MiceHaveMouseBites()
    {
        var found = SProtoMan.EnumeratePrototypes<EntityPrototype>()
            .Where(p => !p.Abstract && !Pair.IsTestPrototype(p) && p.HasComp<MobStateComponent>(SEntMan.ComponentFactory))
            .Where(p => _solutions.TryGetSolution(p, "food", out Solution? food) && food.ContainsPrototype(MouseBites))
            .ToDictionary(p => p.ID, p =>
            {
                _solutions.TryGetSolution(p, "food", out Solution? food);
                return (food!.GetTotalPrototypeQuantity(Protein), food.GetTotalPrototypeQuantity(MouseBites));
            });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.Keys, Is.EquivalentTo(new[]
            {
                "MobMouse", "MobMouseDead", "MobMouse1", "MobMouse2", "MobMouseBlob",
                "MobMousePlague", "MobMousePandemic", "MobMouseSentient", "MouseMenace", "MobNukieMouse",
            }));
            Assert.That(found.Values, Is.All.EqualTo((FixedPoint2.New(15), FixedPoint2.New(3))));
        }
    }

    /// <summary>
    /// The old format is for map files only.
    /// </summary>
    [Test]
    [RunOnSide(Side.Server)]
    public void NoPrototypeUsesTheOldFormat()
    {
        var old = SProtoMan.EnumeratePrototypes<EntityPrototype>()
            .Where(p => !Pair.IsTestPrototype(p) && p.HasComp<MapSolutionsComponent>(SEntMan.ComponentFactory))
            .Select(p => p.ID);

        Assert.That(old, Is.Empty, "Use Solution or SolutionManager instead of SolutionContainerManager.");
    }

    [Test]
    public async Task OldMapDataIsRead()
    {
        LoadResult? result = null;
        await Server.WaitAssertion(() =>
        {
            var options = MapLoadOptions.Default with
            {
                DeserializationOptions = DeserializationOptions.Default with { InitializeMaps = true },
            };
            Assert.That(_loader.TryLoadGeneric(new StringReader(OldMap), nameof(OldMapDataIsRead), out result, options), Is.True);

            using (Assert.EnterMultipleScope())
            {
                foreach (var (id, name, maxVolume, contents) in Mapped)
                {
                    var uid = Find(result!, id);
                    var found = _solutions.TryGetSolution(uid, name, out _, out var solution);
                    Assert.That(found, Is.True, $"{id} has no solution {name}.");
                    if (solution != null)
                        AssertHolds(solution, maxVolume, true, contents, $"{id}, {name}");

                    Assert.That(_containers.TryGetContainer(uid, $"solution@{name}", out _), Is.False, $"{id} still has the old container.");
                }
            }
        });

        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            foreach (var (id, _, _, _) in Mapped)
            {
                Assert.That(SEntMan.HasComponent<MapSolutionsComponent>(Find(result!, id)), Is.False, $"{id} still has the old data.");
            }

            _loader.Delete(result!);
        });
    }

    private EntityUid Find(LoadResult result, string prototype)
    {
        return result.Entities.Single(uid => SEntMan.EntityExists(uid)
            && SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == prototype);
    }

    private static void AssertHolds(Solution solution, float maxVolume, bool canReact, (string Reagent, float Quantity)[] contents, string what)
    {
        Assert.That(solution.MaxVolume, Is.EqualTo(FixedPoint2.New(maxVolume)), $"{what}: size");
        Assert.That(solution.CanReact, Is.EqualTo(canReact), $"{what}: whether it reacts");
        Assert.That(solution.Contents.ToDictionary(r => r.Reagent.Prototype.Id, r => r.Quantity),
            Is.EquivalentTo(contents.ToDictionary(c => c.Reagent, c => FixedPoint2.New(c.Quantity))),
            $"{what}: contents");
    }
}
