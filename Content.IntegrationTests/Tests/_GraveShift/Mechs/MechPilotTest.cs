// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Zombies;
using Content.Shared._vg.TileMovement;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Atmos;
using Content.Shared.Buckle;
using Content.Shared.Cuffs;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Emag.Systems;
using Content.Shared.Emp;
using Content.Shared.Guardian.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mech;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.NPC.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Tools.Components;
using Content.Shared.Vehicle.Components;
using Content.Shared.Vehicle.Systems;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Zombies;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._GraveShift.Mechs;

/// <summary>
/// Getting into a mech and out of it, and what a mech does with emags, pulses, guns and air. Needs no client.
/// </summary>
[TestOf(typeof(MechSystem))]
public sealed class MechPilotTest : GameTest
{
    private const string Human = "MobHuman";
    private const string Mech = "MechRipleyBattery";
    private const float Full = 1080f;

    public override PoolSettings PoolSettings => PsDisconnected;

    [SidedDependency(Side.Server)] private readonly ActionBlockerSystem _blocker = null!;
    [SidedDependency(Side.Server)] private readonly SharedActionsSystem _actions = null!;
    [SidedDependency(Side.Server)] private readonly AtmosphereSystem _atmos = null!;
    [SidedDependency(Side.Server)] private readonly SharedBatterySystem _battery = null!;
    [SidedDependency(Side.Server)] private readonly SharedBuckleSystem _buckle = null!;
    [SidedDependency(Side.Server)] private readonly PowerCellSystem _cells = null!;
    [SidedDependency(Side.Server)] private readonly SharedContainerSystem _containers = null!;
    [SidedDependency(Side.Server)] private readonly SharedCuffableSystem _cuffs = null!;
    [SidedDependency(Side.Server)] private readonly DamageableSystem _damageable = null!;
    [SidedDependency(Side.Server)] private readonly EmagSystem _emag = null!;
    [SidedDependency(Side.Server)] private readonly SharedEmpSystem _emp = null!;
    [SidedDependency(Side.Server)] private readonly SharedGunSystem _guns = null!;
    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = null!;
    [SidedDependency(Side.Server)] private readonly MechSystem _mechs = null!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = null!;
    [SidedDependency(Side.Server)] private readonly VehicleSystem _vehicle = null!;
    [SidedDependency(Side.Server)] private readonly SharedVerbSystem _verbs = null!;
    [SidedDependency(Side.Server)] private readonly ZombieSystem _zombies = null!;

    public enum WayOut
    {
        Eject,
        PulledOutByOthers,
        Teleported,
        MechBreaks,
        MechDestroyed,
        BecomesZombie,
        PilotDeleted,
    }

    [Test]
    [Description("People climb in through the menu. However they leave, nothing of the mech stays with them and the next person can use it.")]
    public async Task NothingStaysBehind([Values] WayOut way)
    {
        var map = await Pair.CreateTestMap();
        EntityUid mech = default, pilot = default, other = default, stuck = default;
        await Server.WaitAssertion(() =>
        {
            mech = SSpawnAtPosition(Mech, map.GridCoords);
            pilot = SSpawnAtPosition(Human, map.GridCoords);
            other = SSpawnAtPosition(Human, map.GridCoords);
            SEntMan.EnsureComponent<TileMovementComponent>(pilot);

            for (var i = 0; i < 2; i++)
            {
                Assert.That(_hands.TryPickupAnyHand(pilot, SSpawnAtPosition("Crowbar", map.GridCoords), checkActionBlocker: false), Is.True);
            }

            UseMenu(pilot, mech, "container-vehicle-verb-enter");
        });
        await RunSeconds(3.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<VehicleComponent>(mech).Operator, Is.EqualTo(pilot), "Did not get in.");
            Assert.That(CountBlockedHands(pilot), Is.EqualTo(2), "Hands on the controls.");
            Assert.That(_blocker.CanMove(pilot), Is.True);
            Assert.That(SComp<RelayInputMoverComponent>(pilot).RelayEntity, Is.EqualTo(mech));
            Assert.That(MechActions(pilot), Is.EquivalentTo(new[]
            {
                "ActionMechCycleEquipment", "ActionMechOpenUI", "ActionMechEject", "ActionToggleLight",
            }));
            Assert.That(SEntMan.HasComponent<TileMovementComponent>(mech), Is.True, "The mech moves differently than its pilot.");
            Assert.That(SComp<NpcFactionMemberComponent>(mech).Factions, Is.EquivalentTo(SComp<NpcFactionMemberComponent>(pilot).Factions));

            switch (way)
            {
                case WayOut.Eject:
                    var eject = _actions.GetActions(pilot).Single(action => Id(action) == "ActionMechEject");
                    Assert.That(_actions.TryPerformAction(pilot, new RequestPerformActionEvent(SEntMan.GetNetEntity(eject.Owner))), Is.True);
                    break;
                case WayOut.PulledOutByOthers:
                    UseMenu(other, mech, "container-vehicle-verb-remove-operator");
                    break;
                case WayOut.Teleported:
                    _transform.SetCoordinates(pilot, map.GridCoords.Offset(new Vector2(0.5f, 0f)));
                    break;
                case WayOut.MechBreaks:
                    Hit(mech, 250);
                    break;
                case WayOut.MechDestroyed:
                    Hit(mech, 1000);
                    break;
                case WayOut.BecomesZombie:
                    _zombies.ZombifyEntity(pilot);
                    break;
                case WayOut.PilotDeleted:
                    SEntMan.DeleteEntity(pilot);
                    break;
            }
        });
        await RunSeconds(way == WayOut.PulledOutByOthers ? 3.5f : 0.2f);

        await Server.WaitAssertion(() =>
        {
            // A zombie is a new body. The old one waits elsewhere for a cure.
            var bodies = new List<EntityUid> { pilot };
            if (way == WayOut.PilotDeleted)
                bodies.Clear();
            if (way == WayOut.BecomesZombie)
                bodies.Add(Zombie());

            using (Assert.EnterMultipleScope())
            {
                foreach (var body in bodies)
                {
                    Assert.That(SComp<TransformComponent>(body).ParentUid, Is.Not.EqualTo(mech), "Still inside.");
                    Assert.That(SEntMan.HasComponent<VehicleOperatorComponent>(body), Is.False);
                    Assert.That(SEntMan.HasComponent<RelayInputMoverComponent>(body), Is.False, "Still steers the mech.");
                    Assert.That(SEntMan.HasComponent<InteractionRelayComponent>(body), Is.False, "Still reaches out of the mech.");
                    Assert.That(CountBlockedHands(body), Is.Zero, "The hands are still on the controls.");
                    Assert.That(MechActions(body), Is.Empty);
                    Assert.That(SComp<EyeComponent>(body).Target, Is.Null, "The camera still follows the mech.");
                    if (body == bodies[^1])
                        Assert.That(_blocker.CanMove(body), Is.True, "Cannot walk.");
                }

                Assert.That(SEntMan.EntityQuery<VirtualItemComponent>().Any(item => item.BlockingEntity == mech), Is.False);

                if (way == WayOut.MechDestroyed)
                {
                    Assert.That(SEntMan.EntityExists(mech), Is.False);
                    return;
                }

                Assert.That(SComp<VehicleComponent>(mech).Operator, Is.Null);
                Assert.That(SEntMan.HasComponent<MovementRelayTargetComponent>(mech), Is.False);
                Assert.That(SEntMan.HasComponent<TileMovementComponent>(mech), Is.False);
                Assert.That(SComp<NpcFactionMemberComponent>(mech).Factions, Is.Empty);
            }

            // Whoever has something stuck to a hand can still pilot, with the other hand.
            if (way == WayOut.MechBreaks)
                _damageable.ClearAllDamage(mech);
            stuck = SSpawnAtPosition("Crowbar", map.GridCoords);
            Assert.That(_hands.TryPickupAnyHand(other, stuck, checkActionBlocker: false), Is.True);
            SEntMan.EnsureComponent<UnremoveableComponent>(stuck);
            Assert.That(_vehicle.TryEnter(mech, other), Is.True, "Nobody else can use it.");
            Assert.That(CountBlockedHands(other), Is.EqualTo(1));
            Assert.That(_hands.IsHolding(other, stuck), Is.True);
            Assert.That(_vehicle.TryExit(mech), Is.True);
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() => Assert.That(CountBlockedHands(other), Is.Zero));
    }

    [Test]
    [Description("The hit that breaks a mech does not hurt its pilot. Everything falls out, and a repair makes the mech usable again.")]
    public async Task Breaking()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mech = default, pilot = default, other = default, cell = default, clamp = default;
        await Server.WaitAssertion(() =>
        {
            mech = SSpawnAtPosition(Mech, map.GridCoords);
            pilot = SSpawnAtPosition(Human, map.GridCoords);
            other = SSpawnAtPosition(Human, map.GridCoords);
            clamp = SSpawnAtPosition("MechEquipmentGrabber", map.GridCoords);
            cell = Cell(mech);
            Assert.That(_mechs.TryInsertEquipment(mech, clamp), Is.True);
            Assert.That(_vehicle.TryEnter(mech, pilot), Is.True);

            Hit(mech, 40);
            var hurt = _damageable.GetTotalDamage(pilot);
            Assert.That(hurt.Float(), Is.EqualTo(30f), "The pilot takes three quarters in a Ripley.");
            Hit(mech, 210);
            Assert.That(_damageable.GetTotalDamage(pilot), Is.EqualTo(hurt));
        });
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<MechComponent>(mech).State, Is.EqualTo(MechState.Broken));
            foreach (var part in new[] { pilot, cell, clamp })
            {
                Assert.That(_containers.IsEntityInContainer(part), Is.False, $"{Id(part)} is stuck in the wreck.");
            }

            Assert.That(MenuItem(other, mech, "container-vehicle-verb-enter"), Is.Null, "A wreck can be entered.");

            _damageable.TryChangeDamage(mech, new DamageSpecifier { DamageDict = { ["Blunt"] = -1 } }, ignoreResistances: true);
            Assert.That(SComp<MechComponent>(mech).State, Is.EqualTo(MechState.Normal));
            Assert.That(MenuItem(other, mech, "container-vehicle-verb-enter"), Is.Not.Null);
            Assert.That(_mechs.InsertBattery(mech, cell), Is.True);
            Assert.That(_blocker.CanMove(mech), Is.True);
        });
    }

    [Test]
    [Description("Zombies cannot get in, and neither can a person in a mech for hamsters.")]
    public async Task WhoCannotPilot()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var mech = SSpawnAtPosition(Mech, map.GridCoords);
            _zombies.ZombifyEntity(SSpawnAtPosition(Human, map.GridCoords));
            var zombie = Zombie();
            Assert.That(_blocker.CanMove(zombie), Is.True);
            Assert.That(_vehicle.TryEnter(mech, zombie), Is.False);

            var human = SSpawnAtPosition(Human, map.GridCoords);
            Assert.That(_vehicle.TryEnter(SSpawnAtPosition("MechHamtrBattery", map.GridCoords), human), Is.False);
            Assert.That(_vehicle.TryEnter(mech, human), Is.True);
        });
    }

    [Test]
    [Description("Handcuffs stop every pilot, also one who needs no hands, until they are off.")]
    public async Task Handcuffs([Values] bool monkey)
    {
        var map = await Pair.CreateTestMap();
        EntityUid mech = default, pilot = default, cuffs = default;
        await Server.WaitAssertion(() =>
        {
            mech = SSpawnAtPosition(monkey ? "MechVimBattery" : Mech, map.GridCoords);
            pilot = SSpawnAtPosition(monkey ? "MobMonkey" : Human, map.GridCoords);
            var guard = SSpawnAtPosition(Human, map.GridCoords);
            cuffs = SSpawnAtPosition("Handcuffs", map.GridCoords);

            Assert.That(_vehicle.TryEnter(mech, pilot), Is.True);
            Assert.That(_blocker.CanMove(pilot), Is.True);
            Assert.That(_cuffs.TryAddNewCuffs(pilot, guard, cuffs), Is.True);
        });
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<VehicleComponent>(mech).Operator, Is.EqualTo(pilot));
            Assert.That(_blocker.CanMove(pilot), Is.False, "Can drive in handcuffs.");
            _cuffs.Uncuff(pilot, null, cuffs);
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() => Assert.That(_blocker.CanMove(pilot), Is.True, "Cannot drive without handcuffs."));
    }

    [Test]
    [Description("A pulse drains the battery of a mech once, and an empty mech stands still but lets its pilot out.")]
    public async Task Pulse()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var mech = SSpawnAtPosition(Mech, map.GridCoords);
            var pilot = SSpawnAtPosition(Human, map.GridCoords);
            Assert.That(_vehicle.TryEnter(mech, pilot), Is.True);

            _emp.EmpPulse(map.GridCoords, 1f, 100f, TimeSpan.FromSeconds(5));
            Assert.That(_battery.GetCharge(mech).Charge, Is.EqualTo(Full - 100f));
            Assert.That(_blocker.CanMove(mech), Is.True);

            _emp.EmpPulse(map.GridCoords, 1f, Full, TimeSpan.FromSeconds(5));
            Assert.That(_battery.GetCharge(mech).Charge, Is.Zero);
            Assert.That(_blocker.CanMove(mech), Is.False);
            Assert.That(_vehicle.TryExit(mech), Is.True);
        });
    }

    [Test]
    [Description("A mech takes only equipment made for its kind, until somebody uses an emag on it.")]
    public async Task Emag()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var mech = SSpawnAtPosition(Mech, map.GridCoords);
            var user = SSpawnAtPosition(Human, map.GridCoords);
            var gun = SSpawnAtPosition("WeaponMechCombatPulseRifle", map.GridCoords);
            Assert.That(_mechs.TryInsertEquipment(mech, gun), Is.False, "A working mech takes a combat gun.");
            Assert.That(_mechs.TryInsertEquipment(mech, SSpawnAtPosition("MechEquipmentGrabber", map.GridCoords)), Is.True);

            Assert.That(_emag.TryEmagEffect(SSpawnAtPosition("EmagUnlimited", map.GridCoords), user, mech), Is.True);
            Assert.That(_mechs.TryInsertEquipment(mech, gun), Is.True);
        });
    }

    [Test]
    [Description("A mech gun fires only from a mech. It fills up from the mech's battery when it is nearly empty.")]
    public async Task Guns()
    {
        var map = await Pair.CreateTestMap();
        EntityUid mech = default, user = default, gun = default;
        await Server.WaitAssertion(() =>
        {
            mech = SSpawnAtPosition("MechGygaxBattery", map.GridCoords);
            user = SSpawnAtPosition(Human, map.GridCoords);
            gun = SSpawnAtPosition("WeaponMechCombatPulseRifle", map.GridCoords);
            Assert.That(Shoot(user), Is.False, "Fires outside a mech.");
            Assert.That(_battery.GetCharge(gun).Charge, Is.EqualTo(100f));

            Assert.That(_mechs.TryInsertEquipment(mech, gun), Is.True);
            Assert.That(_vehicle.TryEnter(mech, user), Is.True);
            Assert.That(Shoot(mech), Is.True);
            Assert.That(_battery.GetCharge(gun).Charge, Is.EqualTo(60f));
            Assert.That(_battery.GetCharge(Cell(mech)).Charge, Is.EqualTo(Full), "It still had enough for a shot.");
            _battery.SetCharge(gun, 10f);
        });
        await RunSeconds(1f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Shoot(mech), Is.True);
            Assert.That(_battery.GetCharge(gun).Charge, Is.EqualTo(60f));
            Assert.That(_battery.GetCharge(Cell(mech)).Charge, Is.EqualTo(Full - 90f));

            _battery.SetCharge(gun, 0f);
            _battery.SetCharge(Cell(mech), 50f);
        });
        await RunSeconds(1f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Shoot(mech), Is.False, "Fires without power.");
            Assert.That(_battery.GetCharge(Cell(mech)).Charge, Is.EqualTo(50f));
        });
        return;

        bool Shoot(EntityUid shooter)
        {
            return _guns.AttemptShoot(shooter, (gun, SComp<GunComponent>(gun)), map.GridCoords.Offset(new Vector2(3f, 0f)));
        }
    }

    [Test]
    [Description("The pilot of a sealed mech breathes its own air, and the pilot of an open one the air outside.")]
    public async Task Air([Values(Mech, "MechGygaxBattery")] string prototype)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var mech = SSpawnAtPosition(prototype, map.GridCoords);
            var pilot = SSpawnAtPosition(Human, map.GridCoords);
            Assert.That(_vehicle.TryEnter(mech, pilot), Is.True);

            var inside = SEntMan.System<ContainerAirSystem>().TryGetAir(mech, out var air) ? air : null;
            Assert.That(inside, Is.Not.Null);
            Assert.That(ReferenceEquals(_atmos.GetContainingMixture(pilot), inside), Is.EqualTo(prototype != Mech), "around the pilot");
            Assert.That(ReferenceEquals(InhaledAir(pilot), inside), Is.EqualTo(prototype != Mech), "breathed in");
        });
    }

    [Test]
    [Description("A guardian cannot attack the mech that its host pilots. Others can.")]
    public async Task GuardianSparesItsHost()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var mech = SSpawnAtPosition(Mech, map.GridCoords);
            var host = SSpawnAtPosition(Human, map.GridCoords);
            var guardian = SSpawnAtPosition("MobHoloparasiteGuardian", map.GridCoords);
            var stranger = SSpawnAtPosition(Human, map.GridCoords);
            SEntMan.EnsureComponent<GuardianHostComponent>(host).HostedGuardian = guardian;
            Assert.That(_blocker.CanAttack(guardian, mech), Is.True);
            Assert.That(_vehicle.TryEnter(mech, host), Is.True);
            Assert.That(_blocker.CanAttack(guardian, mech), Is.False);
            Assert.That(_blocker.CanAttack(stranger, mech), Is.True);
        });
    }

    [Test]
    [Description("A monkey in a Vim drops what it holds and has both hands on the controls, like the pilots of large mechs.")]
    public async Task MonkeyHands()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var mech = SSpawnAtPosition("MechVimBattery", map.GridCoords);
            var monkey = SSpawnAtPosition("MobMonkey", map.GridCoords);
            var item = SSpawnAtPosition("Crowbar", map.GridCoords);
            Assert.That(_hands.TryPickupAnyHand(monkey, item, checkActionBlocker: false), Is.True);

            Assert.That(_vehicle.TryEnter(mech, monkey), Is.True);
            Assert.That(CountBlockedHands(monkey), Is.EqualTo(2));
            Assert.That(_containers.IsEntityInContainer(item), Is.False, "Still holds the item.");
        });
    }

    [Test]
    [Description("An IPC can drink from a loose power cell, but not from the one inside a mech.")]
    public async Task NoDrinkingFromMechs()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            const string drink = "battery-drinker-verb-drink";
            var ipc = SSpawnAtPosition("MobIPC", map.GridCoords);
            var mech = SSpawnAtPosition(Mech, map.GridCoords);
            Assert.That(MenuItem(ipc, SSpawnAtPosition("PowerCellHigh", map.GridCoords), drink), Is.Not.Null);
            Assert.That(MenuItem(ipc, mech, drink), Is.Null, "From outside.");
            Assert.That(_vehicle.TryEnter(mech, ipc), Is.True);
            Assert.That(MenuItem(ipc, mech, drink), Is.Null, "From inside.");
        });
    }

    [Test]
    [Description("Pilots cannot use tools on their own mech. Riders of other vehicles can still repair theirs.")]
    public async Task ToolsOnOwnVehicle()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var mech = SSpawnAtPosition(Mech, map.GridCoords);
            var chair = SSpawnAtPosition("VehicleWheelchair", map.GridCoords);
            var pilot = SSpawnAtPosition(Human, map.GridCoords);
            var rider = SSpawnAtPosition(Human, map.GridCoords);

            Assert.That(_vehicle.TryEnter(mech, pilot), Is.True);
            Assert.That(_buckle.TryBuckle(rider, rider, chair), Is.True);
            Assert.That(SComp<VehicleComponent>(chair).Operator, Is.EqualTo(rider));
            Assert.That(Stopped(pilot, mech), Is.True);
            Assert.That(Stopped(rider, chair), Is.False);
        });
        return;

        bool Stopped(EntityUid user, EntityUid target)
        {
            var ev = new ToolUserAttemptUseEvent(target);
            SEntMan.EventBus.RaiseLocalEvent(user, ref ev);
            return ev.Cancelled;
        }
    }

    private GasMixture? InhaledAir(EntityUid user)
    {
        var ev = new InhaleLocationEvent(null, SComp<RespiratorComponent>(user));
        SEntMan.EventBus.RaiseLocalEvent(user, ref ev);
        return ev.Gas ?? _atmos.GetContainingMixture(user);
    }

    private EntityUid Zombie()
    {
        var query = SEntMan.EntityQueryEnumerator<ZombieComponent>();
        Assert.That(query.MoveNext(out var zombie, out _), Is.True, "Nobody became a zombie.");
        return zombie;
    }

    private EntityUid Cell(EntityUid mech)
    {
        Assert.That(_cells.TryGetBatteryFromSlot(mech, out var cell), Is.True);
        return cell!.Value;
    }

    private void Hit(EntityUid uid, int amount)
    {
        _damageable.TryChangeDamage(uid, new DamageSpecifier { DamageDict = { ["Blunt"] = amount } }, ignoreResistances: true);
    }

    private Verb? MenuItem(EntityUid user, EntityUid target, string text)
    {
        return _verbs.GetLocalVerbs(target, user, typeof(AlternativeVerb)).SingleOrDefault(verb => verb.Text == Loc.GetString(text));
    }

    private void UseMenu(EntityUid user, EntityUid target, string text)
    {
        var verb = MenuItem(user, target, text);
        Assert.That(verb, Is.Not.Null, $"{text} is not in the menu.");
        _verbs.ExecuteVerb(verb!, user, target);
    }

    private string[] MechActions(EntityUid user)
    {
        return _actions.GetActions(user).Select(action => Id(action)).Where(id => id.StartsWith("ActionMech") || id == "ActionToggleLight").ToArray();
    }

    private string Id(EntityUid uid)
    {
        return SComp<MetaDataComponent>(uid).EntityPrototype!.ID;
    }

    private int CountBlockedHands(EntityUid user)
    {
        return _hands.EnumerateHeld(user).Count(SEntMan.HasComponent<VirtualItemComponent>);
    }
}
