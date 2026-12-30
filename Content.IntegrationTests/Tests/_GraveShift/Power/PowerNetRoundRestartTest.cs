// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server.Explosion.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Maps;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared.APC;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._GraveShift.Power;

/// <summary>
/// Restarting the round from the development map into a forced station map, with explosions under way on both,
/// must never hand the power solver a network that lists a freed battery, load or supply.
/// </summary>
[TestFixture]
[TestOf(typeof(PowerNetSystem))]
public sealed class PowerNetRoundRestartTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Dirty = true, DummyTicker = false };

    [Test]
    public async Task RestartIntoForcedMapWithExplosions()
    {
        var server = Server;
        var entMan = server.EntMan;
        var cfg = server.CfgMan;
        var ticker = entMan.System<ServerGameTicker>();
        var power = entMan.System<PowerNetSystem>();
        var explosions = entMan.System<ExplosionSystem>();
        var xform = entMan.System<SharedTransformSystem>();
        var probe = entMan.System<PowerSolverProbeSystem>();
        var gameMaps = server.ResolveDependency<IGameMapManager>();

        var forcedMap = cfg.GetCVar(CCVars.GameMap);
        var tilesPerTick = cfg.GetCVar(CCVars.ExplosionTilesPerTick);

        try
        {
            await server.WaitPost(() =>
            {
                probe.Begin();
                probe.Label = "round on Dev";

                // Keep explosions going for several ticks, as a large one or a slow machine does.
                cfg.SetCVar(CCVars.ExplosionTilesPerTick, 1);

                // What the forcemap command does.
                cfg.SetCVar(CCVars.GameMap, "Dev");
                ticker.RestartRound();
            });

            await server.WaitRunTicks(60);
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            await server.WaitAssertion(() => AssertLoaded(entMan, gameMaps, "Dev", "Dev"));

            probe.Label = "explosions on Dev";
            var exploded = 0;
            await server.WaitPost(() => exploded = Explode(entMan, explosions, xform, 3));
            Assert.That(exploded, Is.GreaterThan(0), "Found nothing with a network battery on the Dev map.");

            // Restart while those explosions are still being processed.
            await server.WaitRunTicks(5);

            probe.Label = "restart into Sushi";
            await server.WaitPost(() =>
            {
                cfg.SetCVar(CCVars.GameMap, "Sushi");
                ticker.RestartRound();
            });

            await server.WaitRunTicks(300);
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            await server.WaitAssertion(() => AssertLoaded(entMan, gameMaps, "Sushi", "Sushi Station"));

            probe.Label = "explosions on Sushi";
            await server.WaitPost(() => exploded = Explode(entMan, explosions, xform, 4));
            Assert.That(exploded, Is.GreaterThan(0), "Found nothing with a network battery on Sushi.");

            await server.WaitRunTicks(600);
        }
        finally
        {
            await server.WaitPost(() =>
            {
                probe.End();
                cfg.SetCVar(CCVars.GameMap, forcedMap);
                cfg.SetCVar(CCVars.ExplosionTilesPerTick, tilesPerTick);
            });
        }

        Assert.That(probe.Problems, Is.Empty, string.Join('\n', probe.Problems));
        await server.WaitPost(() => power.Validate());
    }

    /// <summary>
    /// The round must really be running on the map the test asked for, not on a fallback.
    /// </summary>
    private static void AssertLoaded(IEntityManager entMan, IGameMapManager gameMaps, string mapId, string stationName)
    {
        Assert.That(gameMaps.GetSelectedMap()?.ID, Is.EqualTo(mapId));

        var names = new List<string>();
        var query = entMan.EntityQueryEnumerator<StationDataComponent, MetaDataComponent>();
        while (query.MoveNext(out _, out _, out var meta))
        {
            names.Add(meta.EntityName);
        }

        Assert.That(names, Has.Count.EqualTo(1), $"Stations: {string.Join(", ", names)}");
        Assert.That(names[0], Does.Contain(stationName));
    }

    /// <summary>
    /// Queues an explosion on up to <paramref name="perKind"/> APCs and as many other devices with a network
    /// battery (SMES, substations and the like).
    /// </summary>
    private static int Explode(IEntityManager entMan, ExplosionSystem explosions, SharedTransformSystem xform, int perKind)
    {
        var apcs = new List<MapCoordinates>();
        var others = new List<MapCoordinates>();

        var query = entMan.EntityQueryEnumerator<PowerNetworkBatteryComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var transform))
        {
            if (transform.GridUid == null || !transform.Anchored)
                continue;

            var list = entMan.HasComponent<ApcComponent>(uid) ? apcs : others;
            if (list.Count < perKind)
                list.Add(xform.GetMapCoordinates(uid, transform));
        }

        apcs.AddRange(others);
        foreach (var coordinates in apcs)
        {
            explosions.QueueExplosion(coordinates, "Default", 300, 5, 60, null, addLog: false);
        }

        return apcs.Count;
    }
}
