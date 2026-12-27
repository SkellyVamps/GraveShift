// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Helpers;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Dragon;
using Content.Server.Materials;
using Content.Server.Power.Components;
using Content.Server.Xenoarchaeology.Equipment.Systems;
using Content.Shared.Anomaly.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage.Components;
using Content.Shared.Devour.Components;
using Content.Shared.DoAfter;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Content.Shared.Forensics.Components;
using Content.Shared.GameTicking;
using Content.Shared.Gibbing;
using Content.Shared.Gibbing.Components;
using Content.Shared.Construction;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Implants;
using Content.Shared.Inventory;
using Content.Shared.Kitchen;
using Content.Shared.Materials;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Goobstation.Common.Devour;
using Content.Shared.Trigger.Components.Effects;
using Content.Shared.Trigger.Systems;
using Content.Shared.Xenoarchaeology.Equipment.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// A gibbed body leaves its organs, its blood and everything it carried, once, whatever tore it apart. Its limbs are
/// destroyed.
/// </summary>
[TestOf(typeof(SharedBodySystem))]
public sealed class GibbingTest : GameTest
{
    private sealed class DeletionListenerSystem : TestListenerSystem<GibbedBeforeDeletionEvent>;

    private const string Human = "MobHuman";
    private const string Tool = "KitchenKnife";

    [SidedDependency(Side.Server)] private readonly AtmosphereSystem _atmosphere = default!;
    [SidedDependency(Side.Server)] private readonly MaterialReclaimerSystem _reclaimer = default!;
    [SidedDependency(Side.Server)] private readonly SharedSolutionContainerSystem _solutions = default!;
    [SidedDependency(Side.Server)] private readonly ArtifactCrusherSystem _crusher = default!;
    [SidedDependency(Side.Server)] private readonly DeletionListenerSystem _deletions = default!;
    [SidedDependency(Side.Server)] private readonly InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private readonly MobStateSystem _mobStates = default!;
    [SidedDependency(Side.Server)] private readonly SharedBodySystem _body = default!;
    [SidedDependency(Side.Server)] private readonly SharedContainerSystem _containers = default!;
    [SidedDependency(Side.Server)] private readonly SharedEntityStorageSystem _entityStorage = default!;
    [SidedDependency(Side.Server)] private readonly SharedSubdermalImplantSystem _implants = default!;
    [SidedDependency(Side.Server)] private readonly TriggerSystem _triggers = default!;

    private MapId _map;
    private EntityCoordinates _coords;
    private EntityUid _victim;
    private EntityUid _worn;
    private EntityUid _hidden;
    private List<EntityUid> _organs = [];

    private IEnumerable<EntityUid> OnMap<T>() where T : IComponent
    {
        var query = SEntMan.AllEntityQueryEnumerator<T, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID == _map)
                yield return uid;
        }
    }

    private async Task Prepare()
    {
        var map = await Pair.CreateTestMap();
        _map = map.MapId;
        _coords = map.GridCoords;
    }

    /// <summary>
    /// Spawns someone with clothes and with an item in a storage implant.
    /// </summary>
    private async Task PrepareVictim(string prototype = Human)
    {
        await Prepare();
        await Server.WaitAssertion(() =>
        {
            _victim = SEntMan.SpawnAtPosition(prototype, _coords);
            SEntMan.EnsureComponent<TestListenerComponent>(_victim);
            _organs = _body.GetBodyOrgans(_victim).Select(o => o.Id).ToList();
            Assert.That(_organs, Is.Not.Empty);
            Assert.That(OnMap<SurgicalOrganComponent>().Count(), Is.EqualTo(_organs.Count));
            Assert.That(OnMap<BodyPartComponent>(), Is.Not.Empty);

            if (prototype != Human)
                return;

            _worn = SEntMan.SpawnAtPosition("ClothingMaskBreath", _coords);
            Assert.That(_inventory.TryEquip(_victim, _worn, "mask", force: true));

            var implant = _implants.AddImplant(_victim, "StorageImplant");
            Assert.That(implant, Is.Not.Null);
            _hidden = SEntMan.SpawnAtPosition("Crowbar", _coords);
            Assert.That(_containers.Insert(_hidden, SEntMan.GetComponent<StorageComponent>(implant!.Value).Container));
        });
        await RunTicksSync(5);
    }

    private void RaiseDoAfter<T>(EntityUid on, EntityUid user, T ev) where T : SimpleDoAfterEvent
    {
        var tool = SEntMan.SpawnAtPosition(Tool, _coords);
        var args = new DoAfterArgs(SEntMan, user, 1f, ev, on, _victim, tool);
        ev.DoAfter = new Content.Shared.DoAfter.DoAfter(0, args, TimeSpan.Zero);
        SEntMan.EventBus.RaiseLocalEvent(on, ev);
    }

    /// <summary>
    /// Runs the gibbing and checks what is left of the victim.
    /// </summary>
    private async Task AssertRemains(Action gib, bool deletesItems = false)
    {
        IReadOnlyList<GibbedBeforeDeletionEvent> events = [];
        await Server.WaitAssertion(() =>
        {
            gib();
            Assert.That(SEntMan.IsQueuedForDeletion(_victim), "The victim was not gibbed.");
            events = _deletions.GetEvents(_victim).ToList();
        });
        await RunTicksSync(5);

        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(SEntMan.Deleted(_victim));
            Assert.That(events, Has.Count.EqualTo(1), "The event before deletion has to come once.");
            Assert.That(_organs.Where(o => SEntMan.Deleted(o)), Is.Empty, "Organs are gone.");
            Assert.That(OnMap<SurgicalOrganComponent>().Count(), Is.EqualTo(_organs.Count), "Organs were doubled.");
            Assert.That(OnMap<BodyPartComponent>(), Is.Empty, "Limbs are destroyed by an ordinary gibbing.");
            Assert.That(OnMap<PuddleComponent>(), Is.Not.Empty, "No blood was spilled.");

            if (!_hidden.IsValid())
                return;

            Assert.That(SEntMan.Deleted(_worn), Is.EqualTo(deletesItems), "Worn item.");
            Assert.That(SEntMan.Deleted(_hidden), Is.False, "The storage implant kept its contents.");
            Assert.That(OnMap<BrainComponent>().Count(), Is.EqualTo(1));

            var brain = OnMap<BrainComponent>().Single();
            Assert.That(SEntMan.TryGetComponent(brain, out ForensicsComponent? forensics), "No DNA on the brain.");
            Assert.That(forensics!.DNAs, Is.Not.Empty);
        }));
    }

    [Test]
    [Description("The ordinary way.")]
    public async Task Directly([Values] bool gibOrgans)
    {
        await PrepareVictim();
        await AssertRemains(() => _body.GibBody(_victim, gibOrgans));
    }

    [Test]
    [Description("What was in a hand is one of the pieces, like what was worn. A detective finds the owner's DNA on both, and the crusher keeps both.")]
    public async Task HeldAndWornItems()
    {
        await PrepareVictim();
        await Server.WaitAssertion(() =>
        {
            var held = SEntMan.SpawnAtPosition("Crowbar", _coords);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(_victim, held));
            var pieces = _body.GibBody(_victim);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(pieces, Is.SupersetOf(new[] { held, _worn }));
                foreach (var item in new[] { held, _worn })
                {
                    Assert.That(SEntMan.GetComponent<TransformComponent>(item).ParentUid, Is.EqualTo(_coords.EntityId));
                    Assert.That(SEntMan.TryGetComponent(item, out ForensicsComponent? forensics) && forensics.DNAs.Count > 0, SEntMan.ToPrettyString(item).ToString());
                }
            }
        });
    }

    [Test]
    [Description("The acidifier melts what its owner carries when they die. Someone torn apart alive leaves everything, once.")]
    public async Task DeathAcidifier([Values] bool tornApart)
    {
        await PrepareVictim();
        await Server.WaitAssertion(() => Assert.That(_implants.AddImplant(_victim, "DeathAcidifierImplant"), Is.Not.Null));
        await RunTicksSync(2);
        await AssertRemains(() =>
        {
            if (tornApart)
                _body.GibBody(_victim, true);
            else
                _mobStates.ChangeMobState(_victim, MobState.Dead);
        }, deletesItems: !tornApart);
    }

    [Test]
    public async Task MeatSpike()
    {
        await PrepareVictim();
        await AssertRemains(() =>
        {
            var spike = SEntMan.SpawnAtPosition("KitchenSpike", _coords);
            var user = SEntMan.SpawnAtPosition("MobObserver", _coords);
            for (var i = 0; i < 20 && !SEntMan.IsQueuedForDeletion(_victim); i++)
                RaiseDoAfter(spike, user, new SpikeButcherDoAfterEvent());
        });
    }

    [Test]
    public async Task ImmovableRod()
    {
        await PrepareVictim();
        await Server.WaitPost(() =>
        {
            // It doesn't break the tile, so that the blood has somewhere to go.
            SEntMan.SpawnAtPosition("ImmovableRodKeepTilesStill", _coords);
        });

        var gone = false;
        for (var i = 0; i < 30 && !gone; i++)
        {
            await RunTicksSync(1);
            gone = SEntMan.Deleted(_victim);
        }

        Assert.That(gone, "The rod did not gib anyone.");
        await RunTicksSync(5);
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(_organs.Where(o => SEntMan.Deleted(o)), Is.Empty);
            Assert.That(OnMap<SurgicalOrganComponent>().Count(), Is.EqualTo(_organs.Count));
            Assert.That(OnMap<BodyPartComponent>(), Is.Empty);
            Assert.That(OnMap<PuddleComponent>(), Is.Not.Empty);
            Assert.That(SEntMan.Deleted(_worn), Is.False);
            Assert.That(SEntMan.Deleted(_hidden), Is.False);
        }));
    }

    [Test]
    [Description("The crusher keeps everything in its output, also the brain.")]
    public async Task ArtifactCrusher()
    {
        await PrepareVictim();
        EntityUid crusher = default;
        await Server.WaitAssertion(() =>
        {
            crusher = SEntMan.SpawnAtPosition("MachineArtifactCrusher", _coords);
            Assert.That(_entityStorage.Insert(_victim, crusher));
        });
        await AssertRemains(() => _crusher.FinishCrushing((crusher,
            SEntMan.GetComponent<ArtifactCrusherComponent>(crusher),
            SEntMan.GetComponent<EntityStorageComponent>(crusher))));

        await Server.WaitAssertion(() =>
        {
            var output = SEntMan.GetComponent<ArtifactCrusherComponent>(crusher).OutputContainer;
            Assert.That(output.ContainedEntities, Does.Contain(_worn));
            Assert.That(output.ContainedEntities.Count(SEntMan.HasComponent<BrainComponent>), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Trigger([Values] bool deleteItems)
    {
        await PrepareVictim();
        await AssertRemains(() =>
        {
            SEntMan.EnsureComponent<GibOnTriggerComponent>(_victim).DeleteItems = deleteItems;
            _triggers.Trigger(_victim);
        }, deleteItems);
    }

    [Test]
    public async Task InnerAnomaly()
    {
        await PrepareVictim();
        await AssertRemains(() =>
        {
            SEntMan.EnsureComponent<InnerBodyAnomalyComponent>(_victim);
            var ev = new AnomalySupercriticalEvent(_victim, 1f);
            SEntMan.EventBus.RaiseLocalEvent(_victim, ref ev);
        });
    }

    [Test]
    public async Task RoundEnd()
    {
        await PrepareVictim();
        await AssertRemains(() =>
        {
            SEntMan.EnsureComponent<GibOnRoundEndComponent>(_victim);
            var ev = new RoundEndTextAppendEvent();
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
        });
    }

    [Test]
    [Description("Cutting up an animal with a knife leaves its organs beside the meat.")]
    public async Task Butchering()
    {
        await PrepareVictim("MobCow");
        await AssertRemains(() =>
        {
            var user = SEntMan.SpawnAtPosition("MobObserver", _coords);
            _mobStates.ChangeMobState(_victim, MobState.Dead);
            RaiseDoAfter(_victim, user, new ToolRefineDoAfterEvent());
        });
    }

    [Test]
    [Description("Things without a body are still cut up, and nobody immune to destruction is gibbed.")]
    public async Task OthersKeepTheirRules()
    {
        await PrepareVictim();
        await Server.WaitAssertion(() =>
        {
            var thing = SEntMan.SpawnAtPosition("Crowbar", _coords);
            SEntMan.EnsureComponent<GibOnTriggerComponent>(thing);
            _triggers.Trigger(thing);
            Assert.That(SEntMan.IsQueuedForDeletion(thing));

            SEntMan.EnsureComponent<GodmodeComponent>(_victim);
            SEntMan.EnsureComponent<GibOnTriggerComponent>(_victim);
            _triggers.Trigger(_victim);
            Assert.That(SEntMan.IsQueuedForDeletion(_victim), Is.False);
            Assert.That(_body.GetBodyOrgans(_victim).Count(), Is.EqualTo(_organs.Count));
        });
    }

    [Test]
    [Description("A cyborg that is gibbed directly drops its brain, battery and the modules that were put in.")]
    public async Task Cyborg()
    {
        await Prepare();
        EntityUid borg = default, brain = default, cell = default, module = default;
        await Server.WaitAssertion(() =>
        {
            borg = SEntMan.SpawnAtPosition("PlayerBorgEngineer", _coords);
            var chassis = SEntMan.GetComponent<BorgChassisComponent>(borg);
            brain = SEntMan.SpawnAtPosition("PositronicBrain", _coords);
            Assert.That(_containers.Insert(brain, chassis.BrainContainer, force: true));
            Assert.That(_containers.TryGetContainer(borg, "cell_slot", out var slot));
            cell = slot!.ContainedEntities.Single();
            module = SEntMan.SpawnAtPosition("BorgModuleCable", _coords);
            Assert.That(_containers.Insert(module, chassis.ModuleContainer, force: true));
            _body.GibBody(borg, true);
            Assert.That(SEntMan.IsQueuedForDeletion(borg));
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(SEntMan.Deleted(borg));
            Assert.That(SEntMan.Deleted(brain), Is.False);
            Assert.That(SEntMan.Deleted(cell), Is.False);
            Assert.That(SEntMan.Deleted(module), Is.False);
        }));
    }

    [Test]
    [Description("A rotten body releases its gas.")]
    public async Task RottenBody()
    {
        await PrepareVictim();
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<GridAtmosphereComponent>(_coords.EntityId);
            _mobStates.ChangeMobState(_victim, MobState.Dead);
            SEntMan.EnsureComponent<RottingComponent>(_victim);
        });
        await RunSeconds(12);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<RottingComponent>(_victim).TotalRotTime, Is.GreaterThan(TimeSpan.Zero));
            var air = _atmosphere.GetTileMixture(_victim);
            Assert.That(air, Is.Not.Null);
            var before = air!.GetMoles(Gas.Ammonia);
            _body.GibBody(_victim, true);
            Assert.That(air.GetMoles(Gas.Ammonia), Is.GreaterThan(before));
        });
    }

    [Test]
    [Description("A reagent slime is drainable and bleeds the same liquid. An emagged recycler must not get it out twice.")]
    public async Task RecyclerDoesNotDoubleLiquid()
    {
        await PrepareVictim("ReagentSlime");
        EntityUid recycler = default;
        await Server.WaitAssertion(() =>
        {
            recycler = SEntMan.SpawnAtPosition("Recycler", _coords);
            SEntMan.GetComponent<ApcPowerReceiverComponent>(recycler).NeedsPower = false;
            SEntMan.EnsureComponent<EmaggedComponent>(recycler).EmagType = EmagType.Interaction;
        });
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var reclaimer = SEntMan.GetComponent<MaterialReclaimerComponent>(recycler);
            _reclaimer.SetReclaimerEnabled(recycler, true, reclaimer);
            Assert.That(_reclaimer.CanDamageAndGib(recycler, _victim, reclaimer));
            Assert.That(_solutions.TryGetDrainableSolution(_victim, out _, out var liquid));
            var before = liquid!.GetTotalPrototypeQuantity("Water");
            Assert.That(before, Is.GreaterThan(FixedPoint2.Zero));

            _reclaimer.Reclaim(recycler, _victim, 1f, reclaimer);
            Assert.That(SEntMan.IsQueuedForDeletion(_victim));

            var spilled = FixedPoint2.Zero;
            foreach (var puddle in OnMap<PuddleComponent>())
            {
                Assert.That(_solutions.TryGetSolution(puddle, "puddle", out _, out var solution));
                spilled += solution!.GetTotalPrototypeQuantity("Water");
            }

            Assert.That(spilled.Float(), Is.EqualTo(before.Float()).Within(1f));
        });
    }

    [Test]
    [Description("People inside a dragon come out, both when it is gibbed for having no rift and when it is torn apart, and can revive themselves again.")]
    public async Task SwallowedPeople([Values] bool withoutRift)
    {
        await PrepareVictim();
        EntityUid dragon = default;
        await Server.WaitAssertion(() =>
        {
            dragon = SEntMan.SpawnAtPosition("MobDragon", _coords);
            var stomach = SEntMan.GetComponent<DevourerComponent>(dragon).Stomach;
            Assert.That(_containers.Insert(_victim, stomach));
            SEntMan.EnsureComponent<PreventSelfRevivalComponent>(_victim);

            if (withoutRift)
                SEntMan.GetComponent<DragonComponent>(dragon).RiftAccumulator = 10000f;
            else
                _body.GibBody(dragon);
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(SEntMan.Deleted(dragon));
            Assert.That(SEntMan.Deleted(_victim), Is.False, "The dragon took the people inside with it.");
            Assert.That(_containers.IsEntityInContainer(_victim), Is.False);
            Assert.That(SEntMan.HasComponent<PreventSelfRevivalComponent>(_victim), Is.False);
        }));
    }

    [Test]
    [Description("A dragon without a rift leaves its limbs, except for the chest, and its organs.")]
    public async Task RemainsOfTheDragon()
    {
        EntityUid dragon = default;
        EntityUid[] remains = [];
        await Prepare();
        await Server.WaitAssertion(() =>
        {
            dragon = SEntMan.SpawnAtPosition("MobDragon", _coords);
            var chest = _body.GetRootPartOrNull(dragon)!.Value;
            remains = _body.GetBodyChildren(dragon).Select(limb => limb.Id).Where(limb => limb != chest)
                .Concat(_body.GetBodyOrgans(dragon).Select(organ => organ.Id))
                .ToArray();
            Assert.That(remains, Has.Length.EqualTo(8));
            SEntMan.GetComponent<DragonComponent>(dragon).RiftAccumulator = 10000f;
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(SEntMan.Deleted(dragon));
            foreach (var part in remains)
            {
                Assert.That(SEntMan.EntityExists(part), "Something of the dragon is gone.");
                Assert.That(!SEntMan.EntityExists(part) || !_containers.IsEntityInContainer(part));
            }
        }));
    }
}
