// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Skills;
using Content.Goobstation.Shared._GraveShift.Skills;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Doors;
using Content.Server.Power;
using Content.Server.Speech;
using Content.Server.Wires;
using Content.Shared.Access.Systems;
using Content.Shared.Antag;
using Content.Shared.Antag.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.Electrocution;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Explosion.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Tag;
using Content.Shared.Wires;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Skills;

/// <summary>
/// What goes wrong when someone Unfamiliar with Wirecraft cuts or pulses a wire. Every hack goes through the message the
/// wires window sends.
/// </summary>
[TestOf(typeof(CrewSkillsSystem))]
public sealed class CrewSkillMishapTest : CrewSkillGameTest
{
    // An airlock without power on the test station, and a machine without bolts that an emag works on.
    private const string Door = "AirlockGlass";
    private const string Machine = "VendingMachineAtmosDrobe";
    private const string LockedDoor = "AirlockSecurityGlassLocked";
    private const string Wall = "WallPlastitaniumIndestructible";

    private const string Wirecutter = "Wirecutter";
    private const string Multitool = "Multitool";

    // One roll in each part of the chances: 1% emag, 10% explosion, 60% bolts, 29% nothing.
    private const float RollEmag = 0.005f;
    private const float RollBlast = 0.05f;
    private const float RollBolt = 0.5f;
    private const float RollNothing = 0.9f;

    private static readonly ProtoId<TagPrototype> EmagImmune = "EmagImmune";

    [SidedDependency(Side.Server)] private SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private DamageableSystem _damageable = default!;
    [SidedDependency(Side.Server)] private SharedPowerReceiverSystem _power = default!;
    [SidedDependency(Side.Server)] private SharedMapSystem _maps = default!;
    [SidedDependency(Side.Server)] private TagSystem _tags = default!;
    [SidedDependency(Side.Server)] private AccessReaderSystem _access = default!;
    [SidedDependency(Side.Server)] private SharedExplosionSystem _explosions = default!;
    [SidedDependency(Side.Server)] private ITileDefinitionManager _tileDefs = default!;

    private ICommonSession _session;
    private EntityUid _mind;
    private EntityUid _user;
    private int _rolls;

    public override async Task DoTeardown()
    {
        // The server is used again by other tests.
        await Server.WaitPost(() => Skills.MishapRollForTest = null);
        await base.DoTeardown();
    }

    /// <summary>
    /// Someone Unfamiliar with wires, in a round where penalties apply.
    /// </summary>
    private async Task MakeHacker()
    {
        await IgnoreSmallCrew();
        await OverrideCVar(Side.Server, CrewSkillCVars.NeedSpecialist, false);
        (_session, _mind) = await Join("Visitor");
        await Look(true);
        await Server.WaitAssertion(() =>
        {
            // The species of a test player is random. A human gives the same result every time.
            _user = SSpawnAtPosition("MobHuman", SEntMan.GetComponent<TransformComponent>(Body(_mind)).Coordinates);
            Minds.TransferTo(_mind, _user);
            Skills.AdminSetLevel(_mind, Wirecraft, CrewSkillLevel.Unfamiliar, "test");
            Assert.That(Skills.HasPenalty(_user, Wirecraft), Is.True, "The penalty does not apply.");
        });
    }

    /// <summary>
    /// Fixes the roll of every cut from now on, and counts the rolls. Must run on the server thread.
    /// </summary>
    private void Roll(float roll)
    {
        _rolls = 0;
        Skills.MishapRollForTest = () =>
        {
            _rolls++;
            return roll;
        };
    }

    private EntityUid SpawnHere(string prototype)
    {
        return SSpawnAtPosition(prototype, SEntMan.GetComponent<TransformComponent>(_user).Coordinates);
    }

    /// <summary>
    /// A closed airlock with power on the next tile: one on top of the person would open for them at once.
    /// </summary>
    private async Task<EntityUid> SpawnPoweredDoor()
    {
        var door = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            var here = SEntMan.GetComponent<TransformComponent>(_user).Coordinates;
            door = SSpawnAtPosition(Door, here.Offset(new Vector2(1f, 0f)));
            _power.SetNeedsPower(door, false);
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<AirlockComponent>(door).Powered, Is.True, "The door has no power, so this proves nothing.");
            Assert.That(SEntMan.GetComponent<DoorComponent>(door).State, Is.EqualTo(DoorState.Closed));
        });
        return door;
    }

    /// <summary>
    /// Does something to a wire at once. Without a choice it is a wire that itself does nothing that matters here: the bolt
    /// lights of a door, the voice of a machine. Must run on the server thread.
    /// </summary>
    private Wire Hack(EntityUid target, WiresAction action, Func<Wire, bool> choice = null)
    {
        foreach (var held in _hands.EnumerateHeld(_user).ToList())
        {
            SDeleteNow(held);
        }

        var tool = SpawnHere(action == WiresAction.Pulse ? Multitool : Wirecutter);
        Assert.That(_hands.TryForcePickupAnyHand(_user, tool, false), Is.True);
        _hands.TrySelect(_user, tool);

        choice ??= wire => wire.Action is DoorBoltLightWireAction or SpeechWireAction;
        var wire = SEntMan.GetComponent<WiresComponent>(target).WiresList.First(choice);
        SEntMan.EventBus.RaiseLocalEvent(target, new WiresActionMessage(wire.Id, action) { Actor = _user });
        return wire;
    }

    private bool Bolted(EntityUid door)
    {
        return SEntMan.GetComponent<DoorBoltComponent>(door).BoltsDown;
    }

    private float Damage()
    {
        return _damageable.GetTotalDamage(_user).Float();
    }

    private bool Shocked()
    {
        return SEntMan.HasComponent<ElectrocutedComponent>(_user);
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("One roll for each cut: 1% emag, 10% explosion, 60% bolts and 29% nothing.")]
    public void Chances()
    {
        var counts = Enumerable.Range(0, 1000)
            .Select(i => CrewSkillsSystem.RollCut((i + 0.5f) / 1000f, 0.6f, 0.1f, 0.01f))
            .CountBy(mishap => mishap)
            .ToDictionary(pair => pair.Key, pair => pair.Value);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(counts[WireMishap.Emag], Is.EqualTo(10));
            Assert.That(counts[WireMishap.Blast], Is.EqualTo(100));
            Assert.That(counts[WireMishap.Bolt], Is.EqualTo(600));
            Assert.That(counts[WireMishap.None], Is.EqualTo(290));
            Assert.That(CrewSkillsSystem.RollCut(0f, 0f, 0f, 0f), Is.EqualTo(WireMishap.None), "A mishap without any chance.");
        }
    }

    [Test]
    [Description("Cutting is instant and may bolt the door, which the player is told about. The rest of the time nothing happens. Mending is always safe.")]
    public async Task CutBolts()
    {
        await MakeHacker();
        await Server.WaitAssertion(() =>
        {
            var record = SEntMan.GetComponent<CrewSkillRecordComponent>(_mind);
            var door = SpawnHere(Door);

            Roll(RollNothing);
            var wire = Hack(door, WiresAction.Cut);
            Assert.That(wire.IsCut, Is.True, "Hacking is not instant any more.");
            Assert.That(SEntMan.GetComponent<DoAfterComponent>(_user).DoAfters, Is.Empty);
            Assert.That(_rolls, Is.EqualTo(1));
            Assert.That(Bolted(door), Is.False);
            Assert.That(record.NextNotice, Is.Empty, "Told about a mishap that did not happen.");

            Roll(RollBolt);
            Hack(door, WiresAction.Mend);
            Assert.That(wire.IsCut, Is.False);
            Assert.That(_rolls, Is.Zero, "Mending rolls for a mishap.");
            Assert.That(Bolted(door), Is.False);

            Hack(door, WiresAction.Cut);
            Assert.That(_rolls, Is.EqualTo(1));
            Assert.That(Bolted(door), Is.True);
            Assert.That(record.NextNotice.Keys.Select(skill => skill.Id), Is.EquivalentTo(new[] { Wirecraft }));

            // A bolted door stays bolted.
            Hack(door, WiresAction.Mend);
            Hack(door, WiresAction.Cut);
            Assert.That(Bolted(door), Is.True);
            Assert.That(Shocked(), Is.False, "A door with bolts gives a shock.");
        });
    }

    [Test]
    [Description("Pulsing always bolts the door, also one without power, and also when the pulse itself raises the bolts.")]
    public async Task PulseBolts()
    {
        await MakeHacker();
        await Server.WaitAssertion(() =>
        {
            Roll(RollNothing);
            var door = SpawnHere(Door);
            Assert.That(SEntMan.GetComponent<AirlockComponent>(door).Powered, Is.False, "The door has power, so this proves nothing.");
            Hack(door, WiresAction.Pulse);
            Assert.That(Bolted(door), Is.True);
            Assert.That(_rolls, Is.Zero, "A pulse rolls.");
            SDeleteNow(door);
        });

        var powered = await SpawnPoweredDoor();
        await Server.WaitAssertion(() =>
        {
            Hack(powered, WiresAction.Pulse, wire => wire.Action is DoorBoltWireAction);
            Assert.That(Bolted(powered), Is.True);
        });
    }

    [Test]
    [Description("Something without bolts gives a shock instead, for a cut and for a pulse.")]
    public async Task ShockWithoutBolts()
    {
        await MakeHacker();
        await Server.WaitAssertion(() =>
        {
            var machine = SpawnHere(Machine);
            Assert.That(SEntMan.HasComponent<DoorBoltComponent>(machine), Is.False);

            Roll(RollNothing);
            Hack(machine, WiresAction.Cut);
            Assert.That(Shocked(), Is.False);
            Hack(machine, WiresAction.Mend);

            Roll(RollBolt);
            Hack(machine, WiresAction.Cut);
            Assert.That(Shocked(), Is.True, "No shock from a cut.");
            var first = Damage();
            Assert.That(first, Is.GreaterThan(0f));

            Hack(machine, WiresAction.Mend);
            Hack(machine, WiresAction.Pulse);
            Assert.That(Damage(), Is.GreaterThan(first), "No shock from a pulse.");
        });
    }

    [Test]
    [Description("Insulated gloves protect from the shock.")]
    public async Task GlovesProtect()
    {
        await MakeHacker();
        await Server.WaitAssertion(() =>
        {
            Assert.That(_inventory.TryEquip(_user, SpawnHere("ClothingHandsGlovesColorYellow"), "gloves", force: true), Is.True);

            var machine = SpawnHere(Machine);
            Roll(RollBolt);
            Hack(machine, WiresAction.Cut);
            Hack(machine, WiresAction.Mend);
            Hack(machine, WiresAction.Pulse);
            Assert.That(_rolls, Is.EqualTo(1));
            Assert.That(Shocked(), Is.False);
            Assert.That(Damage(), Is.Zero);
        });
    }

    [Test]
    [Description("When the wire itself shocks the person and the cut fails, there is no roll.")]
    public async Task FailedCut()
    {
        await MakeHacker();
        // The power wire only shocks while the door has power.
        var door = await SpawnPoweredDoor();
        await Server.WaitAssertion(() =>
        {
            Roll(RollBolt);
            var wire = Hack(door, WiresAction.Cut, entry => entry.Action is PowerWireAction);
            Assert.That(wire.IsCut, Is.False, "The cut did not fail, so this proves nothing.");
            Assert.That(Shocked(), Is.True);
            Assert.That(_rolls, Is.Zero);
            Assert.That(Bolted(door), Is.False);
        });
    }

    private Dictionary<Vector2i, Tile> Floor(EntityUid grid)
    {
        var tiles = new Dictionary<Vector2i, Tile>();
        foreach (var tile in _maps.GetAllTiles(grid, SEntMan.GetComponent<MapGridComponent>(grid)))
        {
            tiles[tile.GridIndices] = tile.Tile;
        }

        return tiles;
    }

    [Test]
    [Description("The explosion hurts a little. The setting switches it off.")]
    public async Task SmallExplosion()
    {
        await MakeHacker();
        await OverrideCVar(Side.Server, CrewSkillCVars.MishapBlast, 0f);

        var wires = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            wires = SpawnHere(Door);
            Roll(RollBlast);
            Hack(wires, WiresAction.Cut);
            Assert.That(_rolls, Is.EqualTo(1));
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Damage(), Is.Zero, "An explosion although it is switched off.");
            Assert.That(Bolted(wires), Is.False);
        });

        await OverrideCVar(Side.Server, CrewSkillCVars.MishapBlast, CrewSkillCVars.MishapBlast.DefaultValue);
        await Server.WaitAssertion(() =>
        {
            Hack(wires, WiresAction.Mend);
            Hack(wires, WiresAction.Cut);
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Damage(), Is.GreaterThan(0f), "No explosion.");
            // The settings give 30 damage on this tile. A body of parts takes explosions times the factor of Goob.
            var body = SEntMan.System<DamageableSystem>().ExplosionVitalMultiplier;
            Assert.That(Damage(), Is.AtMost(30f * body), "The explosion is stronger than the settings say.");
        });
    }

    [Test]
    [Description("The emag result marks a machine as emagged, opens a closed airlock with power, and leaves something immune alone.")]
    public async Task ActsAsEmagged()
    {
        await MakeHacker();
        await Server.WaitAssertion(() =>
        {
            Roll(RollEmag);

            var immune = SpawnHere(Machine);
            _tags.AddTag(immune, EmagImmune);
            Hack(immune, WiresAction.Cut);
            Assert.That(_rolls, Is.EqualTo(1));
            Assert.That(SEntMan.HasComponent<EmaggedComponent>(immune), Is.False, "An immune machine was emagged.");
            SDeleteNow(immune);
        });

        await WaitForRareMishap();
        await Server.WaitAssertion(() =>
        {
            var machine = SpawnHere(Machine);
            Hack(machine, WiresAction.Cut);
            Assert.That(SEntMan.TryGetComponent<EmaggedComponent>(machine, out var emagged), Is.True);
            Assert.That(emagged!.EmagType, Is.EqualTo(EmagType.Interaction));
            Assert.That(Shocked(), Is.False);

            // It would push the person away, into the door that comes next.
            SDeleteNow(machine);
        });

        await WaitForRareMishap();

        var door = await SpawnPoweredDoor();
        await Server.WaitAssertion(() =>
        {
            Hack(door, WiresAction.Cut);
            Assert.That(SEntMan.GetComponent<DoorComponent>(door).State, Is.EqualTo(DoorState.Emagging));
            Assert.That(SEntMan.HasComponent<EmaggedComponent>(door), Is.False, "An airlock can be emagged again, as with a real emag.");
            Assert.That(Bolted(door), Is.False);
        });
    }

    [Test]
    [Description("The emag result on a locked airlock without power does what an access breaker does: it stays shut, but loses its access list.")]
    public async Task EmagWithoutPower()
    {
        await MakeHacker();
        await Server.WaitAssertion(() =>
        {
            var door = SpawnHere(LockedDoor);
            Assert.That(SEntMan.GetComponent<AirlockComponent>(door).Powered, Is.False, "The door has power, so this proves nothing.");
            Assert.That(_access.GetMainAccessReader(door, out var reader), Is.True);
            Assert.That(reader!.Value.Comp.AccessLists, Is.Not.Empty, "The door is not locked, so this proves nothing.");

            Roll(RollEmag);
            Hack(door, WiresAction.Cut);
            Assert.That(SEntMan.GetComponent<DoorComponent>(door).State, Is.EqualTo(DoorState.Closed));
            Assert.That(reader.Value.Comp.AccessLists, Is.Empty);
        });
    }

    /// <summary>
    /// Waits until a cut can explode or act like an emag again.
    /// </summary>
    private Task WaitForRareMishap()
    {
        return RunSeconds((float) CrewSkillsSystem.RareMishapInterval.TotalSeconds + 0.1f);
    }

    [Test]
    [Description("Many cuts at once, as a modified client can send them, make one emag result at most. The others keep their chance to bolt or shock.")]
    public async Task ManyCutsOneEmag()
    {
        await MakeHacker();
        var second = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            var first = SpawnHere(LockedDoor);
            second = SpawnHere(LockedDoor);
            Roll(RollEmag);
            Hack(first, WiresAction.Cut);
            Hack(second, WiresAction.Cut);
            Assert.That(_rolls, Is.EqualTo(2));
            Assert.That(Locked(first), Is.False, "The first cut has no emag result.");
            Assert.That(Bolted(first), Is.False);
            Assert.That(Locked(second), Is.True, "A second emag result at once.");
            Assert.That(Bolted(second), Is.True, "The second cut lost its chance to bolt.");
        });

        await WaitForRareMishap();
        await Server.WaitAssertion(() =>
        {
            Hack(second, WiresAction.Mend);
            Hack(second, WiresAction.Cut);
            Assert.That(Locked(second), Is.False, "The emag result never comes back.");
        });
    }

    private bool Locked(EntityUid door)
    {
        Assert.That(_access.GetMainAccessReader(door, out var reader), Is.True);
        return reader!.Value.Comp.AccessLists.Count > 0;
    }

    /// <summary>
    /// Makes a square of whole floor around the person. Must run on the server thread.
    /// </summary>
    private void LayFloor(int radius)
    {
        var xform = SEntMan.GetComponent<TransformComponent>(_user);
        var grid = xform.GridUid!.Value;
        var map = SEntMan.GetComponent<MapGridComponent>(grid);
        var centre = _maps.TileIndicesFor(grid, map, xform.Coordinates);
        var steel = new Tile(_tileDefs["FloorSteel"].TileId);
        for (var x = -radius; x <= radius; x++)
        {
            for (var y = -radius; y <= radius; y++)
            {
                _maps.SetTile(grid, map, centre + new Vector2i(x, y), steel);
            }
        }
    }

    [Test]
    [Description("Explosions of many cuts at once do not add up to a large one.")]
    public async Task ManyCutsOneExplosion()
    {
        await MakeHacker();
        var witness = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            LayFloor(3);
            // The shocks of the other cuts would stop the person.
            Assert.That(_inventory.TryEquip(_user, SpawnHere("ClothingHandsGlovesColorYellow"), "gloves", force: true), Is.True);

            var here = SEntMan.GetComponent<TransformComponent>(_user).Coordinates;
            witness = SSpawnAtPosition(Machine, here.Offset(new Vector2(2f, 0f)));
            var machine = SpawnHere(Machine);
            Roll(RollBlast);
            for (var i = 0; i < 20; i++)
            {
                Hack(machine, WiresAction.Cut);
                Hack(machine, WiresAction.Mend);
            }

            Assert.That(_rolls, Is.EqualTo(20), "Not every cut went through, so this proves nothing.");
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Damage(), Is.GreaterThan(0f), "No explosion.");
            Assert.That(_damageable.GetTotalDamage(witness).Float(), Is.Zero, "The explosion reached two tiles far.");
        });
    }

    [Test]
    [Description("The explosion breaks no floor, even with settings so high that any other explosion of that strength does.")]
    public async Task StrongExplosionBreaksNoFloor()
    {
        await MakeHacker();
        // The walls around the tile take a part of the total.
        await OverrideCVar(Side.Server, CrewSkillCVars.MishapBlast, 1000f);
        // From 75 on the chance to break a floor is 100%.
        await OverrideCVar(Side.Server, CrewSkillCVars.MishapBlastMax, 80f);

        var before = new Dictionary<Vector2i, Tile>();
        var here = EntityCoordinates.Invalid;
        var grid = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            LayFloor(1);
            var xform = SEntMan.GetComponent<TransformComponent>(_user);
            grid = xform.GridUid!.Value;
            here = _maps.GridTileToLocal(grid,
                SEntMan.GetComponent<MapGridComponent>(grid),
                _maps.TileIndicesFor(grid, SEntMan.GetComponent<MapGridComponent>(grid), xform.Coordinates));

            // Walls that never break keep the explosion on one tile.
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    if (x != 0 || y != 0)
                        SSpawnAtPosition(Wall, here.Offset(new Vector2(x, y)));
                }
            }
        });
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            before = Floor(grid);
            Roll(RollBlast);
            Hack(SSpawnAtPosition(Machine, here), WiresAction.Cut);
            Assert.That(_rolls, Is.EqualTo(1));
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(_user) || Damage() > 100f, Is.True, "No strong explosion, so this proves nothing.");
            Assert.That(Floor(grid), Is.EquivalentTo(before), "The explosion changed the floor.");

            // The same without the protection, so the check above means something.
            _explosions.QueueExplosion(SSpawnAtPosition(Machine, here),
                SharedExplosionSystem.DefaultExplosionPrototypeId,
                1000f,
                1f,
                80f);
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() => Assert.That(Floor(grid), Is.Not.EquivalentTo(before), "This strength breaks no floor."));
    }

    /// <summary>
    /// Cuts and pulses a new door. Must run on the server thread.
    /// </summary>
    private void AssertSafe(string who)
    {
        Roll(RollBolt);
        var door = SpawnHere(Door);
        Hack(door, WiresAction.Cut);
        Hack(door, WiresAction.Mend);
        Hack(door, WiresAction.Pulse);
        Assert.That(_rolls, Is.Zero, $"{who}: rolled for a mishap.");
        Assert.That(Bolted(door), Is.False, $"{who}: the door bolted.");
        SDeleteNow(door);
    }

    [Test]
    [Description("No mishaps for anyone Familiar or better, without a skill record, on a quiet round, or with penalties or skills switched off.")]
    public async Task NoMishaps()
    {
        await MakeHacker();
        await Server.WaitAssertion(() =>
        {
            foreach (var level in new[] { CrewSkillLevel.Familiar, CrewSkillLevel.Skilled, CrewSkillLevel.Expert })
            {
                Skills.AdminSetLevel(_mind, Wirecraft, level, "test");
                AssertSafe($"{level}");
            }

            Skills.AdminSetLevel(_mind, Wirecraft, CrewSkillLevel.Unfamiliar, "test");
            var hacker = _user;
            _user = SpawnHere("MobHuman");
            AssertSafe("someone without skills");
            _user = hacker;
        });

        await OverrideCVar(Side.Server, CrewSkillCVars.SmallCrew, 15);
        await Server.WaitAssertion(() => AssertSafe("a quiet round"));
        await IgnoreSmallCrew();

        await OverrideCVar(Side.Server, CrewSkillCVars.Penalties, false);
        await Server.WaitAssertion(() => AssertSafe("penalties switched off"));
        await OverrideCVar(Side.Server, CrewSkillCVars.Penalties, true);

        await OverrideCVar(Side.Server, CrewSkillCVars.Strength, 0f);
        await Server.WaitAssertion(() => AssertSafe("strength 0"));
        await OverrideCVar(Side.Server, CrewSkillCVars.Strength, 1f);

        // The same hands without an exemption, so the checks above mean something.
        await Server.WaitAssertion(() =>
        {
            var door = SpawnHere(Door);
            Hack(door, WiresAction.Pulse);
            Assert.That(Bolted(door), Is.True);
        });
    }

    [Test]
    [Description("A chosen antagonist has no mishaps, whatever their visible level.")]
    public async Task ChosenAntagonist()
    {
        await MakeHacker();
        await Server.WaitAssertion(() =>
        {
            var rule = SEntMan.Spawn(null);
            var selection = SEntMan.AddComponent<AntagSelectionComponent>(rule);
            var chosen = new AfterAntagEntitySelectedEvent(_session, _user, (rule, selection), SProtoMan.Index(AntagSelectionSystem.RestrictedAntag));
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref chosen);
            Roles.MindAddRole(_mind, TraitorRole);
            SEntMan.DeleteEntity(rule);

            Assert.That(Skills.GetVisibleLevel(_mind, Wirecraft), Is.EqualTo(CrewSkillLevel.Unfamiliar));
            AssertSafe("a chosen antagonist");
        });
    }
}
