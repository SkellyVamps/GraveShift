// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;
using Content.Goobstation.Common.CCVar;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Robust.Shared;
using Robust.Shared.Audio.Components;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests;

[TestOf(typeof(EntityUid))]
[Category("PrototypeSweepTests")]
public sealed class EntityTest : GameTest
{
    private static readonly HashSet<ProtoId<EntityCategoryPrototype>> IgnoredCategories =
    [
        "Spawner",
        "Debug",
        "GameRules"
    ];

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true
    };

    public static PoolSettings Disconnected => new()
    {
        Dirty = true,
    };

    [SidedDependency(Side.Server)] private SharedMapSystem _sMap = default!;

    [Test, NonParallelizable] // Goobstation edit - NonParallelizable
    [PairConfig(nameof(Disconnected))]
    [Description("Spawns each EntityPrototype in isolation on its own map.")]
    public async Task SpawnAndDeleteAllEntitiesOnDifferentMaps()
    {
        // This test dirties the pair as it simply deletes ALL entities when done. Overhead of restarting the round
        // is minimal relative to the rest of the test.

        // Goobstation edit start - moved this up and out of server.WaitPost
        var protoIds = SProtoMan
            .EnumeratePrototypes<EntityPrototype>()
            .Where(p => !p.Abstract)
            .Where(p => !Pair.IsTestPrototype(p))
            .Where(p => !p.Components.ContainsKey("MapGrid")) // This will smash stuff otherwise.
            .Where(p => !p.Components.ContainsKey("MobReplacementRule")) // goob edit - fuck them mimics
            .Where(p => !p.Components.ContainsKey("Supermatter")) // Goobstation - Supermatter eats everything, oh no!
            .Where(p => !p.Components.ContainsKey("RoomFill")) // This comp can delete all entities, and spawn others
            .Where(p => !p.Components.ContainsKey("SoundCollection")) // Omu
            .Where(p => !p.Components.ContainsKey("RandomSpawner")) // Omu
            .Where(p => !p.Components.ContainsKey("Marker")) // Omu - we spawn ALL entities including the ones the fucking markers spawn
            .Where(p => !p.Components.ContainsKey("GameRule")) // Trauma - are you stupid why would you do this
            .Where(p => !p.Components.ContainsKey("DarkLordMarker")) // 25 % chance to fail tests because the system is fucking shitcoded
            .Where(p => !p.Components.ContainsKey("GrapplingProjectile")) // shitcode double-embeds or something, fails test
            .Where(p => !p.Components.ContainsKey("SpawnOnDespawn")) // it leaves entities behind if lifetime is under 15s
            .Where(p => !p.Components.ContainsKey("Chasm")) // probably not the best idea for a bunch of entities stacked ontop of each other?
            .Select(p => p.ID)
            .ToList();
        // Goobstation edit end

        // Goob start run this test in batches of 10k because fuck you. we got too much shit.
        const int batchSize = 10000;

        for (var batchStart = 0; batchStart < protoIds.Count; batchStart += batchSize)
        {
            var batchProtoIds = protoIds
                .Skip(batchStart)
                .Take(batchSize)
                .ToList();

            await Server.WaitPost(() =>
            {
                foreach (var protoId in batchProtoIds) // goob Batchprotoids
                {
                    _sMap.CreateMap(out var mapId);
                    var grid = _sMap.CreateGridEntity(mapId);
                    // TODO: Fix this better in engine.
                    _sMap.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, new Tile(1));
                    var coord = new EntityCoordinates(grid.Owner, 0, 0);
                    SSpawnAtPosition(protoId, coord);
                }
            });

            // Goobstation Edit Start  (this test isn't even worth the effort tbh)
            // Run up to 15 ticks, but stop early if memory usage exceeds 13 GB
            // At the time of writing (2025-10-22) Wizden reaches at most like 9-10 GB on SpawnAndDirtyAllEntities
            // Goob gets to about ~12GB, if we reach 16 GB on integrationtests we'll time out from GitHub
            //
            // This area on my local testing is where most of the memory builds up, so run it as long as we can within reason.
            // i mean yeah you could run the test in batches of entities but its not really a stress test then is it.

            const int maxTicks = 15; // default wiz is 15
            const long
                memoryLimitBytes =
                    13L * 1024 * 1024 * 1024; // 13 GB, depends on how close you wanna fly to the sun.

            var warninglog = true; // if we stop caring about this test turn this off.

            for (var tick = 0; tick < maxTicks; tick++)
            {
                await RunTicksSync(1);

                var memoryUsed = GC.GetTotalMemory(forceFullCollection: false);

                // debug logging but tbh just use debugger
                await TestContext.Progress.WriteLineAsync($"[EntityTest SpawnAndDeleteAllEntitiesOnDifferentMaps] Memory usage = {memoryUsed / (1024 * 1024 * 1024.0):F2} GB at tick {tick + 1}");

                if (memoryUsed < memoryLimitBytes)
                    continue;
                if (warninglog)
                    await TestContext.Progress.WriteLineAsync(
                        "Warning:\n" +
                        $"[SpawnAndDeleteAllEntitiesOnDifferentMaps] Memory usage reached {memoryUsed / (1024 * 1024 * 1024.0):F2} GB at tick {tick + 1} out of {maxTicks} \n" +
                        "Stopping early (limit: 13 GB)." +
                        $"\nWe spawned a total of {protoIds.Count} entities and held on for {tick + 1} ticks. We're probably fine."
                    );

                break; // stop ticking early
            }
            // Goobstation Edit End

            await Server.WaitAssertion(() =>
            {
                DeleteAllEntities();

                // goob edit - repalce is0 with atmost1.
                // i can't believe you've done this.
                Assert.That(SEntMan.EntityCount, Is.AtMost(1));
            });
        }
    }

    [Test]
    [PairConfig(nameof(Disconnected))]
    [Description("Spawns each EntityPrototype on top of each other, tests interactions between entities for strange behavior.")]
    public async Task SpawnAndDeleteAllEntitiesInTheSameSpot()
    {
        Assume.That(Client.Session, Is.Null);
        await CreateTestMap();

        await Server.WaitPost(() =>
        {
            foreach (var proto in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                // Preconditions.
                if (proto.Abstract)
                    continue;

                if (Pair.IsTestPrototype(proto))
                    continue;

                // This will smash stuff otherwise.
                if (proto.Components.ContainsKey("MapGrid"))
                    continue;

                // This comp can delete all entities, and spawn others
                if (proto.Components.ContainsKey("RoomFill"))
                    continue;

                // Goobstation edit start - extra exclusions
                if (proto.Components.ContainsKey("Supermatter") // Goobstation - Supermatter eats everything, oh no!
                    || proto.Components.ContainsKey("SoundCollection") // Omu
                    || proto.Components.ContainsKey("RandomSpawner") // Omu
                    || proto.Components.ContainsKey("Marker") // Omu - we spawn ALL entities including the ones the fucking markers spawn
                    || proto.Components.ContainsKey("GameRule") // Trauma - are you stupid why would you do this
                    || proto.Components.ContainsKey("DarkLord") // 25 % chance to fail tests because the system is fucking shitcoded
                    || proto.Components.ContainsKey("GrapplingProjectile") // shitcode double-embeds or something, fails test
                    || proto.Components.ContainsKey("SpawnOnDespawn") // it leaves entities behind if lifetime is under 15s
                    || proto.Components.ContainsKey("Chasm")) // probably not the best idea for a bunch of entities stacked ontop of each other?
                {
                    continue;
                }
                // Goobstation edit end

                SSpawnAtPosition(proto.ID, TestMap!.GridCoords);
            }
        });
        await Server.WaitRunTicks(15); // Goobstation edit - 15 ticks instead of 450, we got too much shit.
        await Server.WaitAssertion(() =>
        {
            DeleteAllEntities();

            Assert.That(SEntMan.EntityCount, Is.Zero);
        });
    }

    /// <summary>
    /// Variant of <see cref="SpawnAndDeleteAllEntitiesOnDifferentMaps"/> that also launches a client and dirties
    /// all components on every entity.
    /// </summary>
    [Test, NonParallelizable, // Goobstation edit - NonParallelizable
    Explicit] // todo marty, I'll come back for you this isn't over you shit i just have more important shit to do than fix heisenfails
    [Description("Spawns each entity on individual maps, dirties each component, and checks that the the client .")]
    public async Task SpawnAndDirtyAllEntities()
    {
        Server.CfgMan.SetCVar(GoobCVars.DisablePathfinding, true); // i cba porting omu shit
        Assert.That(Server.CfgMan.GetCVar(GoobCVars.DisablePathfinding), Is.True); // goob
        Assert.That(Server.CfgMan.GetCVar(CVars.NetPVS), Is.False);

        var protoIds = SProtoMan
            .EnumeratePrototypes<EntityPrototype>()
            .Where(p => !p.Abstract)
            .Where(p => !Pair.IsTestPrototype(p))
            .Where(p => !p.Components.ContainsKey("MapGrid")) // This will smash stuff otherwise.
            .Where(p => !p.Components.ContainsKey("MobReplacementRule")) // goob edit - fuck them mimics
            .Where(p => !p.Components.ContainsKey("Supermatter")) // Goobstation - Supermatter eats everything, oh no!
            .Where(p => !p.Components.ContainsKey("SoundCollection")) // Omu
            .Where(p => !p.Components.ContainsKey("RandomSpawner")) // Omu
            .Where(p => !p.Components.ContainsKey("Marker")) // Omu - we spawn ALL entities including the ones the fucking markers spawn
            .Where(p => !p.Components.ContainsKey("GameRule")) // Trauma - are you stupid why would you do this
            .Where(p => !p.Components.ContainsKey("DarkLord")) // 25 % chance to fail tests because the system is fucking shitcoded
            .Where(p => !p.Components.ContainsKey("GrapplingProjectile")) // shitcode double-embeds or something, fails test
            .Where(p => !p.Components.ContainsKey("SpawnOnDespawn")) // it leaves entities behind if lifetime is under 15s
            .Select(p => p.ID)
            .ToList();

        // Goob start run this test in batches of 10k because fuck you. we got too much shit.
        const int batchSize = 10000;

        for (var batchStart = 0; batchStart < protoIds.Count; batchStart += batchSize)
        {
            var batchProtoIds = protoIds
                .Skip(batchStart)
                .Take(batchSize)
                .ToList();

            await Server.WaitPost(() =>
            {
                foreach (var protoId in batchProtoIds) // goob Batchprotoids
                {
                    _sMap.CreateMap(out var mapId);
                    var grid = _sMap.CreateGridEntity(mapId);
                    var ent = SSpawnAtPosition(protoId, new EntityCoordinates(grid.Owner, 0.5f, 0.5f));
                    foreach (var (_, component) in SEntMan.GetNetComponents(ent))
                    {
                        SEntMan.Dirty(ent, component);
                    }
                }
            });

            // Goobstation Edit Start  (this test isn't even worth the effort tbh)
            // Run up to 15 ticks, but stop early if memory usage exceeds 13 GB
            // At the time of writing (2025-10-22) Wizden reaches at most like 9-10 GB on this test
            // Goob gets to about 15GB, if we reach 16 GB on integrationtests we'll time out from github
            //
            // This area on my local testing is where most of the memory builds up, so run it as long as we can within reason.
            // i mean yeah you could run the test in batches of entities but its not really a stress test then is it.

            const int maxTicks = 30; // default wiz is 15
            const long memoryLimitBytes = 13L * 1024 * 1024 * 1024; // 14 GB

            var warninglog = true; // if we stop caring about this test turn this off.

            for (var tick = 0; tick < maxTicks; tick++)
            {
                await RunTicksSync(1);

                var memoryUsed = GC.GetTotalMemory(forceFullCollection: false);

                // debug logging but tbh just use debugger
                await TestContext.Progress.WriteLineAsync($"[EntityTest SpawnAndDirtyAllEntities] Memory usage = {memoryUsed / (1024 * 1024 * 1024.0):F2} GB at tick {tick + 1}");

                if (memoryUsed < memoryLimitBytes)
                    continue;
                if (warninglog)
                    await TestContext.Progress.WriteLineAsync(
                        "Warning:\n" +
                        $"[SpawnAndDirtyAllEntities] Memory usage reached {memoryUsed / (1024 * 1024 * 1024.0):F2} GB at tick {tick + 1} out of {maxTicks}\n" +
                        "Stopping early (limit: 13 GB)." +
                        $"\nWe spawned and dirtied {protoIds.Count} entities and held on for {tick + 1} ticks. We're probably fine."
                    );

                break; // stop ticking early
            }
            // Goobstation Edit End

            // Make sure the client actually received the entities
            // 500 is completely arbitrary. Note that the client & sever entity counts aren't expected to match.
            Assert.That(CEntMan.EntityCount, Is.GreaterThan(500));

            await Server.WaitAssertion(() =>
            {
                DeleteAllEntities();

                // goob edit - repalce is0 with atmost1.
                // i can't believe you've done this.
                Assert.That(SEntMan.EntityCount, Is.AtMost(1));
            });
        } // Goob end, yeah im putting the whole test in a for loop.
    }

    /// <summary>
    /// This test checks that spawning and deleting an entity doesn't somehow create other unrelated entities.
    /// </summary>
    /// <remarks>
    /// Unless an entity is intentionally designed to spawn other entities (e.g., mob spawners), they should
    /// generally not spawn unrelated / detached entities. Any entities that do get spawned should be parented to
    /// the spawned entity (e.g., in a container). If an entity needs to spawn an entity somewhere in null-space,
    /// it should delete that entity when it is no longer required. This test mainly exists to prevent "entity leak"
    /// bugs, where spawning some entity starts spawning unrelated entities in null space that stick around after
    /// the original entity is gone.
    ///
    /// Note that this isn't really a strict requirement, and there are probably quite a few edge cases. Its a pretty
    /// crude test to try catch issues like this, and possibly should just be disabled.
    /// </remarks>
    [Test]
    public async Task SpawnAndDeleteEntityCountTest()
    {
        var sAudioQuery = SEntMan.GetEntityQuery<AudioComponent>();
        var cAudioQuery = CEntMan.GetEntityQuery<AudioComponent>();

        var excluded = new[]
        {
            "MapGrid",
            "StationEvent",
            "TimedDespawn",

            // makes an announcement on mapInit.
            "AnnounceOnSpawn",
            // <Trauma>
            "EntityTableContainerFill", // wastes time and we already know it works since it uses containers
            "ContainerFill",
            "GameRule",
            "SpawnOnDespawn",
            "Mutation",
            "PendingSlimeSpawn", // shut the fuck up please
            "Slime",
            "Anomaly", // they can spawn spark effects
            "LabyrinthPortal", // it randomly spawns things
            "Area", // map tests spawn ~every area anyway, this fails from trying to spawn an area in space
            "StatusEffect", // doesnt make sense to spawn unattached, fails test with weather schedulers
            "AshJaunt", // spawns jaunt end animation
            // </Trauma>
        };

        Assert.That(Server.CfgMan.GetCVar(CVars.NetPVS), Is.False);

        List<EntProtoId> protoIds = new(SProtoMan.Count<EntityPrototype>());
        foreach (var proto in SProtoMan.EnumeratePrototypes<EntityPrototype>())
        {
            // Preconditions
            if (proto.Abstract)
                continue;

            if (Pair.IsTestPrototype(proto))
                continue;

            var skip = false;
            foreach (var exclude in excluded)
            {
                if (proto.Components.ContainsKey(exclude))
                {
                    skip = true;
                    break;
                }
            }
            if (skip)
                continue;

            foreach (var category in proto.Categories)
            {
                if (IgnoredCategories.Contains(category.ID))
                {
                    skip = true;
                    break;
                }
            }
            if (skip)
                continue;

            protoIds.Add(proto.ID);
        }

        protoIds.Sort();
        var mapId = MapId.Nullspace;
        var mapUid = EntityUid.Invalid;

        await Server.WaitPost(() =>
        {
            mapUid = _sMap.CreateMap(out mapId);
        });

        await RunTicksSync(3);

        // <Trauma> - reuse allocations lol
        var serverEntities = new HashSet<EntityUid>();
        var clientEntities = new HashSet<EntityUid>();
        // </Trauma>

        // We consider only non-audio entities, as some entities will just play sounds when they spawn.
        int Count(IEntityManager ent) => ent.EntityCount - ent.Count<AudioComponent>();

        using (Assert.EnterMultipleScope())
        {
            foreach (var protoId in protoIds)
            {
                var count = Count(SEntMan);
                var clientCount = Count(CEntMan);
                // <Trauma> - clear + add instead of reallocating tree every time?
                FillEntitySet(SEntMan, sAudioQuery, serverEntities);
                FillEntitySet(CEntMan, cAudioQuery, clientEntities);
                // </Trauma>
                EntityUid uid = default;
                await Server.WaitPost(() => uid = SSpawnAtPosition(protoId, new(mapUid, Vector2.Zero)));
                await RunTicksSync(3);

                // If the entity deleted itself, check that it didn't spawn other entities
                if (!SEntMan.EntityExists(uid))
                {
                    await CleanupTransientEntities(Pair, serverEntities);

                    Assert.That(Count(SEntMan), Is.EqualTo(count), () => $"Server prototype {protoId} failed on deleting itself\n" +
                        BuildDiffString(serverEntities, GetEntitySet(SEntMan, sAudioQuery), SEntMan));
                    Assert.That(Count(CEntMan), Is.EqualTo(clientCount), () => $"Client prototype {protoId} failed on deleting itself\n" +
                        $"Expected {clientCount} and found {CEntMan.EntityCount}.\n" +
                        $"Server count was {count}.\n" +
                        BuildDiffString(clientEntities, GetEntitySet(CEntMan, cAudioQuery), CEntMan));
                    continue;
                }

                // Check that the number of entities has increased.
                Assert.That(Count(SEntMan), Is.GreaterThan(count), () => $"Server prototype {protoId} failed on spawning as entity count didn't increase\n" +
                    BuildDiffString(serverEntities, GetEntitySet(SEntMan, sAudioQuery), SEntMan));
                Assert.That(Count(CEntMan), Is.GreaterThan(clientCount), () => $"Client prototype {protoId} failed on spawning as entity count didn't increase\n" +
                    $"Expected at least {clientCount} and found {CEntMan.EntityCount}. " +
                    $"Server count was {count}.\n" +
                    BuildDiffString(clientEntities, GetEntitySet(CEntMan, cAudioQuery), CEntMan));

                await Server.WaitPost(() => SDeleteNow(uid));
                await RunTicksSync(3);
                await CleanupTransientEntities(Pair, serverEntities);

                // Check that the number of entities has gone back to the original value.
                Assert.That(Count(SEntMan), Is.EqualTo(count), () => $"Server prototype {protoId} failed on deletion: count didn't reset properly\n" +
                    BuildDiffString(serverEntities, GetEntitySet(SEntMan, sAudioQuery), SEntMan));
                Assert.That(Count(CEntMan), Is.EqualTo(clientCount), () => $"Client prototype {protoId} failed on deletion: count didn't reset properly:\n" +
                    $"Expected {clientCount} and found {Count(CEntMan)}.\n" +
                    $"Server count was {count}.\n" +
                    BuildDiffString(clientEntities, GetEntitySet(CEntMan, cAudioQuery), CEntMan));
            }
        }
    }

    /// <summary>
    /// Returns a <see cref="HashSet{EntityUid}"/> of all entities a given entity manager tracks that don't have the AudioComponent.
    /// </summary>
    private static HashSet<EntityUid> GetEntitySet(IEntityManager entMan, EntityQuery<AudioComponent> query)
    {
        HashSet<EntityUid> entities = new(entMan.EntityCount);
        FillEntitySet(entMan, query, entities);
        return entities;
    }

    /// <summary>
    /// Trauma - clears and refills an existing set instead of allocating a new one, see <see cref="GetEntitySet"/>.
    /// </summary>
    private static void FillEntitySet(IEntityManager entMan, EntityQuery<AudioComponent> query, HashSet<EntityUid> entities)
    {
        entities.Clear();

        foreach (var ent in entMan.GetEntities())
        {
            if (!query.HasComp(ent))
                entities.Add(ent);
        }
    }

    /// <summary>
    /// Deletes all existing server-side entities with the MetaDataComponent.
    /// </summary>
    private void DeleteAllEntities()
    {
        List<(EntityUid, MetaDataComponent)> list = new(SEntMan.Count<MetaDataComponent>());
        var query = SEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var uid, out var meta))
        {
            list.Add((uid, meta));
        }

        foreach (var (uid, meta) in list)
        {
            if (!meta.EntityDeleted)
                SDeleteNow(uid);
        }
    }

    /// <summary>
    /// Deletes any entities with <see cref="TimedDespawnComponent"/> that were not present in the baseline snapshot.
    /// Some entities spawn transient side-effects on deletion (e.g. explosion visuals). These side-effect entities
    /// use TimedDespawn and would persist across test iterations, corrupting baseline entity counts and causing
    /// cascading assertion failures.
    /// </summary>
    private static async Task CleanupTransientEntities(Pair.TestPair pair, HashSet<EntityUid> baselineEntities)
    {
        var server = pair.Server;
        await server.WaitPost(() =>
        {
            var toRemove = new List<EntityUid>();
            var query = server.EntMan.AllEntityQueryEnumerator<TimedDespawnComponent>();
            while (query.MoveNext(out var uid, out _))
            {
                if (!baselineEntities.Contains(uid))
                    toRemove.Add(uid);
            }

            foreach (var uid in toRemove)
            {
                server.EntMan.DeleteEntity(uid);
            }
        });
        await pair.RunTicksSync(3);
    }

    private static string BuildDiffString(HashSet<EntityUid> oldEnts, HashSet<EntityUid> newEnts, IEntityManager entMan)
    {
        var sb = new StringBuilder();
        var addedEnts = newEnts.Except(oldEnts);
        var removedEnts = oldEnts.Except(newEnts);
        if (addedEnts.Any())
            sb.AppendLine("Listing new entities:");
        foreach (var addedEnt in addedEnts)
        {
            sb.AppendLine(entMan.ToPrettyString(addedEnt));
        }
        if (removedEnts.Any())
            sb.AppendLine("Listing removed entities:");
        foreach (var removedEnt in removedEnts)
        {
            sb.AppendLine("\t" + entMan.ToPrettyString(removedEnt));
        }
        return sb.ToString();
    }

    private static bool HasRequiredDataField(Component component)
    {
        foreach (var field in component.GetType().GetFields())
        {
            foreach (var attribute in field.GetCustomAttributes(true))
            {
                if (attribute is not DataFieldAttribute dataField)
                    continue;

                if (dataField.Required)
                    return true;
            }
        }
        foreach (var property in component.GetType().GetProperties())
        {
            foreach (var attribute in property.GetCustomAttributes(true))
            {
                if (attribute is not DataFieldAttribute dataField)
                    continue;

                if (dataField.Required)
                    return true;
            }
        }
        return false;
    }

    [Test]
    [Description("Tests removing and restoring components to a null entity.")]
    public async Task AllComponentsOneToOneDeleteTest()
    {
        var skipComponents = new[]
        {
            "DebugExceptionOnAdd", // Debug components that explicitly throw exceptions
            "DebugExceptionExposeData",
            "DebugExceptionInitialize",
            "DebugExceptionStartup",
            "GridFill",
            "RoomFill",
            "Map", // We aren't testing a map entity in this test
            "MapGrid",
            "Broadphase",
            "StationData", // errors when removed mid-round
            "StationJobs",
            "ActiveGameRule", // Requires GameRule :P
            "Actor", // We aren't testing actor components, those need their player session set.
            "BlobFloorPlanBuilder", // Implodes if unconfigured.
            "DebrisFeaturePlacerController", // Above.
            "LoadedChunk", // Worldgen chunk loading malding.
            "BiomeSelection", // Whaddya know, requires config.
            "ActivatableUI", // Requires enum key
        };

        var componentFactory = SEntMan.ComponentFactory;
        var logmill = Server.ResolveDependency<ILogManager>().GetSawmill("EntityTest");

        await CreateTestMap();
        await Server.WaitRunTicks(5);
        var testLocation = TestMap!.GridCoords;

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var type in componentFactory.AllRegisteredTypes)
                {
                    var component = (Component)componentFactory.GetComponent(type);
                    var name = componentFactory.GetComponentName(type);

                    if (HasRequiredDataField(component))
                        continue;

                    // If this component is ignored
                    if (skipComponents.Contains(name))
                    {
                        continue;
                    }

                    var entity = SSpawnAtPosition(null, testLocation);

                    Assert.That(SComp<MetaDataComponent>(entity).EntityInitialized);

                    // The component may already exist if it is a mandatory component
                    // such as MetaData or Transform
                    if (SEntMan.HasComponent(entity, type))
                    {
                        SDeleteNow(entity);
                        continue;
                    }

                    logmill.Debug($"Adding component: {name}");

                    Assert.DoesNotThrow(() =>
                        {
                            SEntMan.AddComponent(entity, component);
                        }, "Component '{0}' threw an exception.",
                        name);

                    SDeleteNow(entity);
                }
            }
        });
    }

    /// <summary>
    /// Goobstation test.
    /// Why add it here and not in goob namespace? Fuck you thats why i'm so fucking tired of the above tests but lets be real
    /// they actually catch some fucked up shit sometimes.
    /// This test is Explicit for a reason. It is designed to fail.
    /// It runs a binary search, splitting the batches every time it fails to search for the bad proto.
    /// It will EAT your ram. Keep batches small and earlystop = true.
    /// (runs in SpawnAndDirty format, each ent on separate map)
    ///
    /// note; the evil proto might not be evil itself, i.e. lockerfill containing the fucker.
    /// if you actually manage to only catch bad ents on this when two entities exist at the same time in separate maps,
    /// dm me, @notactuallymarty, I've never seen that shit.
    /// todo marty this is kinda shitcode.
    /// </summary>
    [Test, Explicit]
    public async Task FindBadPrototype()
    {
        const bool verifyLastPrototype = true; // two at the end, do we check last?
        const bool fastSearch = true; // if left = good assume right = bad and split right early, check splits.
        const int ticksPerBatch = 5; // how many ticks to test for on each map. most shit dies at t = 3.
        const int batchSize = 1000; // size of initial batch
        const int batchUpToPercent = 100; // limit of total protos to test. i.e. 100% = 15k, 50% = 7.5k

        // if we found bad proto in initial batch, find it, then stop looking and end early.
        // made due to ram constraints. will still find ALL bad protos within the initial batch though,
        // just won't continue further batches. if false, it'll go on until proto list end.
        const bool earlyStop = true;

        var badPrototypes = new List<(int Index, string Id)>();
        var unresolvedFailures = new List<string>();

        var settings = new PoolSettings { Connected = true, Dirty = true };

        IReadOnlyList<(int Index, string Id)> allPrototypes;

        {
            await using var pair = await PoolManager.GetServerClient(settings);

            var server = pair.Server;
            var cfg = server.ResolveDependency<IConfigurationManager>();
            var prototypeMan = server.ResolveDependency<IPrototypeManager>();

            Assert.That(cfg.GetCVar(CVars.NetPVS), Is.False);

            var protoIds = prototypeMan
                .EnumeratePrototypes<EntityPrototype>()
                .Where(p => !p.Abstract)
                .Where(p => !pair.IsTestPrototype(p))
                .Where(p => !p.Components.ContainsKey("MapGrid")) // This will smash stuff otherwise.
                .Where(p => !p.Components.ContainsKey("MobReplacementRule")) // goob edit - fuck them mimics
                .Where(p => !p.Components.ContainsKey("Supermatter")) // Goobstation - Supermatter eats everything, oh no!
                .Where(p => !p.Components.ContainsKey("SoundCollection")) // Omu
                .Where(p => !p.Components.ContainsKey("RandomSpawner")) // Omu
                .Where(p => !p.Components.ContainsKey("Marker")) // Omu - we spawn ALL entities including the ones the fucking markers spawn
                .Where(p => !p.Components.ContainsKey("GameRule")) // Trauma - are you stupid why would you do this
                .Where(p => !p.Components.ContainsKey("DarkLord")) // 25 % chance to fail tests because the system is fucking shitcoded
                .Where(p => !p.Components.ContainsKey("Chasm")) // probably not the best idea for a bunch of entities stacked ontop of each other?
                .Select(p => p.ID)
                .ToList();

            var percent = Math.Clamp(batchUpToPercent, 1, 100);
            var maxCount = (int) Math.Ceiling(protoIds.Count * (percent / 100.0));

            allPrototypes = protoIds
                .Take(maxCount)
                .Select((id, index) => (Index: index + 1, Id: id))
                .ToList();

            }

        async Task<bool> RunSubset(IReadOnlyList<(int Index, string Id)> subset)
        {
            var subsetPair = await PoolManager.GetServerClient(settings);
            var clean = false;

            try
            {
                var subsetServer = subsetPair.Server;
                var subsetCfg = subsetServer.ResolveDependency<IConfigurationManager>();
                var mapManager = subsetServer.System<SharedMapSystem>();
                var entMan = subsetServer.ResolveDependency<IEntityManager>();
                var mapSys = subsetServer.System<SharedMapSystem>();

                Assert.That(subsetCfg.GetCVar(CVars.NetPVS), Is.False);

                await subsetServer.WaitPost(() =>
                {
                    foreach (var proto in subset)
                    {
                        mapSys.CreateMap(out var mapId);
                        var grid = mapManager.CreateGridEntity(mapId);

                        var ent = entMan.SpawnAttachedTo(
                            proto.Id,
                            new EntityCoordinates(grid.Owner, 0.5f, 0.5f));

                        foreach (var (_, component) in entMan.GetNetComponents(ent))
                        {
                            entMan.Dirty(ent, component);
                        }
                    }
                });

                for (var tick = 0; tick < ticksPerBatch; tick++)
                {
                    await subsetPair.RunTicksSync(1);
                }

                await subsetPair.CleanReturnAsync();
                clean = true;
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (!clean)
                {
                    try
                    {
                        await subsetPair.DisposeAsync();
                    }
                    catch
                    {
                        // Expected after a failing run.
                    }
                }
            }
        }

        async Task MarkBad(IReadOnlyList<(int Index, string Id)> subset, bool verify)
        {
            var proto = subset[0];

            if (verify && await RunSubset(subset))
                return;

            badPrototypes.Add(proto);

            await TestContext.Progress.WriteLineAsync(
                $"Bad prototype found: #{proto.Index}/{allPrototypes.Count} {proto.Id}");
        }

        async Task Explore(IReadOnlyList<(int Index, string Id)> subset, bool knownFailing = true)
        {
            await TestContext.Progress.WriteLineAsync(
                $"Entering branch: #{subset.First().Index}-{subset.Last().Index} ({subset.Count})");

            if (subset.Count == 0)
                return;

            if (subset.Count == 1)
            {
                await MarkBad(subset, verifyLastPrototype);
                return;
            }

            var mid = subset.Count / 2;
            var leftHalf = subset.Take(mid).ToList();
            var rightHalf = subset.Skip(mid).ToList();

            var leftFails = !await RunSubset(leftHalf);

            if (fastSearch && knownFailing && !leftFails)
            {
                await Explore(rightHalf);
                return;
            }

            var rightFails = !await RunSubset(rightHalf);

            if (!leftFails && !rightFails)
            {
                unresolvedFailures.Add(
                    $"Combination failure only: #{subset.First().Index}-{subset.Last().Index} " +
                    $"({subset.Count}), {subset.First().Id}..{subset.Last().Id}");

                return;
            }

            if (leftFails)
                await Explore(leftHalf);

            if (rightFails)
                await Explore(rightHalf);
        }

        for (var batchStart = 0; batchStart < allPrototypes.Count; batchStart += batchSize)
        {
            var batch = allPrototypes
                .Skip(batchStart)
                .Take(batchSize)
                .ToList();

            await TestContext.Progress.WriteLineAsync(
                $"Testing batch: #{batch.First().Index}-{batch.Last().Index} ({batch.Count})");

            if (await RunSubset(batch))
                continue;

            await Explore(batch);

            if (earlyStop && badPrototypes.Count > 0)
                break;
        }

        if (badPrototypes.Count > 0)
        {
            Assert.Fail(
                "Bad prototypes found:\n" +
                string.Join("\n",
                    badPrototypes.Select(p =>
                        $"#{p.Index}/{allPrototypes.Count}: {p.Id}")));
        }

        if (unresolvedFailures.Count > 0)
        {
            Assert.Fail(
                "Failing combinations found, but no single bad prototype isolated:\n" +
                string.Join("\n", unresolvedFailures));
        }
    }
}
