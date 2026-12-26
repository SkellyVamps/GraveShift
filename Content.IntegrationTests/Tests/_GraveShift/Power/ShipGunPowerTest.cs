// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Mono.SpaceArtillery;
using Content.Server._Mono.SpaceArtillery.Components;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.Power.Components;

namespace Content.IntegrationTests.Tests._GraveShift.Power;

/// <summary>
/// A buildable ship gun recharges while it has power and loses its charge while it has none.
/// </summary>
[TestOf(typeof(SpaceArtillerySystem))]
public sealed class ShipGunPowerTest : GameTest
{
    [SidedDependency(Side.Server)] private readonly BatterySystem _battery = default!;
    [SidedDependency(Side.Server)] private readonly PowerReceiverSystem _receiver = default!;

    [Test]
    [TestCase("WeaponShuttleKineticL85", 550f)]
    [TestCase("WeaponShuttleMissileWhirlwind", 60f)]
    [TestCase("WeaponShuttleMissileVanyk", 60f)]
    [TestCase("WeaponShuttleKineticDravon", 220f)]
    public async Task PowerDecidesRechargeRate(string prototype, float poweredRate)
    {
        var map = await CreateTestMap();
        var gun = await SpawnAtPosition(prototype, map.GridCoords);
        await RunTicksSync(5);

        var battery = SComp<BatteryComponent>(gun);
        var drain = SComp<SpaceArtilleryComponent>(gun).PowerUsePassive;
        var half = battery.MaxCharge / 2;

        Assert.That(battery.ChargeRate, Is.EqualTo(-drain), "A gun that was built without power does not drain.");

        await Server.WaitPost(() =>
        {
            _battery.SetCharge(gun, half);
            _receiver.SetNeedsPower(gun, false); // Counts as powered.
        });
        await RunTicksSync(5);
        Assert.That(battery.ChargeRate, Is.EqualTo(poweredRate), "Wrong recharge speed with power.");

        await Server.WaitPost(() => _battery.SetCharge(gun, half));
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_battery.GetBatteryCharge(gun), Is.GreaterThan(half), "The powered gun did not recharge.");
            _receiver.SetNeedsPower(gun, true);
        });
        await RunTicksSync(5);
        Assert.That(battery.ChargeRate, Is.EqualTo(-drain), "Losing power did not stop the recharge.");

        await Server.WaitPost(() => _battery.SetCharge(gun, half));
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
            Assert.That(_battery.GetBatteryCharge(gun), Is.LessThan(half), "The unpowered gun did not drain."));
    }

    [Test]
    [Description("A gun that fills up by itself stops asking the network for its recharge power.")]
    public async Task FullGunLowersLoad()
    {
        var map = await CreateTestMap();
        var gun = await SpawnAtPosition("WeaponShuttleKineticL85", map.GridCoords);
        await RunTicksSync(5);
        await Server.WaitPost(() => _receiver.SetNeedsPower(gun, false));
        await RunTicksSync(5);

        var battery = SComp<BatteryComponent>(gun);
        var artillery = SComp<SpaceArtilleryComponent>(gun);
        var receiver = SComp<ApcPowerReceiverComponent>(gun);

        await Server.WaitAssertion(() =>
        {
            _battery.SetCharge(gun, battery.MaxCharge * 0.985f);
            Assert.That(receiver.Load, Is.EqualTo(artillery.PowerUsePassive + artillery.PowerChargeRate));
        });

        await RunSeconds(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_battery.IsFull(gun));
            Assert.That(receiver.Load, Is.EqualTo(artillery.PowerUsePassive));
        });
    }
}
