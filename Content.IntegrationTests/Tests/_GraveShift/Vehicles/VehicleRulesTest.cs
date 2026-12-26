// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.Goobstation.Shared.Vehicles;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.ActionBlocker;
using Content.Shared.Atmos;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Cuffs;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mech.EntitySystems;
using Content.Shared.Movement.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Stunnable;
using Content.Shared.Vehicle.Components;
using Content.Shared.Vehicle.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Vehicles;

/// <summary>
/// Rules about who can drive, who can be attacked, and what a vehicle survives. Needs no client.
/// </summary>
[TestOf(typeof(VehicleSystem))]
public sealed class VehicleRulesTest : GameTest
{
    private const string Human = "MobHuman";
    private const string WheelchairTraitId = "GraveShiftWheelchairTrait";

    // The components of the trait WheelchairBound, which are added to somebody who has just spawned.
    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {WheelchairTraitId}
  components:
  - type: BuckleOnMapInit
    prototype: VehicleWheelchair
  - type: LegsStartParalyzed
  - type: LegsParalyzed
";

    public override PoolSettings PoolSettings => PsDisconnected;

    [SidedDependency(Side.Server)] private readonly ActionBlockerSystem _blocker = null!;
    [SidedDependency(Side.Server)] private readonly AtmosphereSystem _atmos = null!;
    [SidedDependency(Side.Server)] private readonly SharedBuckleSystem _buckle = null!;
    [SidedDependency(Side.Server)] private readonly SharedCuffableSystem _cuffs = null!;
    [SidedDependency(Side.Server)] private readonly SharedContainerSystem _containers = null!;
    [SidedDependency(Side.Server)] private readonly DamageableSystem _damageable = null!;
    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = null!;
    [SidedDependency(Side.Server)] private readonly SharedMechSystem _mech = null!;
    [SidedDependency(Side.Server)] private readonly SleepingSystem _sleeping = null!;
    [SidedDependency(Side.Server)] private readonly ItemSlotsSystem _slots = null!;
    [SidedDependency(Side.Server)] private readonly SharedEntityStorageSystem _storage = null!;
    [SidedDependency(Side.Server)] private readonly SharedStunSystem _stun = null!;

    [Test]
    public async Task WheelchairTraitSpawnsSeated()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SSpawnAtPosition(Human, map.GridCoords);
            SEntMan.AddComponents(user, SProtoMan.Index(new EntProtoId(WheelchairTraitId)).Components, false);

            var chair = SComp<BuckleComponent>(user).BuckledTo;
            Assert.That(chair, Is.Not.Null, "Not seated.");
            Assert.That(SComp<VehicleComponent>(chair!.Value).Operator, Is.EqualTo(user));
            Assert.That(_blocker.CanMove(user), Is.True, "Cannot drive the wheelchair.");
        });
    }

    [Test]
    [Description("Somebody who is put in a seat asleep or in handcuffs gets control once they wake up or are freed.")]
    public async Task GetsControlLater([Values("VehicleWheelchair", "VehicleSecway")] string prototype, [Values] bool cuffed)
    {
        var map = await Pair.CreateTestMap();
        EntityUid vehicle = default, patient = default, cuffs = default;
        await Server.WaitAssertion(() =>
        {
            // The vacuum hurts, and pain wakes people up.
            var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            air.AdjustMoles(Gas.Oxygen, 21.824779f);
            air.AdjustMoles(Gas.Nitrogen, 82.10312f);
            _atmos.SetMapAtmosphere(map.MapUid, false, air);

            vehicle = SSpawnAtPosition(prototype, map.GridCoords);
            patient = SSpawnAtPosition(Human, map.GridCoords);
            var doctor = SSpawnAtPosition(Human, map.GridCoords);

            if (cuffed)
            {
                cuffs = SSpawnAtPosition("Handcuffs", map.GridCoords);
                Assert.That(_cuffs.TryAddNewCuffs(patient, doctor, cuffs), Is.True);
            }
            else
            {
                Assert.That(_sleeping.TrySleeping(patient), Is.True);
            }

            Assert.That(_buckle.TryBuckle(patient, doctor, vehicle), Is.True);
        });
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_blocker.CanMove(patient), Is.False);
            if (cuffed)
                _cuffs.Uncuff(patient, null, cuffs);
            else
                Assert.That(_sleeping.TryWaking(patient, force: true), Is.True);
        });
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<BuckleComponent>(patient).BuckledTo, Is.EqualTo(vehicle));
            Assert.That(SComp<VehicleComponent>(vehicle).Operator, Is.EqualTo(patient));
            Assert.That(_blocker.CanMove(patient), Is.True);
        });
    }

    [Test]
    [Description("A stun stops the driver only for as long as it lasts.")]
    public async Task DrivesAgainAfterStun([Values("VehicleWheelchair", "VehicleSecway")] string prototype)
    {
        var map = await Pair.CreateTestMap();
        EntityUid vehicle = default, driver = default;
        await Server.WaitAssertion(() =>
        {
            vehicle = SSpawnAtPosition(prototype, map.GridCoords);
            driver = SSpawnAtPosition(Human, map.GridCoords);
            Assert.That(_buckle.TryBuckle(driver, driver, vehicle), Is.True);
            Assert.That(_blocker.CanMove(driver), Is.True);
            Assert.That(_stun.TryUpdateStunDuration(driver, TimeSpan.FromSeconds(1)), Is.True);
            Assert.That(_blocker.CanMove(driver), Is.False);
        });
        await Pair.RunSeconds(1.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<StunnedComponent>(driver), Is.False);
            Assert.That(SComp<VehicleComponent>(vehicle).Operator, Is.EqualTo(driver));
            Assert.That(_blocker.CanMove(driver), Is.True, "Cannot drive after the stun.");
        });
    }

    [Test]
    [Description("Somebody in handcuffs cannot drive, but can walk once they are off the vehicle.")]
    public async Task CuffedRiderCanWalkAway([Values("ChairOfficeLight", "VehicleWheelchair")] string prototype)
    {
        var map = await Pair.CreateTestMap();
        EntityUid rider = default, guard = default;
        await Server.WaitAssertion(() =>
        {
            var vehicle = SSpawnAtPosition(prototype, map.GridCoords);
            rider = SSpawnAtPosition(Human, map.GridCoords);
            guard = SSpawnAtPosition(Human, map.GridCoords);
            Assert.That(_buckle.TryBuckle(rider, rider, vehicle), Is.True);
            Assert.That(_cuffs.TryAddNewCuffs(rider, guard, SSpawnAtPosition("Handcuffs", map.GridCoords)), Is.True);
            Assert.That(_blocker.CanMove(rider), Is.False);
        });

        await RunTicksSync(5);
        await Server.WaitPost(() => _buckle.Unbuckle(rider, guard));
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<BuckleComponent>(rider).BuckledTo, Is.Null);
            Assert.That(_blocker.CanMove(rider), Is.True, "Stuck next to the vehicle.");
        });
    }

    [Test]
    [Description("The box passes its damage to somebody inside who sleeps, and somebody in handcuffs can still move it.")]
    public async Task BoxOccupants()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var box = SSpawnAtPosition("BigBox", map.GridCoords);
            var sleeper = SSpawnAtPosition(Human, map.GridCoords);
            Assert.That(_sleeping.TrySleeping(sleeper), Is.True);
            Assert.That(_storage.Insert(sleeper, box), Is.True);
            Assert.That(SComp<VehicleComponent>(box).Operator, Is.Null);

            var before = _damageable.GetTotalDamage(sleeper);
            _damageable.TryChangeDamage(box, new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } }, ignoreResistances: true);
            Assert.That(_damageable.GetTotalDamage(sleeper), Is.GreaterThan(before), "The box protects the sleeper.");

            var secondBox = SSpawnAtPosition("BigBox", map.GridCoords);
            var prisoner = SSpawnAtPosition(Human, map.GridCoords);
            var guard = SSpawnAtPosition(Human, map.GridCoords);
            Assert.That(_cuffs.TryAddNewCuffs(prisoner, guard, SSpawnAtPosition("Handcuffs", map.GridCoords)), Is.True);
            Assert.That(_storage.Insert(prisoner, secondBox), Is.True);
            Assert.That(SComp<VehicleComponent>(secondBox).Operator, Is.EqualTo(prisoner));
            Assert.That(_blocker.CanMove(prisoner), Is.True, "Handcuffs stop the box.");
        });
    }

    [Test]
    [Description("Whoever closes the box from inside moves it, no matter who else ends up in it.")]
    public async Task BoxIsMovedByWhoClosesIt()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            // One of them is put in first. Each must get the box when they close it.
            var box = SSpawnAtPosition("BigBox", map.GridCoords);
            var people = new[] { SSpawnAtPosition(Human, map.GridCoords), SSpawnAtPosition(Human, map.GridCoords) };
            foreach (var closer in people)
            {
                _storage.OpenStorage(box);
                var ev = new ActivateInWorldEvent(closer, box, true);
                SEntMan.EventBus.RaiseLocalEvent(box, ev);

                foreach (var person in people)
                {
                    Assert.That(_containers.IsEntityInContainer(person), Is.True);
                }

                Assert.That(SComp<VehicleComponent>(box).Operator, Is.EqualTo(closer));
                Assert.That(_blocker.CanMove(closer), Is.True);
                Assert.That(SComp<RelayInputMoverComponent>(closer).RelayEntity, Is.EqualTo(box));
            }
        });
    }

    [Test]
    [Description("Trevor is no vehicle: he walks where he wants and his rider only holds on.")]
    public async Task TrevorWalksByHimself()
    {
        var map = await Pair.CreateTestMap();
        EntityUid trevor = default, rider = default;
        await Server.WaitAssertion(() =>
        {
            trevor = SSpawnAtPosition("MobTrevor", map.GridCoords);
            rider = SSpawnAtPosition(Human, map.GridCoords);
            Assert.That(_buckle.TryBuckle(rider, rider, trevor), Is.True);

            Assert.That(CountBlockedHands(rider), Is.EqualTo(1));
            Assert.That(_blocker.CanMove(trevor), Is.True);
            Assert.That(SEntMan.HasComponent<RelayInputMoverComponent>(rider), Is.False, "The rider steers Trevor.");
        });

        // Nobody can get off again at once.
        await RunTicksSync(20);
        await Server.WaitAssertion(() => Assert.That(_buckle.TryUnbuckle(rider, rider), Is.True));
        await RunTicksSync(5);
        await Server.WaitAssertion(() => Assert.That(CountBlockedHands(rider), Is.Zero));
    }

    [Test]
    [Description("Pacifists can hit an empty vehicle, mech or box, but not one with somebody in it.")]
    public async Task PacifistsSpareOccupiedVehicles([Values("VehicleWheelchair", "MechRipley", "BigBox")] string prototype)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var target = SSpawnAtPosition(prototype, map.GridCoords);
            var driver = SSpawnAtPosition(Human, map.GridCoords);
            var pacifist = SSpawnAtPosition(Human, map.GridCoords);
            SEntMan.EnsureComponent<PacifiedComponent>(pacifist);

            Assert.That(_blocker.CanAttack(pacifist, target), Is.True, "Cannot hit an empty one.");
            var entered = prototype switch
            {
                "MechRipley" => _mech.TryInsert(target, driver),
                "BigBox" => _storage.Insert(driver, target),
                _ => _buckle.TryBuckle(driver, driver, target),
            };
            Assert.That(entered, Is.True);
            Assert.That(_blocker.CanAttack(pacifist, target), Is.False, "Can hit one with somebody in it.");
        });
    }

    [Test]
    [Description("The janicart holds a trash bag, breaks at 50 damage until it is repaired, and is destroyed at 100.")]
    public async Task Janicart([Values("TrashBag", "TrashBagHolding")] string trashBag)
    {
        var map = await Pair.CreateTestMap();
        EntityUid cart = default;
        await Server.WaitAssertion(() =>
        {
            cart = SSpawnAtPosition("VehicleJanicart", map.GridCoords);
            Assert.That(SComp<MovementSpeedModifierComponent>(cart).BaseSprintSpeed, Is.EqualTo(8.5f));
            Assert.That(_slots.TryInsert(cart, "trashbag_slot", SSpawnAtPosition(trashBag, map.GridCoords), null), Is.True);
            Assert.That(_slots.TryInsert(cart, "key_slot", SSpawnAtPosition("VehicleKeyJanicart", map.GridCoords), null), Is.True);

            Hit(49);
            Assert.That(_blocker.CanMove(cart), Is.True, "Broken too early.");
            Hit(1);
            Assert.That(SComp<VehicleExtrasComponent>(cart).IsBroken, Is.True);
            Assert.That(_blocker.CanMove(cart), Is.False, "Still runs while broken.");
            _damageable.ClearAllDamage(cart);
            Assert.That(_blocker.CanMove(cart), Is.True, "The repair did not help.");

            Hit(99);
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(cart), Is.True, "Destroyed too early.");
            Hit(1);
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(cart), Is.False));
        return;

        void Hit(int damage)
        {
            _damageable.TryChangeDamage(cart, new DamageSpecifier { DamageDict = { ["Blunt"] = damage } }, ignoreResistances: true);
        }
    }

    private int CountBlockedHands(EntityUid user)
    {
        var count = 0;
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (SEntMan.HasComponent<VirtualItemComponent>(held))
                count++;
        }

        return count;
    }
}
