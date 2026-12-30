// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests.Movement;
using Content.IntegrationTests.Utility;
using Content.Shared.ActionBlocker;
using Content.Shared.Buckle;
using Content.Shared.Clumsy;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Cuffs;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Movement.Components;
using Content.Shared.Vehicle.Components;
using Content.Shared.Vehicle.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._GraveShift.Vehicles;

/// <summary>
/// Everything a person can sit on and drive: keys, hands, driving, getting off, handcuffs and damage.
/// </summary>
[TestOf(typeof(VehicleSystem))]
public sealed class VehicleRidingTest : MovementTest
{
    // Room to drive: a clown car throws its driver out when it hits a wall.
    protected override int Tiles => 5;

    // Nobody can sit on a folded one.
    private static readonly string[] Vehicles = GameDataScrounger.EntitiesWithComponent("StrapVehicle")
        .Where(id => !id.EndsWith("Folded"))
        .ToArray();

    /// <summary>
    /// Every key there is. Each vehicle that needs a key takes exactly one of them.
    /// </summary>
    private static readonly string[] Keys =
    {
        "VehicleKeyJanicart", "VehicleKeySecway", "VehicleKeySyndicateSegway", "VehicleKeyATV", "VehicleKeyForklift",
        "VehicleKeySkeletonMotorcycle", "BikeHorn",
    };

    private const string KeySlot = "key_slot";

    private ActionBlockerSystem Blocker => SEntMan.System<ActionBlockerSystem>();
    private SharedBuckleSystem Buckle => SEntMan.System<SharedBuckleSystem>();
    private ItemSlotsSystem Slots => SEntMan.System<ItemSlotsSystem>();

    [Test]
    [TestCaseSource(nameof(Vehicles))]
    [Description("Only the right key starts it, getting on frees the hand it needs, and getting off gives everything back.")]
    public async Task RidesWithTheRightKey(string prototype)
    {
        var vehicle = await SpawnVehicle(prototype);
        var keyed = SEntMan.HasComponent<GenericKeyedVehicleComponent>(vehicle);
        var needsHand = keyed || prototype == "MagicBroomstickVehicle";

        await Server.WaitAssertion(() =>
        {
            for (var i = 0; i < 2; i++)
            {
                var item = SSpawnAtPosition("Crowbar", Position(SPlayer));
                Assert.That(HandSys.TryPickupAnyHand(SPlayer, item, checkActionBlocker: false), Is.True);
            }
        });

        await GetOn(vehicle);
        await Server.WaitAssertion(() =>
        {
            Assert.That(CountHeld(blockers: true), Is.EqualTo(needsHand ? 1 : 0), "Wrong number of hands on the wheel.");
            Assert.That(CountHeld(blockers: false), Is.EqualTo(needsHand ? 1 : 2), "The rider dropped the wrong number of items.");
            Assert.That(SEntMan.GetComponent<EyeComponent>(SPlayer).Target, Is.EqualTo(vehicle));
            Assert.That(Blocker.CanMove(vehicle), Is.EqualTo(!keyed), "Only a vehicle without a key slot runs without a key.");

            if (!keyed)
                return;

            var fitting = 0;
            foreach (var id in Keys)
            {
                var key = SSpawnAtPosition(id, Position(vehicle));
                if (Slots.TryInsert(vehicle, KeySlot, key, null))
                    fitting++;
                else
                    SEntMan.DeleteEntity(key);
            }

            Assert.That(fitting, Is.EqualTo(1), "Exactly one kind of key must fit.");
            Assert.That(Blocker.CanMove(vehicle), Is.True, "The right key does not start it.");
        });

        // Nobody can get off again at once.
        await RunTicks(20);

        var start = Transform.GetWorldPosition(vehicle).X;
        await Move(DirectionFlag.West, 0.3f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Transform.GetWorldPosition(vehicle).X, Is.LessThan(start - 0.1f), "It does not move.");
            Assert.That(SEntMan.GetComponent<VehicleComponent>(vehicle).Operator, Is.EqualTo(SPlayer));

            if (keyed)
            {
                Assert.That(Slots.TryEject(vehicle, KeySlot, null, out _), Is.False, "Others can take the key while somebody drives.");
                Assert.That(Slots.TryEject(vehicle, KeySlot, SPlayer, out _), Is.True);
                Assert.That(Blocker.CanMove(vehicle), Is.False, "It still runs without its key.");
            }

            Assert.That(Buckle.TryUnbuckle(SPlayer, SPlayer), Is.True);
        });
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<VehicleComponent>(vehicle).Operator, Is.Null);
            Assert.That(CountHeld(blockers: true), Is.Zero, "The hand is still on the wheel.");
            Assert.That(SEntMan.GetComponent<EyeComponent>(SPlayer).Target, Is.Null, "The camera still follows the vehicle.");
            Assert.That(SEntMan.HasComponent<RelayInputMoverComponent>(SPlayer), Is.False);
            Assert.That(Blocker.CanMove(SPlayer), Is.True);
        });
    }

    [Test]
    [TestCaseSource(nameof(Vehicles))]
    [Description("A hit on the vehicle never hurts its rider, and a rider in handcuffs cannot drive it.")]
    public async Task DamageAndHandcuffs(string prototype)
    {
        var vehicle = await SpawnVehicle(prototype);
        await GetOn(vehicle);

        await Server.WaitAssertion(() =>
        {
            var damageable = SEntMan.System<DamageableSystem>();
            var rider = damageable.GetTotalDamage(SPlayer);
            var damage = new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } };
            damageable.TryChangeDamage(vehicle, damage, ignoreResistances: true);
            Assert.That(damageable.GetTotalDamage(vehicle).Float(), Is.EqualTo(5f));
            Assert.That(damageable.GetTotalDamage(SPlayer), Is.EqualTo(rider));

            Assert.That(Blocker.CanMove(SPlayer), Is.True);
            var cuffs = SSpawnAtPosition("Handcuffs", Position(SPlayer));
            Assert.That(SEntMan.System<SharedCuffableSystem>().TryAddNewCuffs(SPlayer, SPlayer, cuffs), Is.True);
        });
        await RunTicks(5);
        await Server.WaitAssertion(() => Assert.That(Blocker.CanMove(SPlayer), Is.False, "Handcuffed riders can still drive."));
    }

    private async Task<EntityUid> SpawnVehicle(string prototype)
    {
        // Only clowns can drive a clown car.
        await Server.WaitPost(() => SEntMan.EnsureComponent<ClumsyComponent>(SPlayer));
        return ToServer(await Spawn(prototype));
    }

    private async Task GetOn(EntityUid vehicle)
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(Buckle.TryBuckle(SPlayer, SPlayer, vehicle), Is.True);
            Assert.That(SEntMan.GetComponent<VehicleComponent>(vehicle).Operator, Is.EqualTo(SPlayer));
        });
        await RunTicks(5);
    }

    private int CountHeld(bool blockers)
    {
        var count = 0;
        foreach (var held in HandSys.EnumerateHeld(SPlayer))
        {
            if (SEntMan.HasComponent<VirtualItemComponent>(held) == blockers)
                count++;
        }

        return count;
    }
}
