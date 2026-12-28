// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Chemistry.EntitySystems;
using Content.Server.Kitchen.EntitySystems;
using Content.Shared._GraveShift.Kitchen;
using Content.Shared.Kitchen.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Kitchen;

/// <summary>
/// Many species had human eyes until their looks moved to their organs. Their own eyes still go into an eyeball soup.
/// </summary>
[TestOf(typeof(CooksAsComponent))]
public sealed class EyeballSoupTest : InteractionTest
{
    /// <summary>
    /// The eyes of all species that had human eyes before.
    /// </summary>
    private static readonly string[] Eyes =
    [
        "OrganHumanEyes", "OrganChitinidEyes", "OrganDwarfEyes", "OrganFelinidEyes", "OrganFeroxiEyes", "OrganGingerbreadEyes",
        "OrganHarpyEyes", "OrganHydrakinEyes", "OrganMothEyes", "OrganOniEyes", "OrganReptilianEyes", "OrganResomiEyes",
        "OrganRodentiaEyes", "OrganShadowEyes", "OrganShadowlingEyes", "OrganTajaranEyes", "OrganVulpkaninEyes",
    ];

    [SidedDependency(Side.Server)] private readonly ServerMicrowaveSystem _microwaves = null!;
    [SidedDependency(Side.Server)] private readonly SharedContainerSystem _containers = null!;
    [SidedDependency(Side.Server)] private readonly SolutionContainerSystem _solutions = null!;

    [Test]
    public async Task EyesOfEverySpeciesMakeSoup()
    {
        // One microwave for each pair of eyes, all at the same time.
        var place = SEntMan.GetCoordinates(TargetCoords);
        var ovens = new Dictionary<string, (EntityUid Oven, EntityUid Eyes)>();
        await Server.WaitPost(() =>
        {
            foreach (var eyes in Eyes)
                ovens[eyes] = (SEntMan.SpawnAtPosition("KitchenMicrowave", place), SEntMan.SpawnAtPosition(eyes, place));
        });

        foreach (var (oven, _) in ovens.Values)
            ToggleNeedPower(FromServer(oven));
        await RunTicks(5);

        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var (name, (oven, eyes)) in ovens)
            {
                var microwave = SComp<MicrowaveComponent>(oven);
                var inside = _containers.GetContainer(oven, microwave.ContainerId);
                var beaker = SEntMan.SpawnAtPosition("LargeBeaker", place);
                Assert.That(_solutions.TryGetDrainableSolution(beaker, out var water, out _));
                _solutions.TryAddReagent(water!.Value, "Water", 10);

                foreach (var item in new[] { eyes, beaker }.Concat(new[] { "FoodBowlBig", "FoodCarrot", "FoodPotato" }.Select(id => SEntMan.SpawnAtPosition(id, place))))
                    Assert.That(_containers.Insert(item, inside), name);

                _microwaves.SetCookTime((oven, microwave), 10);
                _microwaves.StartCooking((oven, microwave), null);
                Assert.That(SEntMan.GetComponentOrNull<ActiveMicrowaveComponent>(oven)?.PortionedRecipe?.Recipe.Id, Is.EqualTo("RecipeEyeballSoup"), name);
            }
        }));

        await Pair.RunSeconds(10.5f);

        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var (name, (_, eyes)) in ovens)
                Assert.That(SEntMan.EntityExists(eyes), Is.False, $"{name} is still there.");

            var soups = SEntMan.AllEntities<MetaDataComponent>().Count(item => item.Comp.EntityPrototype?.ID == "FoodSoupEyeball");
            Assert.That(soups, Is.EqualTo(Eyes.Length));
        }));
    }
}
