// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.Goobstation.Shared.Sprinting;
using Content.IntegrationTests.Tests.Movement;
using Content.Shared.ActionBlocker;
using Content.Shared.Cuffs;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mech;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.Equipment.Components;
using Content.Shared.Mech.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Vehicle.Components;
using Content.Shared.Vehicle.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._GraveShift.Mechs;

/// <summary>
/// A player who walks a mech around, and one who works on a mech that somebody else pilots.
/// </summary>
[TestOf(typeof(MechSystem))]
public sealed class MechDrivingTest : MovementTest
{
    private const string Mech = "MechRipleyBattery";

    protected override int Tiles => 5;

    private ActionBlockerSystem Blocker => SEntMan.System<ActionBlockerSystem>();
    private SharedBatterySystem Battery => SEntMan.System<SharedBatterySystem>();
    private PowerCellSystem Cells => SEntMan.System<PowerCellSystem>();
    private VehicleSystem Vehicles => SEntMan.System<VehicleSystem>();

    [Test]
    [Description("The client of a pilot knows that a mounted mech gun may fire, and that a loose one may not.")]
    public async Task ClientsKnowWhereMechGunsFire()
    {
        EntityUid gun = default;
        EntityUid mech = default;
        await Server.WaitPost(() =>
        {
            gun = SSpawnAtPosition("WeaponMechCombatPulseRifle", SEntMan.GetCoordinates(PlayerCoords));
            mech = SSpawnAtPosition("MechGygaxBattery", SEntMan.GetCoordinates(PlayerCoords));
        });
        await RunTicks(5);
        await AssertMayFire(false);
        await Server.WaitAssertion(() => Assert.That(SEntMan.System<MechSystem>().TryInsertEquipment(mech, gun), Is.True));
        await RunTicks(5);
        await AssertMayFire(true);

        async Task AssertMayFire(bool expected)
        {
            await Client.WaitAssertion(() =>
            {
                var clientGun = ToClient(gun);
                var ev = new ShotAttemptedEvent
                {
                    User = CPlayer,
                    Used = (clientGun, CEntMan.GetComponent<GunComponent>(clientGun)),
                };
                CEntMan.EventBus.RaiseLocalEvent(clientGun, ref ev);
                Assert.That(ev.Cancelled, Is.EqualTo(!expected));
            });
        }
    }

    [Test]
    [Description("Walking uses one unit of battery power per second. Standing still and the lamp are free.")]
    public async Task WalkingUsesPower()
    {
        var mech = ToServer(await SpawnTarget(Mech, PlayerCoords));
        await DragDrop(Player, Target!.Value);
        await AwaitDoAfters();

        var charge = 0f;
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<VehicleComponent>(mech).Operator, Is.EqualTo(SPlayer), "The player did not get in.");
            SEntMan.System<UnpoweredFlashlightSystem>().SetLight(mech, true);
            charge = Charge(mech);
        });

        await RunSeconds(2f);
        var start = 0f;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Charge(mech), Is.EqualTo(charge), "Standing still with the lamp on uses power.");
            start = Transform.GetWorldPosition(mech).X;
        });

        await Move(DirectionFlag.West, 1.5f);
        await RunTicks(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(start - Transform.GetWorldPosition(mech).X, Is.EqualTo(2.25f * 1.5f).Within(0.5f), "distance");
            Assert.That(charge - Charge(mech), Is.EqualTo(1.5f).Within(0.2f), "power");
            charge = Charge(mech);
        });

        await RunSeconds(1f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Charge(mech), Is.EqualTo(charge), "It still uses power after the walk.");
            Assert.That(Vehicles.TryExit(mech), Is.True);
        });
        await RunTicks(10);

        // The player walks alone again, and the client agrees that nothing is left of the mech.
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.HasComponent<VehicleOperatorComponent>(CPlayer), Is.False);
            Assert.That(CEntMan.HasComponent<RelayInputMoverComponent>(CPlayer), Is.False);
            Assert.That(CEntMan.EntityQuery<VirtualItemComponent>(), Is.Empty);
        });
        await Server.WaitPost(() => start = Transform.GetWorldPosition(SPlayer).X);
        var parked = Transform.GetWorldPosition(mech).X;
        await Move(DirectionFlag.East, 0.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Transform.GetWorldPosition(SPlayer).X, Is.GreaterThan(start + 0.5f), "The player cannot walk.");
            Assert.That(Transform.GetWorldPosition(mech).X, Is.EqualTo(parked).Within(0.1f), "The mech follows its last pilot.");
        });
    }

    [Test]
    [Description("A mech does not walk without a battery, with an empty one, or with a pilot in handcuffs.")]
    public async Task StandsStill([Values] bool cuffed)
    {
        var mech = ToServer(await SpawnTarget(cuffed ? Mech : "MechRipley", PlayerCoords));
        await Server.WaitAssertion(() => Assert.That(Vehicles.TryEnter(mech, SPlayer), Is.True));
        await RunTicks(5);

        if (cuffed)
        {
            await Server.WaitAssertion(() =>
            {
                var cuffs = SSpawnAtPosition("Handcuffs", Position(SPlayer));
                Assert.That(SEntMan.System<SharedCuffableSystem>().TryAddNewCuffs(SPlayer, SPlayer, cuffs), Is.True);
            });
            await AssertStuck();
            return;
        }

        await AssertStuck();

        EntityUid cell = default;
        await Server.WaitAssertion(() =>
        {
            cell = SSpawnAtPosition("PowerCellHigh", Position(mech));
            Battery.SetCharge(cell, 0f);
            Assert.That(SEntMan.System<MechSystem>().InsertBattery(mech, cell), Is.True);
        });
        await AssertStuck();

        // It runs until the battery is empty.
        await Server.WaitPost(() => Battery.SetCharge(cell, 0.5f));
        var start = Transform.GetWorldPosition(mech).X;
        await Move(DirectionFlag.West, 1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(start - Transform.GetWorldPosition(mech).X, Is.InRange(0.5f, 2f));
            Assert.That(Charge(mech), Is.Zero);
            Assert.That(Blocker.CanMove(mech), Is.False);
        });
        return;

        async Task AssertStuck()
        {
            await RunTicks(5);
            var before = Transform.GetWorldPosition(mech).X;
            await Move(DirectionFlag.West, 0.5f);
            await Server.WaitAssertion(() => Assert.That(Transform.GetWorldPosition(mech).X, Is.EqualTo(before).Within(0.05f)));
        }
    }

    [Test]
    [Description("Somebody beside the mech can change its battery and add equipment while it is piloted, but only with the panel open for the battery.")]
    public async Task ServicedWhilePiloted()
    {
        var mech = ToServer(await SpawnTarget(Mech));
        EntityUid pilot = default, oldCell = default;
        await Server.WaitAssertion(() =>
        {
            pilot = SSpawnAtPosition("MobHuman", Position(mech));
            Assert.That(Vehicles.TryEnter(mech, pilot), Is.True);
            Assert.That(Cells.TryGetBatteryFromSlot(mech, out var cell), Is.True);
            oldCell = cell!.Value;
        });

        await InteractUsing(Pry);
        Assert.That(Cells.HasBattery(mech), Is.True, "The battery comes out through a closed panel.");
        await InteractUsing(Screw);
        await InteractUsing(Pry);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Cells.HasBattery(mech), Is.False, "The battery is still in.");
            Assert.That(SEntMan.EntityExists(oldCell), Is.True);
            Assert.That(Blocker.CanMove(mech), Is.False);
        });

        await InteractUsing("PowerCellMedium");
        await InteractUsing("MechEquipmentGrabber");
        await Server.WaitAssertion(() =>
        {
            Assert.That(Cells.TryGetBatteryFromSlot(mech, out var cell), Is.True, "The new battery is not in.");
            Assert.That(cell!.Value.Owner, Is.Not.EqualTo(oldCell));
            Assert.That(Blocker.CanMove(mech), Is.True);
            Assert.That(SEntMan.GetComponent<MechComponent>(mech).EquipmentContainer.ContainedEntities, Has.Count.EqualTo(1));
            Assert.That(SEntMan.GetComponent<VehicleComponent>(mech).Operator, Is.EqualTo(pilot));
        });
    }

    [Test]
    [Description("The pilot opens the control window, takes out equipment there, and the window closes when they leave.")]
    public async Task ControlWindow()
    {
        var mech = ToServer(await SpawnTarget(Mech, PlayerCoords));
        EntityUid clamp = default;
        await Server.WaitAssertion(() =>
        {
            clamp = SSpawnAtPosition("MechEquipmentGrabber", Position(mech));
            Assert.That(SEntMan.System<MechSystem>().TryInsertEquipment(mech, clamp), Is.True);
            Assert.That(Vehicles.TryEnter(mech, SPlayer), Is.True);
            SEntMan.EventBus.RaiseLocalEvent(mech, new MechOpenUiEvent());
        });
        await RunTicks(10);

        Assert.That(IsUiOpen(MechUiKey.Key), Is.True);
        await SendBui(MechUiKey.Key, new MechEquipmentRemoveMessage(SEntMan.GetNetEntity(clamp)));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<MechComponent>(mech).EquipmentContainer.ContainedEntities, Is.Empty);
            Assert.That(SEntMan.GetComponent<MechEquipmentComponent>(clamp).EquipmentOwner, Is.Null, "It still belongs to the mech.");
            Assert.That(Vehicles.TryExit(mech), Is.True);
        });
        await RunTicks(10);
        Assert.That(IsUiOpen(MechUiKey.Key), Is.False);
    }

    [Test]
    [Description("Somebody who gets in while sprinting stops, so the pilot does not lose stamina in the seat.")]
    public async Task SprintEndsInTheSeat()
    {
        var mech = ToServer(await SpawnTarget(Mech, PlayerCoords));
        // Nobody can sprint in the first seconds of the game.
        await RunSeconds(3f);
        await Server.WaitAssertion(() =>
        {
            var sprinter = SEntMan.GetComponent<SprinterComponent>(SPlayer);
            SEntMan.System<SharedSprintingSystem>().ToggleSprint(SPlayer, sprinter, true);
            Assert.That(sprinter.IsSprinting, Is.True);
            Assert.That(Vehicles.TryEnter(mech, SPlayer), Is.True);
            Assert.That(sprinter.IsSprinting, Is.False);
        });
    }

    private float Charge(EntityUid mech)
    {
        return Battery.GetCharge(mech).Charge;
    }
}
