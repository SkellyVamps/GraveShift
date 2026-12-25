// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Kitchen;
using Content.Shared.Kitchen.EntitySystems;
using Content.Shared.Smoking;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Solutions;

/// <summary>
/// The cigarettes of the syndicate and blueshield packs hold official's mix of nicotine and omnizine, and a smoker gets both.
/// Grinding one gives less omnizine.
/// </summary>
[TestFixture, TestOf(typeof(SmokingSystem))]
public sealed class SyndicateCigaretteTest : GameTest
{
    private const string Human = "MobHuman";
    private const string Cigarette = "CigaretteSyndicate";
    private const string Nicotine = "Nicotine";
    private const string Omnizine = "Omnizine";

    [SidedDependency(Side.Server)] private readonly InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private readonly SharedContainerSystem _containers = default!;
    [SidedDependency(Side.Server)] private readonly SharedReagentGrinderSystem _grinder = default!;
    [SidedDependency(Side.Server)] private readonly SharedSolutionContainerSystem _solutions = default!;
    [SidedDependency(Side.Server)] private readonly SmokingSystem _smoking = default!;

    [Test]
    [TestCase("CigPackSyndicate")]
    [TestCase("CigPackBlueshield")]
    public async Task SmokerGetsBoth(string pack)
    {
        var map = await Pair.CreateTestMap();
        var human = EntityUid.Invalid;
        var cigarette = EntityUid.Invalid;

        await Server.WaitAssertion(() =>
        {
            var container = _containers.GetContainer(SSpawnAtPosition(pack, map.GridCoords), "storagebase");
            Assert.That(container.ContainedEntities.Select(uid => SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID),
                Is.EqualTo(Enumerable.Repeat(Cigarette, 10)));

            cigarette = container.ContainedEntities[0];
            var ground = _grinder.GetGrinderSolution(cigarette, GrinderProgram.Grind);
            Assert.That(ground, Is.Not.Null, "It cannot be ground.");
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Amount(ground!, Nicotine), Is.EqualTo(FixedPoint2.New(10)));
                Assert.That(Amount(ground!, Omnizine), Is.EqualTo(FixedPoint2.New(5)), "Grinding gives more healing than it should.");
                Assert.That(ground!.Volume, Is.EqualTo(FixedPoint2.New(15)));
            }

            human = SSpawnAtPosition(Human, map.GridCoords);
            Assert.That(_containers.Remove(cigarette, container), Is.True);
            Assert.That(_inventory.TryEquip(human, cigarette, "mask", silent: true, force: true), Is.True);
            _smoking.SetSmokableState(cigarette, SmokableState.Lit);
        });

        // The body uses both up at once, so look often.
        var nicotine = FixedPoint2.Zero;
        var omnizine = FixedPoint2.Zero;
        for (var i = 0; i < 100; i++)
        {
            await Pair.RunTicksSync(3);
            await Server.WaitPost(() =>
            {
                Assert.That(_solutions.TryGetSolution(human, BloodstreamComponent.DefaultBloodSolutionName, out _, out var blood), Is.True);
                nicotine = FixedPoint2.Max(nicotine, Amount(blood!, Nicotine));
                omnizine = FixedPoint2.Max(omnizine, Amount(blood!, Omnizine));
            });
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(_solutions.TryGetSolution(cigarette, "smokable", out _, out var left), Is.True);
            var nicotineSmoked = 10 - Amount(left!, Nicotine).Float();
            var omnizineSmoked = 20 - Amount(left!, Omnizine).Float();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(nicotine, Is.GreaterThan(FixedPoint2.Zero), "No nicotine reached the blood.");
                Assert.That(omnizine, Is.GreaterThan(FixedPoint2.Zero), "No omnizine reached the blood.");
                Assert.That(nicotineSmoked, Is.GreaterThan(0));
                Assert.That(omnizineSmoked, Is.EqualTo(2 * nicotineSmoked).Within(0.1f), "They are not smoked at the same pace.");
            }
        });
    }

    private static FixedPoint2 Amount(Solution solution, string reagent) => solution.GetTotalPrototypeQuantity(reagent);
}
