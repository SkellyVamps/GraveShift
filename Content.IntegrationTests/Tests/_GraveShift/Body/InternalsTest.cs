// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.EntitySystems;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

[TestOf(typeof(SharedInternalsSystem))]
public sealed class InternalsTest : GameTest
{
    [SidedDependency(Side.Server)] private readonly InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private readonly SharedGasTankSystem _tanks = default!;

    [Test]
    [Description("A tank lets go of its user when the mask comes off, also right after the internals were switched on.")]
    public async Task MaskOffRightAfterSwitchingOn()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SEntMan.SpawnAtPosition("MobHuman", map.GridCoords);
            var tank = SEntMan.SpawnAtPosition("OxygenTankFilled", map.GridCoords);
            Assert.That(_inventory.TryEquip(user, SEntMan.SpawnAtPosition("ClothingMaskBreath", map.GridCoords), "mask", force: true));
            Assert.That(_inventory.TryEquip(user, tank, "back", force: true));
            var gasTank = SEntMan.GetComponent<GasTankComponent>(tank);
            var internals = SEntMan.GetComponent<InternalsComponent>(user);

            Assert.That(_tanks.ConnectToInternals((tank, gasTank), user));
            Assert.That(gasTank.User, Is.EqualTo(user));
            Assert.That(internals.GasTankEntity, Is.EqualTo(tank));

            Assert.That(_inventory.TryUnequip(user, "mask", force: true));
            Assert.That(internals.GasTankEntity, Is.Null);
            Assert.That(gasTank.User, Is.Null);
        });
    }
}
