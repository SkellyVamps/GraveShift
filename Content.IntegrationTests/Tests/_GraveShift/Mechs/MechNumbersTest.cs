// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Utility;
using Content.Server.Atmos.Components;
using Content.Shared.Access.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mech;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Repairable;
using Content.Shared.Vehicle.Components;
using Content.Shared.Vehicle.Systems;
using Content.Shared.Weapons.Melee;
using Content.Shared.Whitelist;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Mechs;

/// <summary>
/// The numbers of every mech, which are Goob's and not official's: speed, health, punch, armour, damage to the pilot
/// and equipment.
/// </summary>
[TestOf(typeof(MechSystem))]
public sealed class MechNumbersTest : GameTest
{
    private const float Hit = 20f;

    /// <summary>
    /// What is left of <see cref="Hit"/> points of each of these types after the armour. The pilot takes nothing of
    /// any other type, not even of ion damage, which hurts the mech in full.
    /// </summary>
    private static readonly Dictionary<string, Armour> Armours = new()
    {
        ["LightArmor"] = new Armour(Blunt: 11.25f, Slash: 15f, Piercing: 14f, Heat: 10.5f, Shock: 24f),
        ["MediumArmorNT"] = new Armour(Blunt: 7.2f, Slash: 12f, Piercing: 13f, Heat: 7f, Shock: 28f),
        ["MediumArmorSyndi"] = new Armour(Blunt: 7.2f, Slash: 12f, Piercing: 12f, Heat: 11.25f, Shock: 28f),
        ["HeavyArmorNT"] = new Armour(Blunt: 2.5f, Slash: 10f, Piercing: 7f, Heat: 3f, Shock: 36f),
        ["HeavyArmorSyndi"] = new Armour(Blunt: 5f, Slash: 10f, Piercing: 8f, Heat: 9.09f, Shock: 36f),
    };

    private static readonly Numbers[] Mechs =
    {
        new("MechRipley", 2.25f, 2.25f, 250, 25, 30, 1f, "LightArmor", 0.75f, 3, "IndustrialMech", 25, 10, "PowerCellHigh", 1080) { Airtight = false },
        new("MechRipley2", 2f, 2f, 250, 20, 0, 1f, "MediumArmorNT", 0.4f, 3, "IndustrialMech", 25, 10, "PowerCellHigh", 1080),
        new("MechClarke", 3.5f, 3.5f, 250, 26, 0, 1f, "LightArmor", 0.5f, 3, "IndustrialMech", 25, 10, "PowerCellHigh", 1080),
        new("MechHonker", 2f, 2.5f, 250, 25, 9, 0.75f, "LightArmor", 0.5f, 3, "SpecialMech", 25, 10, "PowerCellHigh", 1080)
        {
            Equipment = new[] { "WeaponMechSpecialBananaMortar", "WeaponMechSpecialMousetrapMortar", "MechEquipmentHorn" },
        },
        new("MechHamtr", 2.4f, 2.4f, 250, 10, 0, 0.8f, "LightArmor", 0.2f, 2, "SmallMech", 25, 10, "PowerCellHigh", 1080) { Pilot = "Hamster" },
        new("MechVim", 2.25f, 2.25f, 250, 10, 0, 0.8f, "LightArmor", 0.1f, 0, null, 25, 10, "PowerCellHigh", 1080) { Pilot = "VimPilot" },
        new("MechGygax", 2f, 2f, 250, 25, 180, 1f, "LightArmor", 0.3f, 3, "CombatMech", 25, 10, "PowerCellHigh", 1080),
        new("MechDurand", 1.5f, 1.5f, 400, 40, 220, 1f, "MediumArmorNT", 0.25f, 3, "CombatMech", 30, 15, "PowerCellHigh", 1080),
        new("MechMarauder", 1f, 1f, 500, 40, 200, 1f, "HeavyArmorNT", 0.1f, 4, "CombatMech", 30, 15, "PowerCellHyper", 1800)
        {
            Equipment = new[] { "WeaponMechChainSword", "WeaponMechCombatPulseRifle", "WeaponMechCombatUltraRifle", "WeaponMechCombatMissileRack8" },
        },
        new("MechSeraph", 2.2f, 2.2f, 550, 60, 400, 1f, "HeavyArmorNT", 0.05f, 5, "CombatMech", 30, 20, "PowerCellAntiqueProto", 1200)
        {
            Equipment = new[]
            {
                "WeaponMechChainSword", "WeaponMechCombatPulseRifle", "WeaponMechCombatShotgun", "WeaponMechCombatMissileRack6",
                "WeaponMechCombatUltraRifle",
            },
        },
        new("MechGygaxSyndie", 2.2f, 2.2f, 300, 30, 200, 1f, "MediumArmorSyndi", 0.15f, 4, "CombatMech", 40, 20, "PowerCellHyper", 1800)
        {
            Equipment = new[] { "WeaponMechChainSword", "WeaponMechCombatShotgun", "WeaponMechCombatMissileRack8", "WeaponMechCombatTeslaCannon" },
        },
        new("MechMaulerSyndie", 1f, 1f, 500, 50, 400, 1f, "HeavyArmorSyndi", 0.1f, 5, "CombatMech", 50, 25, "PowerCellHyper", 1800)
        {
            Equipment = new[]
            {
                "WeaponMechChainSword", "WeaponMechCombatUltraRifle", "WeaponMechCombatShotgun", "WeaponMechCombatMissileRack6",
                "WeaponMechCombatTeslaCannon",
            },
        },
    };

    public override PoolSettings PoolSettings => PsDisconnected;

    [SidedDependency(Side.Server)] private readonly ActionBlockerSystem _blocker = null!;
    [SidedDependency(Side.Server)] private readonly DamageableSystem _damageable = null!;
    [SidedDependency(Side.Server)] private readonly PowerCellSystem _cells = null!;
    [SidedDependency(Side.Server)] private readonly SharedBatterySystem _battery = null!;
    [SidedDependency(Side.Server)] private readonly VehicleSystem _vehicle = null!;

    [Test]
    [Description("Each mech comes without a battery, with one, and some also with weapons. No other mech exists.")]
    public void EveryMechIsListed()
    {
        var listed = Mechs.SelectMany(mech => mech.Equipment.Length == 0
            ? new[] { mech.Id, $"{mech.Id}Battery" }
            : new[] { mech.Id, $"{mech.Id}Battery", $"{mech.Id}Filled" });
        Assert.That(GameDataScrounger.EntitiesWithComponent("Mech"), Is.EquivalentTo(listed));
    }

    [Test]
    [TestCaseSource(nameof(Mechs))]
    public async Task HasGoobsNumbers(Numbers expected)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            CheckMech(expected, expected.Id, false, Array.Empty<string>(), map.GridCoords);
            CheckMech(expected, $"{expected.Id}Battery", true, Array.Empty<string>(), map.GridCoords);
            if (expected.Equipment.Length > 0)
                CheckMech(expected, $"{expected.Id}Filled", true, expected.Equipment, map.GridCoords);
        });
    }

    private void CheckMech(Numbers expected, string id, bool powered, string[] equipment, EntityCoordinates coords)
    {
        var uid = SSpawnAtPosition(id, coords);
        var pilot = SSpawnAtPosition(expected.Pilot == null ? "MobHuman" : "MobHamster", coords);
        var mech = SComp<MechComponent>(uid);
        using (Assert.EnterMultipleScope())
        {
            var speed = SComp<MovementSpeedModifierComponent>(uid);
            Assert.That((speed.BaseWalkSpeed, speed.BaseSprintSpeed), Is.EqualTo((expected.Walk, expected.Sprint)), $"{id} speed");

            var melee = SComp<MeleeWeaponComponent>(uid);
            var punch = new Dictionary<string, float> { ["Blunt"] = expected.Blunt };
            if (expected.Structural > 0)
                punch["Structural"] = expected.Structural;
            Assert.That(Values(melee.Damage), Is.EquivalentTo(punch), $"{id} punch");
            Assert.That(melee.AttackRate, Is.EqualTo(expected.PunchRate), $"{id} punch rate");

            Assert.That(mech.MaxEquipmentAmount, Is.EqualTo(expected.Slots), $"{id} slots");
            Assert.That(Tag(mech.EquipmentWhitelist), Is.EqualTo(expected.EquipmentTag), $"{id} equipment whitelist");
            Assert.That(mech.EquipmentContainer.ContainedEntities.Select(Id), Is.EqualTo(equipment), $"{id} starting equipment");
            Assert.That(mech.BreakOnEmag, Is.True);
            Assert.That(mech.BatteryRemovalDelay, Is.EqualTo(2f));

            var vehicle = SComp<VehicleComponent>(uid);
            Assert.That(Tag(vehicle.OperatorWhitelist), Is.EqualTo(expected.Pilot), $"{id} pilots");
            Assert.That(vehicle.OperatorWhitelist!.Components,
                expected.Pilot == null ? Is.EqualTo(new[] { "HumanoidAppearance" }) : Is.Null, $"{id} pilots");
            Assert.That(vehicle.OperatorBlacklist!.Components, Is.EquivalentTo(new[] { "Zombie", "ZombieBlob" }));
            var entry = SComp<ContainerVehicleEntryComponent>(uid);
            Assert.That((entry.EntryDelay, entry.ExitDelay), Is.EqualTo((3f, 3f)));

            Assert.That(SComp<ContainerAirComponent>(uid).Airtight, Is.EqualTo(expected.Airtight), $"{id} airtight");
            Assert.That(STryComp<AccessComponent>(uid, out var access) ? access.Tags.Select(tag => tag.Id) : null,
                expected.Id == "MechVim" ? Is.EqualTo(new[] { "Maintenance" }) : Is.Null, $"{id} access");

            var repair = SComp<RepairableComponent>(uid);
            Assert.That((repair.FuelCost, repair.DoAfterDelay), Is.EqualTo((expected.RepairFuel, expected.RepairDelay)), $"{id} repair");

            Assert.That(_cells.TryGetBatteryFromSlot(uid, out var cell) ? Id(cell.Value) : null, Is.EqualTo(powered ? expected.Cell : null), $"{id} battery");
            Assert.That(_battery.GetCharge(uid).Charge, Is.EqualTo(powered ? expected.Energy : 0f), $"{id} charge");
            Assert.That(_battery.GetCharge(uid).MaxCharge, Is.EqualTo(powered ? expected.Energy : 0f), $"{id} capacity");

            Assert.That(_vehicle.TryEnter(uid, pilot), Is.True, $"{id}: nobody can get in");
            Assert.That(_blocker.CanMove(uid), Is.EqualTo(powered), $"{id} moves only with a battery");
            Assert.That(CountBlockers(uid), Is.EqualTo(expected.Pilot == null ? 2 : 0), $"{id} hands");
        }

        CheckHealth(expected, id, uid, pilot);
        SDeleteNow(uid);
    }

    /// <summary>
    /// The mech is hit once with every type of damage there is.
    /// </summary>
    private void CheckHealth(Numbers expected, string id, EntityUid uid, EntityUid pilot)
    {
        var hit = new DamageSpecifier();
        foreach (var type in SProtoMan.EnumeratePrototypes<DamageTypePrototype>())
        {
            hit.DamageDict[type.ID] = Hit;
        }

        _damageable.TryChangeDamage(uid, hit);
        var armour = Armours[expected.Armour].AsDictionary();
        using (Assert.EnterMultipleScope())
        {
            // Damage is counted in hundredths and rounded down.
            var toPilot = Values(SComp<DamageableComponent>(pilot).Damage);
            Assert.That(toPilot.Keys, Is.EquivalentTo(armour.Keys), $"{id}: types that hurt the pilot");
            foreach (var (type, left) in armour)
            {
                Assert.That(toPilot.GetValueOrDefault(type), Is.EqualTo(left * expected.PilotShare).Within(0.0101f), $"{id}: {type} to the pilot");
            }

            armour["Ion"] = Hit;
            Assert.That(Values(SComp<DamageableComponent>(uid).Damage), Is.EquivalentTo(armour), $"{id}: damage to the mech");
        }

        _damageable.ClearAllDamage(uid);
        var mech = SComp<MechComponent>(uid);
        Damage(uid, expected.BreaksAt - 1);
        Assert.That(mech.State, Is.EqualTo(MechState.Normal), $"{id} breaks too early.");
        Damage(uid, 1);
        Assert.That(mech.State, Is.EqualTo(MechState.Broken), $"{id} breaks too late.");
        Damage(uid, 999 - expected.BreaksAt);
        Assert.That(SEntMan.IsQueuedForDeletion(uid), Is.False, $"{id} is destroyed too early.");
        Damage(uid, 1);
        Assert.That(SEntMan.IsQueuedForDeletion(uid), Is.True, $"{id} is destroyed too late.");
    }

    private void Damage(EntityUid uid, int amount)
    {
        _damageable.TryChangeDamage(uid, new DamageSpecifier { DamageDict = { ["Blunt"] = amount } }, ignoreResistances: true);
    }

    private int CountBlockers(EntityUid mech)
    {
        return SEntMan.EntityQuery<VirtualItemComponent>().Count(item => item.BlockingEntity == mech);
    }

    private string Id(EntityUid uid)
    {
        return SComp<MetaDataComponent>(uid).EntityPrototype!.ID;
    }

    private static string? Tag(EntityWhitelist? whitelist)
    {
        return whitelist?.Tags?.Single().Id;
    }

    private static Dictionary<string, float> Values(DamageSpecifier damage)
    {
        return damage.DamageDict.Where(pair => pair.Value != 0).ToDictionary(pair => pair.Key.ToString(), pair => pair.Value.Float());
    }

    private sealed record Armour(float Blunt, float Slash, float Piercing, float Heat, float Shock)
    {
        public Dictionary<string, float> AsDictionary()
        {
            return new Dictionary<string, float>
            {
                ["Blunt"] = Blunt, ["Slash"] = Slash, ["Piercing"] = Piercing, ["Heat"] = Heat, ["Shock"] = Shock,
            };
        }
    }

    /// <param name="Id">The prototype without a battery.</param>
    /// <param name="Walk">Walking speed.</param>
    /// <param name="Sprint">Running speed.</param>
    /// <param name="BreaksAt">The damage at which it stops working.</param>
    /// <param name="Blunt">Blunt damage of a punch.</param>
    /// <param name="Structural">Structural damage of a punch.</param>
    /// <param name="PunchRate">Punches in a second.</param>
    /// <param name="Armour">Which of <see cref="Armours"/> it has.</param>
    /// <param name="PilotShare">The share of the damage left after the armour that also hurts the pilot.</param>
    /// <param name="Slots">How much equipment fits.</param>
    /// <param name="EquipmentTag">The tag of equipment that fits.</param>
    /// <param name="RepairFuel">Welding fuel for a repair.</param>
    /// <param name="RepairDelay">Seconds for a repair.</param>
    /// <param name="Cell">The battery of the variants that have one.</param>
    /// <param name="Energy">The charge of that battery.</param>
    public sealed record Numbers(string Id, float Walk, float Sprint, int BreaksAt, float Blunt, float Structural,
        float PunchRate, string Armour, float PilotShare, int Slots, string? EquipmentTag, float RepairFuel, int RepairDelay,
        string Cell, float Energy)
    {
        public bool Airtight { get; init; } = true;

        /// <summary>
        /// The tag that a pilot needs, or none if it takes humanoids.
        /// </summary>
        public string? Pilot { get; init; }

        /// <summary>
        /// What the variant with weapons starts with.
        /// </summary>
        public string[] Equipment { get; init; } = Array.Empty<string>();

        public override string ToString()
        {
            return Id;
        }
    }
}
