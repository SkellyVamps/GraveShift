// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Server.Footprints;
using Content.Goobstation.Shared.OfficeChair;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Body.Components;
using Content.Server.Chemistry.Components;
using Content.Shared.Body.Components;
using Content.Shared.Botany.Items.Components;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Nutrition.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown.Mapping;

namespace Content.IntegrationTests.Tests._GraveShift.Solutions;

/// <summary>
/// Solutions are created from prototypes instead of by name. The names that the components look for must be the ones
/// that the prototypes give.
/// </summary>
[TestFixture, TestOf(typeof(SharedSolutionContainerSystem))]
public sealed class SolutionPrototypeTest : GameTest
{
    private const string OldFormat = "GraveShiftOldFormatSolutions";
    private const string OldComponent = "SolutionContainerManager";
    private const string Lung = "GraveShiftTestLung";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {OldFormat}
  components:
  - type: {OldComponent}
    solutions:
      food:
        maxVol: 17
        reagents:
        - ReagentId: Water
          Quantity: 5

- type: entity
  id: {Lung}
  components:
  - type: Lung
";

    [SidedDependency(Side.Server)] private ISerializationManager _serialization = default!;
    [SidedDependency(Side.Server)] private SharedSolutionContainerSystem _solutions = default!;

    /// <summary>
    /// Whether the prototype itself gives the solution, in the new format or in the old one.
    /// </summary>
    private bool Lists(EntityPrototype prototype, string name)
    {
        if (_solutions.TryGetSolution(prototype, name, out Solution? _))
            return true;

        if (!prototype.Components.TryGetValue(OldComponent, out var old))
            return false;

        var data = (MappingDataNode) _serialization.WriteValue(old.Component.GetType(), old.Component);
        return data.TryGet<MappingDataNode>("solutions", out var solutions) && solutions.Has(name);
    }

    private string NameOf(EntProtoId<SolutionComponent> prototype)
    {
        return prototype.Get(SProtoMan, SEntMan.ComponentFactory).Id;
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void NamesAgree()
    {
        var factory = SEntMan.ComponentFactory;
        var food = NameOf(ProduceComponent.ProduceSolution);
        var blood = NameOf(BloodstreamComponent.BloodSolutionPrototype);
        var found = new HashSet<Type>();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(food, Is.EqualTo(SharedChemMaster.PillSolutionName));
            Assert.That(NameOf(FootprintSystem.PrintSolutionPrototype), Is.EqualTo(FootprintSystem.FootprintSolution));

            foreach (var prototype in SProtoMan.EnumeratePrototypes<EntityPrototype>().Where(p => !p.Abstract && !Pair.IsTestPrototype(p)))
            {
                var id = prototype.ID;

                if (prototype.TryComp<EdibleComponent>(out var edible, factory))
                {
                    found.Add(typeof(EdibleComponent));
                    Assert.That(Lists(prototype, edible.Solution), Is.True, $"{id} can be eaten but does not list the solution {edible.Solution}.");
                }

                if (prototype.TryComp<RandomFillSolutionComponent>(out var fill, factory))
                {
                    found.Add(typeof(RandomFillSolutionComponent));
                    Assert.That(Lists(prototype, fill.Solution), Is.True, $"{id} gets a random reagent but does not list the solution {fill.Solution}.");
                }

                if (prototype.TryComp<ProduceComponent>(out var produce, factory))
                {
                    found.Add(typeof(ProduceComponent));
                    Assert.That(produce.TargetSolution, Is.EqualTo(food), id);
                }

                if (prototype.TryComp<RocketChairComponent>(out var chair, factory))
                {
                    found.Add(typeof(RocketChairComponent));
                    Assert.That(chair.FuelSolution, Is.EqualTo(NameOf("SolutionRocketFuel")), id);
                }

                var hasBlood = prototype.TryComp<BloodstreamComponent>(out var bloodstream, factory);
                if (hasBlood)
                {
                    found.Add(typeof(BloodstreamComponent));
                    Assert.That(bloodstream!.BloodSolutionName, Is.EqualTo(blood), id);
                    Assert.That(bloodstream.BloodTemporarySolutionName, Is.EqualTo(NameOf(BloodstreamComponent.BloodTemporarySolutionPrototype)), id);
                }

                var hasLung = prototype.TryComp<LungComponent>(out var lung, factory);
                if (hasLung)
                {
                    found.Add(typeof(LungComponent));
                    Assert.That(lung!.SolutionName, Is.EqualTo(NameOf(LungComponent.LungSolution)), id);
                }

                if (!prototype.TryComp<MetabolizerComponent>(out var metabolizer, factory))
                    continue;

                found.Add(typeof(MetabolizerComponent));
                if (metabolizer.SolutionOnBody)
                {
                    Assert.That(metabolizer.SolutionName, Is.EqualTo(blood), id);
                }
                else
                {
                    var made = hasLung && lung!.SolutionName == metabolizer.SolutionName
                               || hasBlood && bloodstream!.BloodSolutionName == metabolizer.SolutionName
                               || Lists(prototype, metabolizer.SolutionName);
                    Assert.That(made, Is.True, $"Nothing gives {id} the solution {metabolizer.SolutionName} that it metabolizes.");
                }
            }
        }

        Assert.That(found, Has.Count.EqualTo(7), "Some of the components are on no prototype, so nothing was checked for them.");
    }

    [Test]
    public async Task EnsureByPrototype()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo(null, map.GridCoords);
            Assert.That(_solutions.EnsureSolution(uid, LungComponent.LungSolution, out var created), Is.False);
            Assert.That(created.Comp.Id, Is.EqualTo("Lung"));
            Assert.That(created.Comp.Solution.MaxVolume, Is.EqualTo(FixedPoint2.New(100)));
            Assert.That(created.Comp.Solution.CanReact, Is.False);

            // A second call finds the first solution and leaves it as it is.
            _solutions.SetCapacity(created, 42);
            Assert.That(_solutions.EnsureSolution(uid, LungComponent.LungSolution, out var again), Is.True);
            Assert.That(again.Owner, Is.EqualTo(created.Owner));
            Assert.That(again.Comp.Solution.MaxVolume, Is.EqualTo(FixedPoint2.New(42)));

            // Another solution goes beside it.
            Assert.That(_solutions.EnsureSolution(uid, ProduceComponent.ProduceSolution, out var food), Is.False);
            Assert.That(food.Owner, Is.Not.EqualTo(created.Owner));
            Assert.That(_solutions.TryGetSolution(uid, "Lung", out _), Is.True);
            Assert.That(_solutions.TryGetSolution(uid, "food", out _), Is.True);
        });
    }

    /// <summary>
    /// Goob's prototypes and the station maps still have their solutions in the old format.
    /// </summary>
    [Test]
    public async Task OldFormatIsRead()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo(OldFormat, map.GridCoords);
            Assert.That(_solutions.EnsureSolution(uid, ProduceComponent.ProduceSolution, out var food), Is.True);
            Assert.That(food.Comp.Solution.MaxVolume, Is.EqualTo(FixedPoint2.New(17)));
            Assert.That(food.Comp.Solution.Volume, Is.EqualTo(FixedPoint2.New(5)));
        });
    }

    [Test]
    public async Task LungCreatesItsSolution()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.SpawnAttachedTo(Lung, map.GridCoords);
            Assert.That(_solutions.TryGetSolution(uid, "Lung", out _, out var solution), Is.True);
            Assert.That(solution!.CanReact, Is.False);
        });
    }
}
