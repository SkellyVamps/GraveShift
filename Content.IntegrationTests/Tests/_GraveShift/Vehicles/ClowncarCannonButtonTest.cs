// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.Goobstation.Shared.Vehicles.Clowncar;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Buckle;
using Content.Shared.Clumsy;
using Content.Shared.DragDrop;
using Content.Shared.Movement.Components;
using Content.Shared.Vehicle.Components;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Vehicles;

/// <summary>
/// The driver of a clown car has a button that folds its cannon out and in, only for show.
/// </summary>
[TestOf(typeof(SharedClowncarSystem))]
public sealed class ClowncarCannonButtonTest : InteractionTest
{
    private const string Car = "VehicleClowncarTrainee";
    private const string Button = "ActionClowncarFoldCannon";

    // The driver needs a free hand for the wheel.
    protected override string PlayerPrototype => "MobHuman";

    private SharedActionsSystem Actions => SEntMan.System<SharedActionsSystem>();
    private SharedBuckleSystem Buckle => SEntMan.System<SharedBuckleSystem>();
    private SharedContainerSystem Containers => SEntMan.System<SharedContainerSystem>();

    [Test]
    public async Task TheDriverFoldsTheCannon()
    {
        var car = await SpawnCar();
        await Server.WaitAssertion(() => Assert.That(GetButton(SPlayer), Is.Null, "Nobody has entered the car yet."));
        await Enter(car);

        await Server.WaitAssertion(() =>
        {
            var speed = SEntMan.GetComponent<MovementSpeedModifierComponent>(car).CurrentSprintSpeed;
            Assert.That(Press(), Is.True, "The driver cannot press the button.");
            Assert.That(IsUnfolded(car), Is.True);

            // Only for show.
            Assert.That(SEntMan.HasComponent<GunComponent>(car), Is.False);
            Assert.That(SEntMan.GetComponent<MovementSpeedModifierComponent>(car).CurrentSprintSpeed, Is.EqualTo(speed));
            Assert.That(SEntMan.GetComponent<VehicleComponent>(car).Operator, Is.EqualTo(SPlayer));

            Assert.That(Press(), Is.False, "It can be pressed again at once.");
            Assert.That(IsUnfolded(car), Is.True);
        });

        await Pair.RunSeconds(3.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Press(), Is.True, "The wait is too long.");
            Assert.That(IsUnfolded(car), Is.False);
        });
    }

    [Test]
    public async Task LeavingTakesTheButtonAndFoldsTheCannonIn()
    {
        var car = await SpawnCar();
        await Enter(car);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Press(), Is.True);
            Assert.That(Buckle.TryUnbuckle(SPlayer, SPlayer), Is.True);
        });
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(GetButton(SPlayer), Is.Null);
            Assert.That(IsUnfolded(car), Is.False);
        });

        // Getting back in does not skip the wait.
        await Enter(car);
        await Server.WaitAssertion(() => Assert.That(Press(), Is.False));
    }

    [Test]
    [Description("Without its key the car has no driver, even if somebody still sits in the seat.")]
    public async Task TakingTheKeyTakesTheButton()
    {
        var car = await SpawnCar();
        await Enter(car);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Press(), Is.True);
            var slot = KeySlot(car);
            Assert.That(Containers.Remove(slot.ContainedEntities[0], slot), Is.True);
        });
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(GetButton(SPlayer), Is.Null);
            Assert.That(IsUnfolded(car), Is.False);
        });
    }

    [Test]
    [Description("Somebody who sits in the seat drives only once the key is in.")]
    public async Task TheKeyGivesTheButton()
    {
        var car = await SpawnCar(withKey: false);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Buckle.TryBuckle(SPlayer, SPlayer, car), Is.True);
            Assert.That(GetButton(SPlayer), Is.Null);
        });

        await InsertKey(car);
        await Server.WaitAssertion(() => Assert.That(GetButton(SPlayer), Is.Not.Null));
    }

    [Test]
    [Description("Players get in by dragging themselves onto the car: clowns into the seat, everybody else into the back.")]
    public async Task ClownsDragThemselvesIntoTheSeat([Values] bool clown)
    {
        var car = await SpawnCar();
        await Server.WaitAssertion(() =>
        {
            if (!clown)
                SEntMan.RemoveComponent<ClumsyComponent>(SPlayer);

            var ev = new DragDropTargetEvent(SPlayer, SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(car, ref ev);
            Assert.That(ev.Handled, Is.True);
            Assert.That(SEntMan.GetComponent<VehicleComponent>(car).Operator, Is.EqualTo(clown ? SPlayer : (EntityUid?) null));
            Assert.That(GetButton(SPlayer), clown ? Is.Not.Null : Is.Null);
            Assert.That(Containers.GetContainer(car, "clowncar_container").Contains(SPlayer), Is.EqualTo(!clown));
        });
    }

    [Test]
    public async Task PassengersHaveNoButton()
    {
        var car = await SpawnCar();
        await Server.WaitAssertion(() =>
        {
            var trunk = Containers.GetContainer(car, "clowncar_container");
            Assert.That(Containers.Insert(SPlayer, trunk), Is.True);
        });
        await RunTicks(5);
        await Server.WaitAssertion(() => Assert.That(GetButton(SPlayer), Is.Null));
    }

    private async Task<EntityUid> SpawnCar(bool withKey = true)
    {
        await AddAtmosphere();
        await AddGravity();
        var car = ToServer(await Spawn(Car));

        // Only clowns can drive it.
        await Server.WaitPost(() => SEntMan.EnsureComponent<ClumsyComponent>(SPlayer));
        await RunTicks(5);
        if (withKey)
            await InsertKey(car);
        return car;
    }

    private async Task InsertKey(EntityUid car)
    {
        var key = ToServer(await Spawn("BikeHorn"));
        await Server.WaitAssertion(() => Assert.That(Containers.Insert(key, KeySlot(car)), Is.True));
        await RunTicks(5);
    }

    private BaseContainer KeySlot(EntityUid car)
    {
        return Containers.GetContainer(car, SEntMan.GetComponent<GenericKeyedVehicleComponent>(car).ContainerId);
    }

    private async Task Enter(EntityUid car)
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(Buckle.TryBuckle(SPlayer, SPlayer, car), Is.True);
            Assert.That(GetButton(SPlayer), Is.Not.Null, "The driver has no button.");
        });
        // Nobody can get out again at once.
        await RunTicks(20);
    }

    private Entity<ActionComponent>? GetButton(EntityUid user)
    {
        foreach (var action in Actions.GetActions(user))
        {
            if (SEntMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID == Button)
                return action;
        }

        return null;
    }

    /// <summary>
    /// Does what a click on the button asks of the server.
    /// </summary>
    private bool Press()
    {
        var button = GetButton(SPlayer);
        Assert.That(button, Is.Not.Null);
        return Actions.TryPerformAction(SPlayer, new RequestPerformActionEvent(SEntMan.GetNetEntity(button!.Value.Owner)));
    }

    private bool IsUnfolded(EntityUid car)
    {
        return SEntMan.System<SharedAppearanceSystem>().TryGetData<bool>(car, ClowncarVisuals.FireModeEnabled, out var unfolded) && unfolded;
    }
}
