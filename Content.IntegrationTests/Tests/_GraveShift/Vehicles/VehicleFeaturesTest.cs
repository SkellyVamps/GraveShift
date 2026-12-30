// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Numerics;
using Content.Goobstation.Shared.OfficeChair;
using Content.Goobstation.Shared.Vehicles;
using Content.IntegrationTests.Tests.Movement;
using Content.Server.Fluids.EntitySystems;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Actions;
using Content.Shared.Buckle;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Fluids.Components;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Movement.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Vehicle.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Vehicles;

/// <summary>
/// What single vehicles can do besides driving: the forklift's forks, kicks and sprays on an office chair, and the cardboard box.
/// </summary>
public sealed class VehicleFeaturesTest : MovementTest
{
    private SharedActionsSystem Actions => SEntMan.System<SharedActionsSystem>();
    private SharedContainerSystem Containers => SEntMan.System<SharedContainerSystem>();

    [Test]
    public async Task ForkliftLiftsShowsAndDropsCrates()
    {
        var forklift = await SpawnAndGetOn("VehicleForklift", 1);
        var crate = await SpawnEntity("CrateGenericSteel", At(2));
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            var comp = SEntMan.GetComponent<ForkliftComponent>(forklift);
            var lift = SEntMan.GetNetEntity(comp.LiftAction!.Value);
            Assert.That(Actions.TryPerformAction(SPlayer, new RequestPerformActionEvent(lift, SEntMan.GetNetEntity(crate))), Is.True);
            Assert.That(Containers.GetContainer(forklift, "crate_storage").Contains(crate), Is.True, "The crate was not lifted.");
            Assert.That(ShownCrates(), Is.EqualTo(ForkliftCrateState.OneCrate));

            var unlift = SEntMan.GetNetEntity(comp.UnliftAction!.Value);
            Assert.That(Actions.TryPerformAction(SPlayer, new RequestPerformActionEvent(unlift)), Is.True);
            Assert.That(Containers.IsEntityInContainer(crate), Is.False, "The crate was not put down.");
            Assert.That(ShownCrates(), Is.EqualTo(ForkliftCrateState.Empty));
        });
        return;

        ForkliftCrateState ShownCrates()
        {
            var overlay = SEntMan.GetComponent<VehicleExtrasComponent>(forklift).ActiveOverlay;
            Assert.That(overlay, Is.Not.Null);
            Assert.That(SEntMan.System<SharedAppearanceSystem>()
                .TryGetData<ForkliftCrateState>(overlay!.Value, ForkliftVisuals.CrateState, out var state), Is.True);
            return state;
        }
    }

    [Test]
    public async Task OfficeChairKicksOffWalls()
    {
        // Right next to the wall on the right.
        var chair = await SpawnAndGetOn("ChairOfficeLight", 2);
        await Server.WaitAssertion(() =>
        {
            var kick = SEntMan.GetNetEntity(SEntMan.GetComponent<VehicleWallPushComponent>(chair).KickAction!.Value);
            var wall = SEntMan.GetNetCoordinates(At(3));
            Assert.That(Actions.TryPerformAction(SPlayer, new RequestPerformActionEvent(kick, wall)), Is.True);
        });
        await RunTicks(15);
        await AssertRolledLeft(chair, 2);
    }

    [Test]
    public async Task ExtinguisherPushesOfficeChair()
    {
        var chair = await SpawnAndGetOn("ChairOfficeLight", 1);
        await Server.WaitAssertion(() =>
        {
            var extinguisher = SSpawnAtPosition("FireExtinguisher", At(1));
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, extinguisher), Is.True);
            Assert.That(SEntMan.System<ItemToggleSystem>().TryActivate(extinguisher), Is.True);
            SEntMan.System<SpraySystem>().Spray(
                (extinguisher, SEntMan.GetComponent<SprayComponent>(extinguisher)),
                Transform.ToMapCoordinates(At(3)),
                SPlayer);
        });
        await RunTicks(30);
        await AssertRolledLeft(chair, 1);
    }

    [Test]
    [Description("Whoever is in the box moves it, takes its damage and opens doors with their own access. Items do not steer it.")]
    public async Task CardboardBox()
    {
        var storage = SEntMan.System<SharedEntityStorageSystem>();
        var access = SEntMan.System<AccessReaderSystem>();
        var box = await SpawnEntity("BigBox", At(1));
        var door = await SpawnEntity("AirlockCommandLocked", At(2));

        await Server.WaitAssertion(() =>
        {
            SEntMan.EnsureComponent<AccessComponent>(SPlayer);
            SEntMan.System<SharedAccessSystem>().TrySetTags(SPlayer, new ProtoId<AccessLevelPrototype>[] { "Command" });

            Assert.That(storage.Insert(SSpawnAtPosition("Crowbar", At(1)), box), Is.True);
            Assert.That(SEntMan.GetComponent<VehicleComponent>(box).Operator, Is.Null, "An item steers the box.");
            Assert.That(access.IsAllowed(box, door), Is.False);

            Assert.That(storage.Insert(SPlayer, box), Is.True);
            Assert.That(SEntMan.GetComponent<VehicleComponent>(box).Operator, Is.EqualTo(SPlayer));
            Assert.That(access.IsAllowed(box, door), Is.True, "The box does not have the access of the person inside.");

            var damageable = SEntMan.System<DamageableSystem>();
            var before = damageable.GetTotalDamage(SPlayer);
            damageable.TryChangeDamage(box, new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } }, ignoreResistances: true);
            Assert.That(damageable.GetTotalDamage(SPlayer), Is.GreaterThan(before), "The box protects the person inside.");
        });
        await RunTicks(5);

        await Move(DirectionFlag.West, 0.5f);
        await AssertRolledLeft(box, 1);

        await Server.WaitPost(() => storage.OpenStorage(box));
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<VehicleComponent>(box).Operator, Is.Null);
            Assert.That(SEntMan.HasComponent<RelayInputMoverComponent>(SPlayer), Is.False);
        });
    }

    /// <summary>
    /// A place on the row of tiles, counted from where the player starts.
    /// </summary>
    private EntityCoordinates At(int tile) => SEntMan.GetCoordinates(PlayerCoords).Offset(new Vector2(tile, 0));

    private async Task<EntityUid> SpawnAndGetOn(string prototype, int tile)
    {
        var vehicle = await SpawnEntity(prototype, At(tile));
        await Server.WaitAssertion(() =>
        {
            Transform.SetCoordinates(SPlayer, At(tile));
            Assert.That(SEntMan.System<SharedBuckleSystem>().TryBuckle(SPlayer, SPlayer, vehicle), Is.True);
        });
        await RunTicks(5);
        return vehicle;
    }

    private Task AssertRolledLeft(EntityUid vehicle, int from)
    {
        return Server.WaitAssertion(() =>
            Assert.That(Position(vehicle).X, Is.LessThan(At(from).X - 0.1f), "It did not move."));
    }
}
