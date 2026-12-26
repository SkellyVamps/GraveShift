// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Explosion.EntitySystems;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.CCVar;
using Content.Shared.Coordinates;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Maps;
using Content.Shared.Power.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._GraveShift.Power;

/// <summary>
/// Removing a device with a network battery must never leave its freed battery id in a power network, whichever
/// way the device goes away. A stale id makes the power solver throw in the middle of a server tick.
/// </summary>
[TestFixture]
[TestOf(typeof(PowerNetSystem))]
public sealed class PowerNetBatteryRemovalTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Dirty = true };

    private enum Removal
    {
        Delete,
        QueueDelete,
        Damage,
    }

    private static readonly string[] ExplosionTargets = ["APCBasic", "SMESBasic", "SubstationBasic"];

    private static readonly ProtoId<DamageTypePrototype> StructuralDamage = "Structural";

    [Test]
    [Description("Every prototype with a network battery, removed in each way, with and without node group updates paused.")]
    public async Task RemovingBatteryLeavesNoStaleId()
    {
        var server = Server;
        var entMan = server.EntMan;
        var protoMan = server.ProtoMan;
        var compFactory = entMan.ComponentFactory;
        var power = entMan.System<PowerNetSystem>();
        var nodeGroups = entMan.System<NodeGroupSystem>();
        var damageable = entMan.System<DamageableSystem>();

        var prototypes = protoMan.EnumeratePrototypes<EntityPrototype>()
            .Where(p => !p.Abstract && p.TryComp<PowerNetworkBatteryComponent>(out _, compFactory))
            .Select(p => p.ID)
            .OrderBy(id => id)
            .ToList();

        Assert.That(prototypes, Is.Not.Empty);

        var map = await Pair.CreateTestMap();
        var index = 0;
        var probe = entMan.System<PowerSolverProbeSystem>();
        await server.WaitPost(() => probe.Begin());

        foreach (var proto in prototypes)
        {
            foreach (var removal in Enum.GetValues<Removal>())
            {
                foreach (var paused in new[] { false, true })
                {
                    var target = EntityUid.Invalid;
                    var grid = EntityUid.Invalid;
                    var offset = new Vector2(30 * (index % 40), 30 * (1 + index / 40));
                    index++;

                    probe.Label = $"{proto}, built";
                    await server.WaitPost(() =>
                    {
                        (grid, target) = Build(server, map.MapId, offset, proto);
                    });

                    await server.WaitRunTicks(3);

                    probe.Label = $"{proto}, {removal}, node group updates {(paused ? "paused" : "running")}";
                    await server.WaitPost(() =>
                    {
                        if (!entMan.EntityExists(target))
                            return;

                        // What an explosion that is still being processed does to the node group system.
                        nodeGroups.PauseUpdating = paused;

                        switch (removal)
                        {
                            case Removal.Delete:
                                entMan.DeleteEntity(target);
                                break;
                            case Removal.QueueDelete:
                                entMan.QueueDeleteEntity(target);
                                break;
                            case Removal.Damage:
                                if (!entMan.HasComponent<DamageableComponent>(target))
                                    break;

                                var damage = new DamageSpecifier(protoMan.Index(StructuralDamage), 100000);
                                damageable.TryChangeDamage(target, damage, ignoreResistances: true);
                                break;
                        }
                    });

                    await server.WaitRunTicks(4);

                    probe.Label = $"{proto}, cleanup";
                    await server.WaitPost(() =>
                    {
                        nodeGroups.PauseUpdating = false;
                        entMan.DeleteEntity(grid);
                    });

                    await server.WaitRunTicks(2);
                }
            }
        }

        await server.WaitPost(() =>
        {
            probe.End();
            power.Validate();
        });

        Assert.That(probe.Problems, Is.Empty, string.Join('\n', probe.Problems));
    }

    [Test]
    [TestCaseSource(nameof(ExplosionTargets))]
    [Description("An explosion spread over several ticks pauses node group updates while it destroys the device and "
        + "the APC next to it. The three cases only move the epicentre; the APC is what used to leave a stale id.")]
    public async Task ExplosionLeavesNoStaleId(string proto)
    {
        var server = Server;
        var entMan = server.EntMan;
        var power = entMan.System<PowerNetSystem>();
        var explosions = entMan.System<ExplosionSystem>();
        var xform = entMan.System<SharedTransformSystem>();

        var tilesPerTick = server.CfgMan.GetCVar(CCVars.ExplosionTilesPerTick);
        var map = await Pair.CreateTestMap();
        var target = EntityUid.Invalid;
        var probe = entMan.System<PowerSolverProbeSystem>();

        await server.WaitPost(() =>
        {
            probe.Begin();
            probe.Label = $"{proto}, built";

            // Keep the explosion going for several ticks, as a large one or a slow machine does.
            server.CfgMan.SetCVar(CCVars.ExplosionTilesPerTick, 1);
            (_, target) = Build(server, map.MapId, new Vector2(30, 30), proto);
        });

        await server.WaitRunTicks(5);

        probe.Label = $"{proto}, explosion";
        await server.WaitPost(() =>
        {
            explosions.QueueExplosion(xform.GetMapCoordinates(target), "Default", 2000, 5, 100, null, addLog: false);
        });

        try
        {
            await server.WaitRunTicks(150);
        }
        finally
        {
            await server.WaitPost(() =>
            {
                probe.End();
                server.CfgMan.SetCVar(CCVars.ExplosionTilesPerTick, tilesPerTick);
            });
        }

        Assert.That(entMan.EntityExists(target), Is.False, "The explosion did not destroy the device, so this proved nothing.");
        Assert.That(probe.Problems, Is.Empty, string.Join('\n', probe.Problems));
        await server.WaitPost(() => power.Validate());
    }

    [Test]
    [TestCaseSource(nameof(ExplosionTargets))]
    [Description("Only the network battery component is taken off a live device, whose connectors stay on their nets.")]
    public async Task RemovingOnlyBatteryComponentLeavesNoStaleId(string proto)
    {
        var server = Server;
        var entMan = server.EntMan;
        var power = entMan.System<PowerNetSystem>();
        var probe = entMan.System<PowerSolverProbeSystem>();
        var map = await Pair.CreateTestMap();
        var index = 0;

        await server.WaitPost(() => probe.Begin());

        try
        {
            foreach (var deferred in new[] { false, true })
            {
                var target = EntityUid.Invalid;
                var grid = EntityUid.Invalid;
                var offset = new Vector2(30 * ++index, 30);

                probe.Label = $"{proto}, built";
                await server.WaitPost(() =>
                {
                    (grid, target) = Build(server, map.MapId, offset, proto);
                });

                await server.WaitRunTicks(5);

                probe.Label = $"{proto}, battery component removed ({(deferred ? "deferred" : "at once")})";
                await server.WaitPost(() =>
                {
                    if (deferred)
                        entMan.RemoveComponentDeferred<PowerNetworkBatteryComponent>(target);
                    else
                        entMan.RemoveComponent<PowerNetworkBatteryComponent>(target);
                });

                await server.WaitRunTicks(4);

                // Extending the cables remakes the node groups, so every net of the device is reconnected.
                probe.Label = $"{proto}, nets reconnected after the removal";
                await server.WaitPost(() =>
                {
                    entMan.SpawnAttachedTo("CableHV", grid.ToCoordinates(6, 2));
                    entMan.SpawnAttachedTo("CableMV", grid.ToCoordinates(6, 2));
                    entMan.SpawnAttachedTo("CableApcExtension", grid.ToCoordinates(6, 2));
                });

                await server.WaitRunTicks(4);

                Assert.That(entMan.EntityExists(target), "The device itself must still be there.");
                Assert.That(entMan.HasComponent<PowerNetworkBatteryComponent>(target), Is.False);

                probe.Label = $"{proto}, cleanup";
                await server.WaitPost(() => entMan.DeleteEntity(grid));
                await server.WaitRunTicks(2);
            }
        }
        finally
        {
            await server.WaitPost(() => probe.End());
        }

        Assert.That(probe.Problems, Is.Empty, string.Join('\n', probe.Problems));
        await server.WaitPost(() => power.Validate());
    }

    /// <summary>
    /// A small grid with a high, medium and low voltage cable run, a neighbouring substation, APC and powered
    /// light so the nets carry more than the device under test, and that device in the middle.
    /// </summary>
    private static (EntityUid Grid, EntityUid Target) Build(
        RobustIntegrationTest.ServerIntegrationInstance server,
        MapId mapId,
        Vector2 offset,
        string proto)
    {
        var entMan = server.EntMan;
        var mapSys = entMan.System<SharedMapSystem>();
        var xform = entMan.System<SharedTransformSystem>();
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();

        var grid = mapSys.CreateGridEntity(mapId);
        xform.SetWorldPosition(grid.Owner, offset);

        var tile = new Tile(tileDefs["Plating"].TileId);
        for (var x = 0; x < 7; x++)
        {
            for (var y = 0; y < 5; y++)
            {
                mapSys.SetTile(grid, new Vector2i(x, y), tile);
            }
        }

        for (var x = 1; x < 6; x++)
        {
            entMan.SpawnAttachedTo("CableHV", grid.Owner.ToCoordinates(x, 2));
            entMan.SpawnAttachedTo("CableMV", grid.Owner.ToCoordinates(x, 2));
            entMan.SpawnAttachedTo("CableApcExtension", grid.Owner.ToCoordinates(x, 2));
        }

        entMan.SpawnAttachedTo("SubstationBasic", grid.Owner.ToCoordinates(1, 2));
        entMan.SpawnAttachedTo("APCBasic", grid.Owner.ToCoordinates(5, 2));
        entMan.SpawnAttachedTo("PoweredSmallLight", grid.Owner.ToCoordinates(4, 3));

        var target = entMan.SpawnAttachedTo(proto, grid.Owner.ToCoordinates(3, 2));
        return (grid.Owner, target);
    }
}
