// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Actions;
using Content.Shared.Inventory;
using Content.Shared.Ninja.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Antagonists;

/// <summary>
/// Things of antagonists that stopped working unnoticed when official's data met Goob's code.
/// </summary>
[TestFixture]
public sealed class RestoredAntagonistItemsTest : GameTest
{
    private const string Suit = "ClothingOuterSuitSpaceNinja";

    [SidedDependency(Side.Server)] private readonly InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private readonly SharedActionsSystem _actions = default!;
    [SidedDependency(Side.Server)] private readonly ContainerAirSystem _air = default!;

    [Test]
    public async Task WornNinjaSuitGivesItsActions()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var ninja = SSpawnAtPosition("MobHuman", map.GridCoords);
            SEntMan.AddComponent<SpaceNinjaComponent>(ninja); // the actions are for ninjas only
            var suit = SSpawnAtPosition(Suit, map.GridCoords);
            Assert.That(_inventory.TryEquip(ninja, suit, "outerClothing", force: true), Is.True);

            var actions = _actions.GetActions(ninja)
                .Select(action => SEntMan.GetComponent<MetaDataComponent>(action.Owner).EntityPrototype?.ID)
                .ToList();

            Assert.That(actions, Does.Contain("ActionCreateThrowingStar"));
            Assert.That(actions, Does.Contain("ActionCreateNanostraps"));
        });
    }

    [Test]
    [TestCase("SlingEgg")]
    [TestCase("SlingEggHatch")]
    [TestCase("SlingEggAscension")]
    public async Task ShadowlingEggHoldsAir(string prototype)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var egg = SSpawnAtPosition(prototype, map.GridCoords);
            Assert.That(_air.TryGetAirtightAir(egg, out _), Is.True);
        });
    }
}
