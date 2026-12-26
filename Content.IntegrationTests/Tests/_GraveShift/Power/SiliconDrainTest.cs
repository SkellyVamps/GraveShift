// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._EinsteinEngines.Silicon.Charge;
using Content.Server._GraveShift.Silicon;
using Content.Server.Body.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._EinsteinEngines.Silicon.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Power.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Power;

/// <summary>
/// An IPC drains its battery at a steady rate instead of changing the charge every tick, and only while it is
/// alive, has a mind and still uses that battery.
/// </summary>
[TestOf(typeof(SiliconChargeSystem))]
public sealed class SiliconDrainTest : GameTest
{
    private const string Ipc = "MobIPC";
    private const string SiliconWithCell = "SiliconDrainTestCellSilicon";
    private const string CellSlot = "cell_slot";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {SiliconWithCell}
  components:
  - type: Silicon
    entityType: enum.SiliconType.Player
    batteryPowered: true
    drainPerSecond: 5
    speedModifierThresholds:
      0: 1
  - type: PowerCellSlot
    cellSlotId: {CellSlot}
  - type: ItemSlots
    slots:
      {CellSlot}:
        name: power-cell-slot-component-slot-name-default
        startingItem: PowerCellMedium
  - type: ContainerContainer
    containers:
      {CellSlot}: !type:ContainerSlot
";

    [SidedDependency(Side.Server)] private readonly BatterySystem _battery = default!;
    [SidedDependency(Side.Server)] private readonly ItemSlotsSystem _slots = default!;
    [SidedDependency(Side.Server)] private readonly MobStateSystem _mobState = default!;
    [SidedDependency(Side.Server)] private readonly SharedMindSystem _mind = default!;

    [Test]
    [Description("The rate is the same as before, nothing is sent while it is steady, and death and ghosting end it.")]
    public async Task DrainFollowsMindAndLife()
    {
        var map = await CreateTestMap();
        var ipc = await SpawnAtPosition(Ipc, map.GridCoords);
        await RunTicksSync(5);

        var battery = SComp<BatteryComponent>(ipc);
        var mind = EntityUid.Invalid;
        Assert.That(battery.ChargeRate, Is.Zero, "An IPC without a mind drains its battery.");

        await Server.WaitPost(() =>
        {
            // Leaves the temperature out of the drain.
            SEntMan.RemoveComponent<ThermalRegulatorComponent>(ipc);
            mind = _mind.CreateMind(null);
            _mind.TransferTo(mind, ipc);
        });
        await RunTicksSync(5);

        // Without a heat effect the multiplier is zero, which takes one watt off.
        var expected = SComp<SiliconComponent>(ipc).DrainPerSecond - 1f;
        Assert.That(expected, Is.GreaterThan(0f));
        Assert.That(battery.ChargeRate, Is.EqualTo(-expected).Within(0.001f));

        var lastUpdate = battery.LastUpdate;
        var before = 0f;
        var start = TimeSpan.Zero;
        await Server.WaitPost(() =>
        {
            before = _battery.GetBatteryCharge(ipc);
            start = SGameTiming.CurTime;
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() =>
        {
            var seconds = (float) (SGameTiming.CurTime - start).TotalSeconds;
            Assert.That(battery.LastUpdate, Is.EqualTo(lastUpdate), "The battery was updated although the rate is steady.");
            Assert.That(before - _battery.GetBatteryCharge(ipc), Is.EqualTo(expected * seconds).Within(0.05f));
        });

        await Server.WaitPost(() => _mobState.ChangeMobState(ipc, MobState.Dead));
        await RunTicksSync(2);
        Assert.That(battery.ChargeRate, Is.Zero, "A dead IPC drains its battery.");

        await Server.WaitPost(() => _mobState.ChangeMobState(ipc, MobState.Alive));
        await RunTicksSync(2);
        Assert.That(battery.ChargeRate, Is.EqualTo(-expected).Within(0.001f), "A revived IPC does not drain its battery.");

        await Server.WaitPost(() => _mind.TransferTo(mind, null, createGhost: false));
        await RunTicksSync(2);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(battery.ChargeRate, Is.Zero, "An IPC whose player left drains its battery.");
            Assert.That(SEntMan.HasComponent<SiliconDrainedBatteryComponent>(ipc), Is.False);
        }

        await Server.WaitPost(() => SEntMan.DeleteEntity(mind));
    }

    [Test]
    [Description("A cell that is taken out stops draining.")]
    public async Task RemovedCellStopsDraining()
    {
        var map = await CreateTestMap();
        var silicon = await SpawnAtPosition(SiliconWithCell, map.GridCoords);
        await RunTicksSync(5);

        EntityUid? cell = null;
        await Server.WaitAssertion(() =>
        {
            cell = _slots.GetItemOrNull(silicon, CellSlot);
            Assert.That(cell, Is.Not.Null, "The silicon has no cell.");
            Assert.That(SComp<BatteryComponent>(cell!.Value).ChargeRate, Is.EqualTo(-4f).Within(0.001f));
            Assert.That(_slots.TryEject(silicon, CellSlot, null, out _));
        });
        await RunTicksSync(2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(SComp<BatteryComponent>(cell!.Value).ChargeRate, Is.Zero, "The removed cell still drains.");
            Assert.That(SEntMan.HasComponent<SiliconDrainedBatteryComponent>(cell.Value), Is.False);
        }
    }
}
