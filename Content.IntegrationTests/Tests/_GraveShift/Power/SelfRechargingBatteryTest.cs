// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._White.Blocking;
using Content.Server.Emp;
using Content.Server.Power.EntitySystems;
using Content.Shared._EinsteinEngines.Silicon;
using Content.Shared.DoAfter;
using Content.Shared.Emp;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Power.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Power;

/// <summary>
/// A battery that charges at a steady rate raises no event while it fills, and its last known charge is not its
/// current charge. Everything built on such batteries has to cope with both.
/// </summary>
[TestOf(typeof(RechargeableBlockingSystem))]
[TestOf(typeof(BatterySystem))]
public sealed class SelfRechargingBatteryTest : GameTest
{
    private const string Microreactor = "PowerCellMicroreactor";
    private const string Ipc = "MobIPC";

    [SidedDependency(Side.Server)] private readonly BatterySystem _battery = default!;
    [SidedDependency(Side.Server)] private readonly EmpSystem _emp = default!;
    [SidedDependency(Side.Server)] private readonly ItemToggleSystem _toggle = default!;
    [SidedDependency(Side.Server)] private readonly SharedDoAfterSystem _doAfter = default!;

    [Test]
    [TestCase("EnergyShield")]
    [TestCase("BlueShieldShieldEvil")]
    [Description("A drained shield switches off, stays locked below 10% and then unlocks by itself, at its two speeds.")]
    public async Task DrainedShieldUnlocks(string prototype)
    {
        var map = await CreateTestMap();
        var shield = await SpawnAtPosition(prototype, map.GridCoords);
        await RunTicksSync(5);

        var battery = SComp<BatteryComponent>(shield);
        var blocking = SComp<RechargeableBlockingComponent>(shield);

        await Server.WaitAssertion(() =>
        {
            Assert.That(battery.ChargeRate, Is.EqualTo(blocking.ChargedRechargeRate), "Wrong speed when charged.");
            Assert.That(_toggle.TryActivate(shield), "A full shield does not switch on.");

            _battery.UseCharge(shield, battery.MaxCharge);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(blocking.Discharged);
                Assert.That(_toggle.IsActivated(shield), Is.False, "The drained shield stayed on.");
                Assert.That(_toggle.TryActivate(shield), Is.False, "The drained shield switched on.");
                Assert.That(battery.ChargeRate, Is.EqualTo(blocking.DischargedRechargeRate), "Wrong speed when drained.");
            }
        });

        await RunSeconds(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_battery.GetChargeLevel(shield), Is.GreaterThan(0f).And.LessThan(blocking.RechargePercentage));
            Assert.That(blocking.Discharged, "The shield unlocked too early.");
        });

        await RunSeconds(3);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(blocking.Discharged, Is.False, "The shield stayed locked after it recharged.");
                Assert.That(battery.ChargeRate, Is.EqualTo(blocking.ChargedRechargeRate), "The faster speed was not restored.");
                Assert.That(_toggle.TryActivate(shield), "The recharged shield does not switch on.");
            }
        });
    }

    [Test]
    [TestCase("MedicalBeamGunBattery")]
    [TestCase("MedicalBeamGunSyndicateBattery")]
    [Description("A drained medical beam gun waits out its pause, recharges and unlocks.")]
    public async Task DrainedBeamGunUnlocks(string prototype)
    {
        var map = await CreateTestMap();
        var gun = await SpawnAtPosition(prototype, map.GridCoords);
        await RunTicksSync(5);

        var battery = SComp<BatteryComponent>(gun);
        var blocking = SComp<RechargeableBlockingComponent>(gun);

        await Server.WaitAssertion(() =>
        {
            // The real pause is a minute or more.
            SComp<BatterySelfRechargerComponent>(gun).AutoRechargePauseTime = TimeSpan.FromSeconds(2);
            _battery.UseCharge(gun, battery.MaxCharge);

            Assert.That(blocking.Discharged);
            Assert.That(battery.ChargeRate, Is.Zero, "The gun recharges during its pause.");
        });

        await RunSeconds(1);
        Assert.That(blocking.Discharged, "The gun unlocked during its pause.");

        await RunSeconds(4);
        Assert.That(blocking.Discharged, Is.False, "The gun stayed locked after it recharged.");
    }

    [Test]
    [Description("A microreactor cell stops recharging for as long as an EMP disables it.")]
    public async Task EmpStopsMicroreactor()
    {
        var map = await CreateTestMap();
        var cell = await SpawnAtPosition(Microreactor, map.GridCoords);
        await RunTicksSync(5);

        var battery = SComp<BatteryComponent>(cell);
        var rate = SComp<BatterySelfRechargerComponent>(cell).AutoRechargeRate;

        await Server.WaitAssertion(() =>
        {
            _battery.SetCharge(cell, 100f);
            Assert.That(battery.ChargeRate, Is.EqualTo(rate));

            _emp.TryEmpEffects(cell, 50f, TimeSpan.FromSeconds(4));
            Assert.That(SEntMan.HasComponent<EmpDisabledComponent>(cell), "The EMP did not disable the cell.");
            Assert.That(battery.ChargeRate, Is.Zero);
        });

        await RunSeconds(2);
        await Server.WaitAssertion(() =>
            Assert.That(_battery.GetBatteryCharge(cell), Is.EqualTo(50f).Within(0.1f), "The cell recharged during the EMP."));

        await RunSeconds(4);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<EmpDisabledComponent>(cell), Is.False);
            Assert.That(battery.ChargeRate, Is.EqualTo(rate), "The cell did not start to recharge after the EMP.");
            Assert.That(_battery.GetBatteryCharge(cell), Is.GreaterThan(50f));
        });
    }

    [Test]
    [Description("The missing charge counts what a battery gained since its last update.")]
    public async Task ChargeDifferenceIsCurrent()
    {
        var map = await CreateTestMap();
        var cell = await SpawnAtPosition(Microreactor, map.GridCoords);
        await RunTicksSync(5);

        var battery = SComp<BatteryComponent>(cell);
        await Server.WaitPost(() => _battery.SetCharge(cell, 0f));
        await RunSeconds(5);

        await Server.WaitAssertion(() =>
        {
            var gained = _battery.GetBatteryCharge(cell);
            Assert.That(gained, Is.EqualTo(5f * battery.ChargeRate).Within(battery.ChargeRate));
            Assert.That(_battery.GetChargeDifference(cell), Is.EqualTo(battery.MaxCharge - gained).Within(0.1f));
        });
    }

    [Test]
    [Description("Drinking from a cell that recharges takes the charge it has now, and creates none.")]
    public async Task DrinkingUsesCurrentCharge()
    {
        var map = await CreateTestMap();
        var ipc = await SpawnAtPosition(Ipc, map.GridCoords);
        var cell = await SpawnAtPosition(Microreactor, map.GridCoords);
        await RunTicksSync(5);

        await Server.WaitPost(() =>
        {
            _battery.SetCharge(ipc, 500f);
            _battery.SetCharge(cell, 0f);
        });
        await RunSeconds(5);

        await Server.WaitAssertion(() =>
        {
            var source = _battery.GetBatteryCharge(cell);
            var drinker = _battery.GetBatteryCharge(ipc);
            Assert.That(source, Is.GreaterThan(1f));

            var args = new DoAfterArgs(SEntMan, ipc, TimeSpan.Zero, new BatteryDrinkerDoAfterEvent(), ipc, cell)
            {
                RequireCanInteract = false,
            };
            Assert.That(_doAfter.TryStartDoAfter(args));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(_battery.GetBatteryCharge(cell), Is.EqualTo(0f).Within(0.1f));
                Assert.That(_battery.GetBatteryCharge(ipc), Is.EqualTo(drinker + source).Within(0.1f));
            }
        });
    }
}
