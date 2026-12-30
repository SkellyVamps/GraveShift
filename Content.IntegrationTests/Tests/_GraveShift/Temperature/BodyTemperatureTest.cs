// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using Content.Goobstation.Shared._GraveShift.Temperature;
using Content.Goobstation.Shared.Changeling.Components;
using Content.Goobstation.Shared.Shadowling;
using Content.Goobstation.Shared.Shadowling.Components;
using Content.Goobstation.Shared.Shadowling.Components.Abilities.PreAscension;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Goobstation.Heretic.EntitySystems.PathSpecific;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Store.Conditions;
using Content.Server.Temperature.Systems;
using Content.Shared._Goobstation.Wizard.Traps;
using Content.Shared.Atmos;
using Content.Shared.Atmos.EntitySystems;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Projectiles;
using Content.Shared.Store;
using Content.Shared.Temperature.Components;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Temperature;

/// <summary>
/// Bodies have official's heat capacity, and everything that heats or cools them is on the same scale: space, fire,
/// weapons, chemicals, and the ice powers, which give the lost warmth back.
/// </summary>
/// <remarks>
/// The measuring tests put one body per question on the same map, far apart, and measure them all in one run.
/// </remarks>
[TestOf(typeof(BodyRewarmingSystem))]
public sealed class BodyTemperatureTest : GameTest
{
    private const string Human = "MobHuman";
    private const string Ipc = "MobIPC";
    private const string Reptilian = "MobReptilian";
    private const float NormalTemperature = 310.15f;

    /// <summary>
    /// Where the cold starts to slow a human by a fifth.
    /// </summary>
    private const float SlowedTemperature = 280f;

    private static readonly ProtoId<ListingPrototype> MagicalLamp = "SpellbookMagicalLamp";

    [SidedDependency(Side.Server)] private readonly AtmosphereSystem _atmos = default!;
    [SidedDependency(Side.Server)] private readonly BloodstreamSystem _blood = default!;
    [SidedDependency(Side.Server)] private readonly DamageableSystem _damageable = default!;
    [SidedDependency(Side.Server)] private readonly FlammableSystem _flammable = default!;
    [SidedDependency(Side.Server)] private readonly TemperatureSystem _temperature = default!;
    [SidedDependency(Side.Server)] private readonly VoidCurseSystem _voidCurse = default!;

    /// <summary>
    /// How far apart the bodies are, so that fire and Icy Veins reach only one.
    /// </summary>
    private const float Spacing = 20f;

    /// <summary>
    /// A body and what was measured on it. The entry at index n is from n seconds after the start.
    /// </summary>
    private sealed class Subject(EntityUid uid)
    {
        public readonly EntityUid Uid = uid;
        public readonly List<float> Temperature = [];
        public readonly List<float> Cold = [];

        public int FirstSecond(Func<float, bool> condition, int from = 0)
        {
            return Temperature.FindIndex(from, t => condition(t));
        }
    }

    private void Measure(Subject subject)
    {
        var damage = _damageable.GetDamage((subject.Uid, SComp<DamageableComponent>(subject.Uid)));
        subject.Temperature.Add(SComp<TemperatureComponent>(subject.Uid).Temperature);
        subject.Cold.Add(damage.DamageDict.TryGetValue("Cold", out var cold) ? cold.Float() : 0f);
    }

    private async Task MeasureFor(int seconds, IReadOnlyCollection<Subject> subjects, Action? eachSecond = null)
    {
        await Server.WaitPost(() =>
        {
            foreach (var subject in subjects)
            {
                Measure(subject);
            }
        });

        for (var i = 0; i < seconds; i++)
        {
            if (eachSecond != null)
                await Server.WaitPost(eachSecond);

            await RunSeconds(1);
            await Server.WaitPost(() =>
            {
                foreach (var subject in subjects)
                {
                    Measure(subject);
                }
            });
        }
    }

    /// <summary>
    /// A map whose air never changes: either a vacuum or room air.
    /// </summary>
    private async Task<EntityUid> CreateAirMap(bool space)
    {
        var map = await CreateTestMap();
        await Server.WaitPost(() => SetAir(map.MapUid, space, space ? Atmospherics.TCMB : Atmospherics.T20C));
        return map.MapUid;
    }

    private void SetAir(EntityUid map, bool space, float temperature)
    {
        var moles = new float[Atmospherics.AdjustedNumberOfGases];
        if (!space)
        {
            moles[(int) Gas.Oxygen] = Atmospherics.OxygenMolesStandard;
            moles[(int) Gas.Nitrogen] = Atmospherics.NitrogenMolesStandard;
        }

        _atmos.SetMapAtmosphere(map, space, new GasMixture(moles, temperature));
    }

    private async Task<Subject> SpawnSubject(string prototype, EntityUid map, int place)
    {
        return new Subject(await SpawnAtPosition(prototype, new EntityCoordinates(map, new Vector2(Spacing * place, 0))));
    }

    [Test]
    [Description("No prototype is left on the old heat scale or uses the old field names, which the linter does not notice.")]
    public async Task PrototypesUseOfficialScale()
    {
        await Server.WaitAssertion(() =>
        {
            using var scope = Assert.EnterMultipleScope();

            foreach (var prototype in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (prototype.TryComp<TemperatureComponent>(out var temperature, SEntMan.ComponentFactory))
                    Assert.That(temperature.SpecificHeat, Is.GreaterThanOrEqualTo(1000f), $"{prototype.ID} is on the old scale.");
            }

            var resources = Server.ResolveDependency<IResourceManager>();
            var oldField = new Regex(@"^\s*(currentTemperature|atmosTemperatureTransferEfficiency)\s*:", RegexOptions.Multiline);
            foreach (var path in resources.ContentFindFiles("/Prototypes/").Where(path => path.Extension == "yml"))
            {
                Assert.That(oldField.Match(resources.ContentFileReadAllText(path)).Value.Trim(), Is.Empty, $"{path} uses a field that does not exist.");
            }

            var stock = SProtoMan.Index(MagicalLamp).Conditions?.OfType<ListingLimitedStockCondition>().SingleOrDefault();
            Assert.That(stock?.Stock, Is.EqualTo(1), "The magical lamp can be bought more than once.");
        });
    }

    [Test]
    [Description("Every body spawns warm, with a heat capacity that follows its mass.")]
    public async Task BodiesSpawnWarm()
    {
        var map = await CreateAirMap(space: false);
        await Server.WaitAssertion(() =>
        {
            using var scope = Assert.EnterMultipleScope();

            // These have no thermal regulator, or their own insulation.
            string[] special = [Ipc, "MobXenomorphFaceHugger", "MobXenomorphLarva", "CMMobXenoDrone", "Drone"];
            var species = SProtoMan.EnumeratePrototypes<SpeciesPrototype>().Select(species => species.Prototype.Id);
            foreach (var id in species.Union(special))
            {
                var uid = SSpawnAtPosition(id, new EntityCoordinates(map, Vector2.Zero));
                if (!STryComp<TemperatureComponent>(uid, out var temperature))
                {
                    Assert.That(special, Does.Not.Contain(id), $"{id} has no temperature.");
                    SEntMan.DeleteEntity(uid);
                    continue;
                }

                var normal = STryComp<ThermalRegulatorComponent>(uid, out var regulator)
                    ? regulator.NormalBodyTemperature
                    : NormalTemperature;

                Assert.That(temperature.Temperature, Is.EqualTo(normal).Within(0.1f), $"{id} spawns at the wrong temperature.");
                Assert.That(temperature.HeatCapacity,
                    Is.EqualTo(SComp<PhysicsComponent>(uid).FixturesMass * temperature.SpecificHeat).Within(1f),
                    $"The heat capacity of {id} does not follow its mass.");
                Assert.That(temperature.ThermalConductivity, Is.EqualTo(id == Ipc ? 75f : 150f), $"{id} has the wrong insulation.");

                SEntMan.DeleteEntity(uid);
            }
        });
    }

    [Test]
    [Description("The cold of space takes more than two minutes to hurt a naked human, and an IPC loses heat half as fast.")]
    public async Task Space()
    {
        var map = await CreateAirMap(space: true);
        var human = await SpawnSubject(Human, map, 1);
        var ipc = await SpawnSubject(Ipc, map, 2);
        await MeasureFor(145, [human, ipc]);

        using var scope = Assert.EnterMultipleScope();
        Assert.That(human.FirstSecond(t => t < SlowedTemperature), Is.InRange(65, 90), "Slowed by the cold.");
        Assert.That(human.Cold.FindIndex(cold => cold > 0f), Is.InRange(120, 142), "Hurt by the cold.");
        Assert.That(ipc.Cold[^1], Is.Zero);
        Assert.That(LostHeat(ipc) / LostHeat(human), Is.EqualTo(0.5f).Within(0.05f));
        return;

        float LostHeat(Subject subject)
        {
            return (subject.Temperature[0] - subject.Temperature[60]) * SComp<TemperatureComponent>(subject.Uid).HeatCapacity;
        }
    }

    [Test]
    [Description("Fire, cold weapons and chemicals change the temperature by the agreed amounts, and none of it hurts at once.")]
    public async Task FireWeaponsAndChemicals()
    {
        var map = await CreateAirMap(space: false);
        var burning = await SpawnSubject(Human, map, 1);
        var shot = await SpawnSubject(Human, map, 2);
        var arrow = await SpawnSubject(Human, map, 3);
        var stung = await SpawnSubject(Human, map, 4);
        var chilled = await SpawnSubject(Human, map, 5);
        var overheated = await SpawnSubject(Human, map, 6);
        var frozen = await SpawnSubject(Human, map, 7);
        var healed = await SpawnSubject(Reptilian, map, 8);

        await Server.WaitPost(() =>
        {
            for (var i = 0; i < 4; i++)
            {
                Hit(shot, "BoltTempgunCold");
            }

            for (var i = 0; i < 3; i++)
            {
                Hit(arrow, "ArrowFreeze");
            }

            Inject(healed, "Stasizium", 10); // A whole pen.
            Inject(stung, "Fresium", 10); // The changeling's cryogenic sting.

            SetTemperature(chilled, 270f);
            Inject(chilled, "Leporazine", 15);
            SetTemperature(overheated, 322f);
            Inject(overheated, "Leporazine", 15);
            SetTemperature(frozen, 200f);
            Inject(frozen, "Cryoxadone", 5);
        });
        await MeasureFor(30,
            [burning, shot, arrow, stung, chilled, overheated, frozen, healed],
            () => _flammable.SetFireStacks(burning.Uid, 5, true));

        using var scope = Assert.EnterMultipleScope();
        var heatThreshold = SComp<TemperatureDamageComponent>(burning.Uid).HeatDamageThreshold;
        Assert.That(burning.FirstSecond(t => t >= heatThreshold), Is.InRange(15, 22), "Overheated by five fire stacks.");

        Assert.That(NormalTemperature - shot.Temperature[0], Is.EqualTo(19f).Within(2f), "Four shots of the temperature gun.");
        Assert.That(shot.Cold[^1], Is.Zero, "The temperature gun's cold hurt by itself.");

        Assert.That(NormalTemperature - arrow.Temperature[0], Is.EqualTo(56f).Within(3f), "Three freezing arrows.");
        Assert.That(arrow.Cold[^1], Is.LessThan(5f), "Three freezing arrows.");

        Assert.That(healed.Temperature.Min(), Is.InRange(300f, 308f), "Stasizium.");
        Assert.That(healed.Cold[^1], Is.Zero, "Stasizium hurt a reptilian.");

        Assert.That(NormalTemperature - stung.Temperature[^1], Is.EqualTo(10f).Within(2f), "The cryogenic sting.");

        Assert.That(chilled.Temperature.Concat(overheated.Temperature), Is.All.InRange(265f, 324f), "Leporazine overshot.");
        Assert.That(chilled.Temperature[^1], Is.EqualTo(306f).Within(5f));
        Assert.That(overheated.Temperature[^1], Is.EqualTo(306f).Within(5f));

        Assert.That(frozen.Temperature, Is.All.LessThan(213f), "Cryoxadone warmed the patient out of its own healing range.");
        return;

        void SetTemperature(Subject subject, float temperature)
        {
            _temperature.ForceChangeTemperature(subject.Uid, temperature);
        }

        void Inject(Subject subject, string reagent, float amount)
        {
            Assert.That(_blood.TryAddToBloodstream(subject.Uid, new Solution(reagent, amount)), Is.True);
        }

        void Hit(Subject subject, string projectile)
        {
            var uid = SSpawnAtPosition(projectile, new EntityCoordinates(map, new Vector2(0, 50)));
            var ev = new ProjectileHitEvent(new DamageSpecifier(), subject.Uid);
            SEntMan.EventBus.RaiseLocalEvent(uid, ref ev);
            SEntMan.DeleteEntity(uid);
        }
    }

    [Test]
    [Description("Victims of the ice cube, Icy Veins and Void Curse warm up as fast as Goob's light bodies did.")]
    public async Task IcePowersGiveTheWarmthBack()
    {
        const int breakFree = 10;
        const float cold = 285f;

        var map = await CreateAirMap(space: false);
        var cube = await SpawnSubject(Human, map, 1);
        var brokenCube = await SpawnSubject(Human, map, 2);
        var icyVeins = await SpawnSubject(Human, map, 3);
        var curse = await SpawnSubject(Human, map, 4);
        var fullCurse = await SpawnSubject(Human, map, 5);
        var alreadyCold = await SpawnSubject(Human, map, 6);
        var curseAndVeins = await SpawnSubject(Human, map, 7);
        Subject[] subjects = [cube, brokenCube, icyVeins, curse, fullCurse, alreadyCold, curseAndVeins];

        await Server.WaitPost(() =>
        {
            SEntMan.AddComponent<IceCubeComponent>(cube.Uid);
            SEntMan.AddComponent<IceCubeComponent>(brokenCube.Uid);

            CastIcyVeins(icyVeins);
            _voidCurse.DoCurse(curseAndVeins.Uid);
            CastIcyVeins(curseAndVeins);

            _voidCurse.DoCurse(curse.Uid, 3);
            _voidCurse.DoCurse(fullCurse.Uid, 5);
            _temperature.ForceChangeTemperature(alreadyCold.Uid, cold);
            _voidCurse.DoCurse(alreadyCold.Uid);
        });

        var seconds = 0;
        var melted = -1;
        await MeasureFor(50,
            subjects,
            () =>
            {
                if (seconds == breakFree)
                    SEntMan.RemoveComponent<IceCubeComponent>(brokenCube.Uid);

                if (melted < 0 && !SEntMan.HasComponent<IceCubeComponent>(cube.Uid))
                    melted = seconds;

                seconds++;
            });

        using var scope = Assert.EnterMultipleScope();
        Assert.That(cube.Temperature[0], Is.LessThan(80f), "The ice cube did not freeze.");
        Assert.That(melted, Is.InRange(16, 25), "The ice cube did not melt by itself in time.");
        Assert.That(brokenCube.FirstSecond(t => t > SlowedTemperature), Is.InRange(breakFree + 5, breakFree + 20));

        Assert.That(SEntMan.HasComponent<IcyVeinsTargetComponent>(icyVeins.Uid), Is.False, "Icy Veins never ends.");
        var coldest = icyVeins.Temperature.IndexOf(icyVeins.Temperature.Min());
        Assert.That(icyVeins.Temperature[coldest], Is.EqualTo(200f).Within(6f), "Icy Veins.");
        Assert.That(icyVeins.FirstSecond(t => t > SlowedTemperature, coldest) - coldest, Is.InRange(8, 20), "Icy Veins.");

        Assert.That(curse.Temperature.Min(), Is.InRange(225f, 260f), "Void Curse.");
        Assert.That(curse.Temperature[^1], Is.GreaterThan(SlowedTemperature), "Void Curse.");

        // The curse must not start the warming before Icy Veins has finished, or Icy Veins takes a minute longer.
        Assert.That(SEntMan.HasComponent<IcyVeinsTargetComponent>(curseAndVeins.Uid), Is.False, "Icy Veins with a Void Curse never ends.");
        Assert.That(curseAndVeins.Temperature.IndexOf(curseAndVeins.Temperature.Min()), Is.LessThan(20), "Icy Veins with a Void Curse.");
        Assert.That(curseAndVeins.Temperature[^1], Is.GreaterThan(SlowedTemperature), "Icy Veins with a Void Curse.");

        // A full curse blocks all warming, and that includes this.
        Assert.That(fullCurse.Temperature[10], Is.LessThan(170f), "A full Void Curse.");

        Assert.That(alreadyCold.Temperature[^1], Is.EqualTo(cold).Within(2f), "Somebody who was cold before got warm.");

        foreach (var subject in new[] { cube, brokenCube, icyVeins, curse, curseAndVeins })
        {
            Assert.That(subject.Cold.Max(), Is.LessThan(10f), "The cold afterwards hurt too much.");
        }

        foreach (var subject in new[] { cube, brokenCube, icyVeins, alreadyCold })
        {
            Assert.That(SEntMan.HasComponent<BodyRewarmingComponent>(subject.Uid), Is.False, "Still warming.");
        }
        return;

        void CastIcyVeins(Subject subject)
        {
            var caster = SSpawnAtPosition(null, SComp<TransformComponent>(subject.Uid).Coordinates);
            SEntMan.AddComponent<ShadowlingIcyVeinsComponent>(caster);
            SEntMan.EventBus.RaiseLocalEvent(caster, new IcyVeinsEvent { Performer = caster });
        }
    }

    [Test]
    [Description("A changeling's Void Adaption counts as active, and so has its price, for as long as it holds the body warm.")]
    public async Task VoidAdaptionInColdAir()
    {
        const float held = 294f;

        var map = await CreateAirMap(space: false);
        var changeling = await SpawnSubject(Human, map, 1);
        await Server.WaitPost(() =>
        {
            SEntMan.AddComponent<VoidAdaptionComponent>(changeling.Uid);
            _temperature.ForceChangeTemperature(changeling.Uid, held + 1f);
            SetAir(map, false, 200f);
        });

        var adapting = new List<bool>();
        await MeasureFor(40, [changeling], Record);
        var adaption = SComp<VoidAdaptionComponent>(changeling.Uid);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(adapting[0], Is.False);
            var start = adapting.IndexOf(true);
            Assert.That(start, Is.InRange(1, 20), "The adaption never started.");
            Assert.That(adapting.Skip(Math.Max(start, 0)), Is.All.True, "The adaption switched off in the cold.");
            Assert.That(changeling.Temperature[^1], Is.EqualTo(held).Within(0.1f));
            Assert.That(adaption.AdaptingLowPressure, Is.False);
        }

        await Server.WaitPost(() => SetAir(map, false, Atmospherics.T20C));
        await MeasureFor(40, [changeling]);
        Assert.That(adaption.AdaptingLowTemp, Is.False, "The adaption did not end in warm air.");
        return;

        void Record()
        {
            adapting.Add(SComp<VoidAdaptionComponent>(changeling.Uid).AdaptingLowTemp);
        }
    }
}
