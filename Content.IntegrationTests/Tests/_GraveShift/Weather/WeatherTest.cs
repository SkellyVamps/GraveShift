// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Goobstation.Shared.ModSuits.Modules;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._DV.Weather;
using Content.Server.Heretic.Components.PathSpecific;
using Content.Shared._Lavaland.Procedural.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Weather;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Weather;

/// <summary>
/// Weather as a status effect of the map: the ash storms of Lavaland, their damage and timetable, several weathers at
/// once, the sound, and the features that use weather.
/// </summary>
[TestFixture, TestOf(typeof(SharedWeatherSystem)), TestOf(typeof(WeatherEffectsSystem)), TestOf(typeof(WeatherSchedulerSystem))]
public sealed class WeatherTest : GameTest
{
    private const string Mob = "WeatherTestMob";
    private const string ImmuneMob = "WeatherTestImmuneMob";
    private const string AshCoatMob = "WeatherTestAshCoatMob";
    private const string Timetable = "WeatherTestTimetable";

    /// <summary>
    /// A floor of Lavaland. Weather does not reach most station floors.
    /// </summary>
    private const string Ground = "FloorBasalt";

    private static readonly EntProtoId Ash = "WeatherAshfall";
    private static readonly EntProtoId LightAsh = "WeatherAshfallLight";
    private static readonly EntProtoId Rain = "WeatherRain";
    private static readonly EntProtoId Storm = "WeatherStorm";
    private static readonly EntProtoId MagicSnow = "WeatherSnowfallMagic";
    private static readonly ProtoId<LavalandPlanetPrototype> Lavaland = "LavalandPlanet";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Mob}
  components:
  - type: Damageable
    damageContainer: Biological
  - type: MobState

- type: entity
  parent: {Mob}
  id: {ImmuneMob}
  components:
  - type: WeatherImmune

- type: entity
  parent: {ImmuneMob}
  id: {AshCoatMob}
  components:
  - type: ModAshCoat
    accretionWeather:
    - WeatherAshfall

- type: entity
  id: {Timetable}
  components:
  - type: WeatherScheduler
    stages:
    - duration:
        min: 1
        max: 1
    - weather: WeatherAshfallLight
      duration:
        min: 16
        max: 16
    - weather: WeatherAshfall
      duration:
        min: 20
        max: 20
    - weather: WeatherAshfallLight
      duration:
        min: 16
        max: 16
";

    [SidedDependency(Side.Server)] private readonly DamageableSystem _damageable = default!;
    [SidedDependency(Side.Server)] private readonly MobStateSystem _mobState = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _maps = default!;
    [SidedDependency(Side.Server)] private readonly SharedRoofSystem _roof = default!;
    [SidedDependency(Side.Server)] private readonly SharedWeatherSystem _weather = default!;
    [SidedDependency(Side.Server)] private readonly StatusEffectsSystem _status = default!;

    /// <summary>
    /// A map with two tiles of ground next to each other. The second one has a roof.
    /// </summary>
    private async Task<(TestMapData Map, EntityCoordinates Open, EntityCoordinates Roofed)> CreateGround()
    {
        var map = await Pair.CreateTestMap(true, Ground);
        await Server.WaitPost(() =>
        {
            _maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);
            SEntMan.EnsureComponent<RoofComponent>(map.Grid);
            _roof.SetRoof((map.Grid.Owner, null, null), new Vector2i(1, 0), true);
        });

        return (map,
            new EntityCoordinates(map.Grid, new Vector2(0.5f, 0.5f)),
            new EntityCoordinates(map.Grid, new Vector2(1.5f, 0.5f)));
    }

    /// <summary>
    /// When the weather ends, or null if it is endless. Fails if the map does not have it.
    /// </summary>
    private TimeSpan? EndOf(EntityUid map, EntProtoId weather)
    {
        Assert.That(_status.TryGetTime(map, weather, out var time), Is.True, $"The map has no {weather}.");
        return time.EndEffectTime;
    }

    private StatusEffectComponent Effect(EntityUid map, EntProtoId weather)
    {
        Assert.That(_status.TryGetStatusEffect(map, weather, out var effect), Is.True, $"The map has no {weather}.");
        return SComp<StatusEffectComponent>(effect!.Value);
    }

    [Test]
    [Description("An ash storm deals 4 heat a second to living mobs in the open, and none while it fades in or out.")]
    public async Task AshStormDamage()
    {
        var (map, open, roofed) = await CreateGround();
        EntityUid exposed = default;
        var safe = new Dictionary<string, EntityUid>();

        await Server.WaitAssertion(() =>
        {
            exposed = SSpawnAtPosition(Mob, open);
            safe["immune"] = SSpawnAtPosition(ImmuneMob, open);
            safe["roofed"] = SSpawnAtPosition(Mob, roofed);
            safe["dead"] = SSpawnAtPosition(Mob, open);
            _mobState.ChangeMobState(safe["dead"], MobState.Dead);
            Assert.That(_mobState.IsDead(safe["dead"]), Is.True);

            Assert.That(_weather.TrySetWeather(map.MapId, Ash, out _, TimeSpan.FromSeconds(36)), Is.True);
        });

        await RunSeconds(14);
        await Server.WaitAssertion(() => Assert.That(Damage(exposed), Is.Zero, "The storm hurt while it was fading in."));

        // At full strength from second 15 to second 21.
        await RunSeconds(8);
        var taken = 0f;
        await Server.WaitAssertion(() =>
        {
            taken = Damage(exposed);
            Assert.That(taken % 4, Is.Zero, "One update did not deal 4 damage.");
            Assert.That(taken, Is.InRange(20f, 28f), "The storm did not hurt about once a second.");
        });

        await RunSeconds(16);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_weather.HasWeather(map.MapId, Ash), Is.False, "The storm did not end.");
            Assert.That(Damage(exposed), Is.EqualTo(taken), "The storm hurt while it was fading out.");
            foreach (var (name, mob) in safe)
            {
                Assert.That(Damage(mob), Is.Zero, $"The storm hurt the {name} mob.");
            }
        });

        float Damage(EntityUid mob)
        {
            return _damageable.GetTotalDamage(mob).Float();
        }
    }

    [Test]
    [Description("The stages of a timetable follow each other, overlap by 15 seconds, and last as long as they should.")]
    public async Task TimetableOverlaps()
    {
        var (map, _, _) = await CreateGround();
        await Server.WaitPost(() => SEntMan.AddComponents(map.MapUid, SProtoMan.Index<EntityPrototype>(Timetable), false));

        await RunSeconds(0.5f);
        await Server.WaitAssertion(() => Assert.That(_weather.HasWeather(map.MapId, LightAsh), Is.False, "It does not start calm."));

        // The stage of 16 seconds and both overlaps. An end time passed as a duration would add the time of the server.
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Effect(map.MapUid, LightAsh).Duration, Is.EqualTo(TimeSpan.FromSeconds(16 + 30)));
            Assert.That(_weather.HasWeather(map.MapId, Ash), Is.False, "The storm came too early.");
        });

        // The storm is followed by light ash, but the timetable looks one stage too far, so it only gets one overlap.
        await RunSeconds(16);
        await Server.WaitAssertion(() =>
        {
            var storm = Effect(map.MapUid, Ash);
            Assert.That(storm.Duration, Is.EqualTo(TimeSpan.FromSeconds(20 + 15)));
            Assert.That(EndOf(map.MapUid, LightAsh), Is.EqualTo(storm.StartEffectTime + SharedWeatherSystem.ShutdownTime),
                "The light ash does not fade out while the storm fades in.");
        });

        await RunSeconds(20);
        await Server.WaitAssertion(() =>
        {
            var light = Effect(map.MapUid, LightAsh);
            Assert.That(light.Duration, Is.EqualTo(TimeSpan.FromSeconds(16 + 30)));

            var overlap = EndOf(map.MapUid, Ash)!.Value - light.StartEffectTime;
            Assert.That(overlap.TotalSeconds, Is.EqualTo(15).Within(0.2), "The storm does not fade out while the light ash fades in.");
            Assert.That(overlap, Is.LessThanOrEqualTo(SharedWeatherSystem.ShutdownTime), "The end of the storm was put off.");
        });
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("Lavaland keeps its timetable: 10 to 15 minutes of calm, light ash, the storm, and light ash again.")]
    public void LavalandTimetable()
    {
        var components = SProtoMan.Index(Lavaland).AddComponents;
        Assert.That(components, Is.Not.Null);
        Assert.That(components!.TryGetComponent<WeatherSchedulerComponent>(SEntMan.ComponentFactory, out var scheduler), Is.True);

        var stages = new List<(string?, float, float)>();
        foreach (var stage in scheduler!.Stages)
        {
            stages.Add((stage.Weather?.Id, stage.Duration.Min, stage.Duration.Max));
        }

        Assert.That(stages, Is.EqualTo(new (string?, float, float)[]
        {
            (null, 600, 900),
            (LightAsh.Id, 90, 120),
            (Ash.Id, 90, 120),
            (LightAsh.Id, 30, 30),
        }));
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("The heavier snow and the rainstorm keep Goob's quiet level.")]
    [TestCase("WeatherSnowfallLight", -6f)]
    [TestCase("WeatherSnowfallMedium", -20f)]
    [TestCase("WeatherSnowfallHeavy", -20f)]
    [TestCase("WeatherSnowfallMagic", -20f)]
    [TestCase("WeatherStorm", -20f)]
    [TestCase("WeatherRain", -6f)]
    [TestCase("WeatherAshfall", -6f)]
    public void Volume(string id, float volume)
    {
        Assert.That(SProtoMan.Index<EntityPrototype>(id).TryComp<WeatherStatusEffectComponent>(out var weather, SEntMan.ComponentFactory), Is.True);
        Assert.That(weather!.Sound, Is.Not.Null);
        Assert.That(weather.Sound!.Params.Volume, Is.EqualTo(volume));
        Assert.That(weather.Sound.Params.Loop, Is.True);
    }

    [Test]
    [Description("Weathers can be stacked. Setting one fades the others out, and weather that is fading out is not made longer.")]
    public async Task StackedWeather()
    {
        var (map, _, _) = await CreateGround();
        TimeSpan? rainEnd = null;

        await Server.WaitAssertion(() =>
        {
            var now = SGameTiming.CurTime;
            Assert.That(_weather.TryAddWeather(map.MapId, Rain, out _, TimeSpan.FromSeconds(100)), Is.True);
            Assert.That(_weather.TryAddWeather(map.MapId, Storm, out _), Is.True);
            Assert.That(EndOf(map.MapUid, Rain), Is.EqualTo(now + TimeSpan.FromSeconds(100)), "Adding a weather changed the other one.");
            Assert.That(EndOf(map.MapUid, Storm), Is.Null, "Weather without a duration has to be endless.");

            Assert.That(_weather.TrySetWeather(map.MapId, Ash, out _, TimeSpan.FromSeconds(60)), Is.True);
            rainEnd = now + SharedWeatherSystem.ShutdownTime;
            Assert.That(EndOf(map.MapUid, Rain), Is.EqualTo(rainEnd));
            Assert.That(EndOf(map.MapUid, Storm), Is.EqualTo(rainEnd));
            Assert.That(EndOf(map.MapUid, Ash), Is.EqualTo(now + TimeSpan.FromSeconds(60)));
        });

        await RunSeconds(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_weather.TryRemoveWeather(map.MapId, Rain), Is.True);
            Assert.That(EndOf(map.MapUid, Rain), Is.EqualTo(rainEnd), "Removing weather that is fading out made it longer.");

            Assert.That(_weather.TrySetWeather(map.MapId, null, out _), Is.True);
            Assert.That(EndOf(map.MapUid, Storm), Is.EqualTo(rainEnd), "Clearing weather that is fading out made it longer.");
            Assert.That(EndOf(map.MapUid, Ash), Is.EqualTo(SGameTiming.CurTime + SharedWeatherSystem.ShutdownTime));
        });

        await RunSeconds(16);
        await Server.WaitAssertion(() =>
            Assert.That(_status.HasEffectComp<WeatherStatusEffectComponent>(map.MapUid), Is.False, "Weather is left after clearing it."));
    }

    [Test]
    [Description("The ash accretion module gains layers in an ash storm at full strength, but not under a roof.")]
    public async Task AshAccretion()
    {
        var (map, open, roofed) = await CreateGround();
        EntityUid exposed = default;
        EntityUid covered = default;

        await Server.WaitAssertion(() =>
        {
            exposed = SSpawnAtPosition(AshCoatMob, open);
            covered = SSpawnAtPosition(AshCoatMob, roofed);
            Assert.That(_weather.TrySetWeather(map.MapId, Ash, out _), Is.True);
        });

        await RunSeconds(14);
        await Server.WaitAssertion(() => Assert.That(Layers(exposed), Is.Zero, "The suit gained ash while the storm was fading in."));

        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Layers(exposed), Is.InRange(2, 3));
            Assert.That(Layers(covered), Is.Zero, "The suit gained ash under a roof.");
        });

        int Layers(EntityUid mob)
        {
            return SComp<ModAshCoatComponent>(mob).Layers;
        }
    }

    [Test]
    [Description("The snow of an ascended Void heretic is endless and fades out when the heretic dies.")]
    public async Task VoidAscensionSnow()
    {
        var (map, open, _) = await CreateGround();

        await Server.WaitAssertion(() =>
        {
            var heretic = SSpawnAtPosition(Mob, open);
            SEntMan.AddComponent<AristocratComponent>(heretic);
            Assert.That(EndOf(map.MapUid, MagicSnow), Is.Null, "The snow has to be endless.");

            _mobState.ChangeMobState(heretic, MobState.Dead);
            Assert.That(EndOf(map.MapUid, MagicSnow), Is.EqualTo(SGameTiming.CurTime + SharedWeatherSystem.ShutdownTime));
            SDeleteNow(heretic);
        });
    }

    [Test]
    [Description("A client gets the weather of its map and plays the sound, which stops when the player has no body any more.")]
    public async Task SoundStopsInTheLobby()
    {
        var (map, open, _) = await CreateGround();
        EntityUid weather = default;

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.PlayerMan.SetAttachedEntity(ServerSession!, SSpawnAtPosition(Mob, open), true), Is.True);
            Assert.That(_weather.TrySetWeather(map.MapId, Storm, out var uid, TimeSpan.FromSeconds(60)), Is.True);
            weather = uid!.Value;
        });
        await RunSeconds(1);

        var sent = SComp<StatusEffectComponent>(weather);
        var received = ToClientUid(weather);
        EntityUid? stream = null;
        await Client.WaitAssertion(() =>
        {
            var status = CComp<StatusEffectComponent>(received);
            Assert.That(status.AppliedTo, Is.EqualTo(map.CMapUid));
            Assert.That(status.EndEffectTime, Is.EqualTo(sent.EndEffectTime));

            stream = CComp<WeatherStatusEffectComponent>(received).Stream;
            Assert.That(stream, Is.Not.Null, "The storm cannot be heard.");
            Assert.That(CEntMan.EntityExists(stream!.Value), Is.True);
        });

        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession!, null, true));
        await RunSeconds(1);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CComp<WeatherStatusEffectComponent>(received).Stream, Is.Null, "The storm is still heard without a body.");
            Assert.That(CEntMan.EntityExists(stream!.Value), Is.False, "The sound was not deleted.");
        });
    }
}
