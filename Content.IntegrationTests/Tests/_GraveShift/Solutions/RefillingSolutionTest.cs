// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.EntityEffects.Effects.Damage;
using Content.Shared.FixedPoint;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Solutions;

/// <summary>
/// Goob's things that make their own reagents fill the right solution, eggs only hatch from unstable mutagen, and
/// Doctor's Delight heals. These settings were lost unnoticed when official changed the names or shapes of the fields.
/// </summary>
[TestFixture, TestOf(typeof(SolutionRegenerationSystem))]
public sealed class RefillingSolutionTest : GameTest
{
    private const string Mouse = "MobMouse";
    private const string Egg = "FoodEgg";
    private const string Homunculus = "MobHomunculus";
    private static readonly ProtoId<ReagentPrototype> DoctorsDelight = "DoctorsDelight";

    [SidedDependency(Side.Server)] private readonly SharedSolutionContainerSystem _solutions = default!;

    [Test]
    [TestCase("WelderAbductor", "welder", "WeldingFuel")]
    [TestCase("EverfullMug", "drink", "Omnizine")]
    [TestCase("DrinkOniGourd", "drink", "Sake")]
    [TestCase("BeastBloodGourd", "drink", "BeastBlood")]
    [TestCase("CentCommFlippo", "welder", "Plasma")]
    [TestCase("ModsuitDeviceMister", "spray", "Water")]
    [TestCase("ModsuitDeviceJanitorMister", "spray", "SpaceCleaner")]
    [TestCase("CardScJokerBlack", "injector", "Laughter")]
    [TestCase("CardScJokerNanotrasen", "injector", "Laughter")]
    [TestCase("CardScJokerSyndicate", "injector", "Tirizene")]
    [TestCase("ArmClawChangeling", "melee", "MuteToxin")]
    [TestCase("LollyChop", "melee", "Amatoxin")]
    [TestCase("MobNukieCarp", "melee", "CarpoToxin")]
    [TestCase(Mouse, "melee", "MouseBites")]
    public async Task EmptiedSolutionRefills(string prototype, string solution, string reagent)
    {
        var map = await Pair.CreateTestMap();
        SolutionComponent refilled = default!;

        await Server.WaitAssertion(() =>
        {
            var uid = SSpawnAtPosition(prototype, map.GridCoords);
            Assert.That(_solutions.TryGetSolution(uid, solution, out var found, out _), Is.True, "It has no such solution.");
            refilled = found!.Value.Comp;
            _solutions.RemoveAllSolution(found.Value);
            Assert.That(refilled.Solution.Volume, Is.EqualTo(FixedPoint2.Zero));
        });

        // The slowest ones refill every ten seconds.
        await PoolManager.WaitUntil(Server, () => refilled.Solution.ContainsPrototype(reagent), maxTicks: 700);
    }

    [Test]
    [Description("The bites that a mouse makes do not end up in its meat.")]
    public async Task MouseFoodStaysTheSame()
    {
        var map = await Pair.CreateTestMap();
        SolutionComponent food = default!;
        var before = FixedPoint2.Zero;

        await Server.WaitAssertion(() =>
        {
            var mouse = SSpawnAtPosition(Mouse, map.GridCoords);
            Assert.That(_solutions.TryGetSolution(mouse, "food", out var found, out _), Is.True);
            food = found!.Value.Comp;
            _solutions.SplitSolution(found.Value, FixedPoint2.New(5));
            before = food.Solution.Volume;
        });

        await Pair.RunSeconds(3);
        Assert.That(food.Solution.Volume, Is.EqualTo(before));
    }

    [Test]
    [TestCase("Water", false)]
    [TestCase("UnstableMutagen", true)]
    public async Task EggHatches(string reagent, bool hatches)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var egg = SSpawnAtPosition(Egg, map.GridCoords);
            Assert.That(_solutions.TryGetSolution(egg, "food", out var food, out _), Is.True);
            Assert.That(_solutions.TryAddReagent(food!.Value, reagent, FixedPoint2.New(5)), Is.True);
        });

        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var query = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
            var found = false;
            while (query.MoveNext(out var data))
                found |= data.EntityPrototype?.ID == Homunculus;

            Assert.That(found, Is.EqualTo(hatches));
        });
    }

    [Test]
    [RunOnSide(Side.Server)]
    public void DoctorsDelightHeals()
    {
        var heals = SProtoMan.Index(DoctorsDelight).Metabolisms!.Values
            .SelectMany(entry => entry.Effects)
            .OfType<HealthChange>()
            .ToList();

        Assert.That(heals, Is.Not.Empty);
        Assert.That(heals, Has.All.Matches<HealthChange>(effect => effect.Damage.GetTotal() < FixedPoint2.Zero));
    }
}
