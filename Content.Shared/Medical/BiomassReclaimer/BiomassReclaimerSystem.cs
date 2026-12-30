using Content.Shared.Audio;
using Content.Shared.Body.Components;
using Content.Shared.Botany.Items.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Construction.Components;
using Content.Shared.DoAfter;
using Content.Shared.DragDrop;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Jittering;
using Content.Shared.Materials;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Random.Helpers;
using Content.Shared.Storage; // Goobstation
using Content.Shared.Throwing;
using Content.Shared.Tools.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared.Medical.BiomassReclaimer;

public abstract partial class BiomassReclaimerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAmbientSoundSystem _ambientSound = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedJitteringSystem _jittering = default!;
    [Dependency] private SharedMaterialStorageSystem _material = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedPowerReceiverSystem _powerReceiver = default!;
    [Dependency] private SharedPuddleSystem _puddle = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrowingSystem _throwing = default!;

    [Dependency] protected EntityQuery<PhysicsComponent> PhysicsQuery;
    [Dependency] private EntityQuery<TransformComponent> _transformQuery;
    [Dependency] private EntityQuery<ProduceComponent> _produceQuery;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery;
    [Dependency] private EntityQuery<ActiveBiomassReclaimerComponent> _activeQuery;
    [Dependency] private EntityQuery<BiomassReclaimerComponent> _reclaimerQuery;
    [Dependency] private EntityQuery<BloodstreamComponent> _bloodstreamQuery;
    [Dependency] private EntityQuery<ToolRefinableComponent> _refinableQuery;
    [Dependency] private EntityQuery<StorageComponent> _storageQuery; // Goobstation

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<ActiveBiomassReclaimerComponent, BiomassReclaimerComponent>();
        while (query.MoveNext(out var uid, out var active, out var reclaimer))
        {
            if (active.PowerLossTime != null)
                continue;

            UpdateMess((uid, reclaimer, active));

            if (_timing.CurTime < active.ProcessingEndTime)
                continue;

            FinishProcessing((uid, reclaimer, active));
        }
    }

    private void UpdateMess(Entity<BiomassReclaimerComponent, ActiveBiomassReclaimerComponent> ent)
    {
        var (uid, reclaimer, active) = ent;
        if (_timing.CurTime < active.NextMessTime)
            return;

        var random = SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(uid));
        if (random.Prob(reclaimer.BloodSpillChance) && active.BloodReagents is { } blood)
            _puddle.TrySpillAt(uid, blood, out _);

        // Throwing is not predicted yet.
        if (_net.IsServer && random.Prob(reclaimer.ItemThrowChance) && active.SpawnedEntities.Count > 0)
        {
            var thrown = SpawnAtPosition(
                random.Pick(active.SpawnedEntities).PrototypeId?.Id,
                _transformQuery.GetComponent(uid).Coordinates);

            _throwing.TryThrow(thrown, random.NextVector2Box(30f, 30f), random.NextFloat(reclaimer.ItemThrowMinSpeed, reclaimer.ItemThrowMaxSpeed),
                predicted: false); // Trauma
        }

        active.NextMessTime += reclaimer.RandomMessInterval;
        Dirty(uid, active);
    }

    [SubscribeLocalEvent]
    private void OnSuicideByEnvironment(Entity<BiomassReclaimerComponent> ent, ref SuicideByEnvironmentEvent args)
    {
        if (args.Handled || _activeQuery.HasComp(ent) || !_powerReceiver.IsPowered(ent.Owner))
            return;

        if (!PhysicsQuery.TryComp(args.Victim, out var physics))
            return;

        _popup.PopupEntity(Loc.GetString("biomass-reclaimer-suicide-others", ("victim", Identity.Entity(args.Victim, EntityManager))),
            ent,
            PopupType.LargeCaution);
        StartProcessing((args.Victim, physics), ent);
        args.Handled = true;
    }

    [SubscribeLocalEvent]
    private void OnInit(Entity<ActiveBiomassReclaimerComponent> ent, ref ComponentInit args)
    {
        if (_timing.ApplyingState || ent.Comp.PowerLossTime != null)
            return;

        if (_reclaimerQuery.TryComp(ent, out var reclaimer))
            StartRunningEffects((ent.Owner, reclaimer));
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<ActiveBiomassReclaimerComponent> ent, ref ComponentShutdown args)
    {
        if (_timing.ApplyingState)
            return;

        StopRunningEffects(ent);
    }

    [SubscribeLocalEvent]
    private void OnPowerChanged(Entity<BiomassReclaimerComponent> ent, ref PowerChangedEvent args)
    {
        if (_timing.ApplyingState || !_activeQuery.TryComp(ent, out var active))
            return;

        if (args.Powered)
            ResumeProcessing((ent.Owner, ent.Comp, active));
        else
            PauseProcessing((ent.Owner, active));
    }

    private void PauseProcessing(Entity<ActiveBiomassReclaimerComponent> ent)
    {
        if (ent.Comp.PowerLossTime == null)
        {
            ent.Comp.PowerLossTime = _timing.CurTime;
            Dirty(ent);
        }

        StopRunningEffects(ent);
    }

    private void ResumeProcessing(Entity<BiomassReclaimerComponent, ActiveBiomassReclaimerComponent> ent)
    {
        var (uid, reclaimer, active) = ent;
        if (active.PowerLossTime is not { } powerLossTime)
            return;

        var pauseDuration = _timing.CurTime - powerLossTime;
        active.ProcessingEndTime += pauseDuration;
        active.NextMessTime += pauseDuration;
        active.PowerLossTime = null;
        Dirty(uid, active);
        StartRunningEffects((uid, reclaimer));
        PlayStartupSound((uid, reclaimer));
    }

    private void StartRunningEffects(Entity<BiomassReclaimerComponent> ent)
    {
        _jittering.AddJitter(ent, ent.Comp.JitterAmplitude, ent.Comp.JitterFrequency);
        _ambientSound.SetAmbience(ent, true);
    }

    private void PlayStartupSound(Entity<BiomassReclaimerComponent> ent)
    {
        if (_net.IsServer)
            _audio.PlayPvs(ent.Comp.StartupSound, ent);
    }

    private void StopRunningEffects(EntityUid uid)
    {
        RemComp<JitteringComponent>(uid);
        _ambientSound.SetAmbience(uid, false);
    }

    protected void StartProcessing(Entity<PhysicsComponent> toProcess, Entity<BiomassReclaimerComponent> ent)
    {
        // Goobstation start - a storage item (plant bag, etc.) feeds all of its processable contents at once.
        // Callers have already validated toProcess itself (or it is a storage item being used as a feeder).
        var targets = new List<Entity<PhysicsComponent>>();
        var processSelf = IsValidTarget(toProcess);
        if (processSelf)
            targets.Add(toProcess);

        if (_storageQuery.TryComp(toProcess, out var storage))
        {
            foreach (var item in new List<EntityUid>(storage.StoredItems.Keys))
            {
                if (ValidateInsertion(ent, item) == BiomassReclaimerInsertResult.Success && PhysicsQuery.TryComp(item, out var itemPhysics))
                    targets.Add((item, itemPhysics));
                else if (processSelf) // If the container itself is being processed, drop non-processable contents
                    _transform.DropNextTo(item, ent.Owner);
            }
        }

        // Check in case we would start processing zero items, for example by using an empty container
        if (targets.Count == 0)
            return;

        var active = AddComp<ActiveBiomassReclaimerComponent>(ent);
        var totalMass = 0f;
        foreach (var target in targets)
        {
            active.ExpectedYield += CalculateYield(target, ent);
            totalMass += target.Comp.FixturesMass;
            CollectMessData(target, (ent.Owner, ent.Comp, active));
            _inventory.DropAllEntitiesInHandOrInventory(target.Owner);
            QueueDel(target);
        }

        active.ProcessingEndTime = _timing.CurTime + TimeSpan.FromSeconds(totalMass * ent.Comp.ProcessingTimePerUnitMass);
        active.NextMessTime = _timing.CurTime;
        Dirty(ent.Owner, active);
        PlayStartupSound(ent);
        // Goobstation end
    }

    private void CollectMessData(EntityUid toProcess, Entity<BiomassReclaimerComponent, ActiveBiomassReclaimerComponent> ent)
    {
        var (_, reclaimer, active) = ent;
        if (_bloodstreamQuery.TryComp(toProcess, out var stream) &&
            _solution.ResolveSolution(toProcess, stream.BloodSolutionName, ref stream.BloodSolution, out var solution) &&
            solution.Volume > 0) // Goobstation - empty bloodstreams don't override an earlier entity's blood
        {
            active.BloodReagents = solution.Clone();
            var scale = active.BloodReagents.Volume <= FixedPoint2.Zero ? 0 : reclaimer.BloodSpillVolume / active.BloodReagents.Volume;
            active.BloodReagents.ScaleSolution(scale);
        }

        if (_refinableQuery.TryComp(toProcess, out var refinable))
            active.SpawnedEntities.AddRange(refinable.RefineResult); // Goobstation - several entities can be processed at once

        Dirty(ent, active);
    }

    private float CalculateYield(Entity<PhysicsComponent> toProcess, Entity<BiomassReclaimerComponent> reclaimer)
    {
        var expectedYield = toProcess.Comp.FixturesMass * reclaimer.Comp.YieldPerUnitMass;
        if (_produceQuery.HasComp(toProcess))
            expectedYield *= reclaimer.Comp.ProduceYieldMultiplier;

        return expectedYield;
    }

    private void FinishProcessing(Entity<BiomassReclaimerComponent, ActiveBiomassReclaimerComponent> ent)
    {
        var (uid, reclaimer, active) = ent;
        var expectedYield = active.ExpectedYield + reclaimer.YieldRemainder;
        var actualYield = (int)expectedYield;
        reclaimer.YieldRemainder = expectedYield - actualYield;
        Dirty(uid, reclaimer);

        _material.SpawnMultipleFromMaterial(actualYield, reclaimer.OutputMaterial, _transformQuery.GetComponent(uid).Coordinates);
        RemCompDeferred<ActiveBiomassReclaimerComponent>(uid);
    }

    [SubscribeLocalEvent]
    private void OnUnanchorAttempt(Entity<ActiveBiomassReclaimerComponent> ent, ref UnanchorAttemptEvent args)
    {
        if (ent.Comp.PowerLossTime == null)
            args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnCanDrop(Entity<BiomassReclaimerComponent> ent, ref CanDropTargetEvent args)
    {
        if (args.Handled)
            return;

        args.CanDrop = IsValidTarget(args.Dragged);
        args.Handled = true;
    }

    [SubscribeLocalEvent]
    private void OnAfterInteractUsing(Entity<BiomassReclaimerComponent> reclaimer, ref AfterInteractUsingEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;

        args.Handled = TryStartInsertion(reclaimer, args.User, args.Used, true);
    }

    [SubscribeLocalEvent]
    private void OnDragDrop(Entity<BiomassReclaimerComponent> reclaimer, ref DragDropTargetEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = TryStartInsertion(reclaimer, args.User, args.Dragged, false);
    }

    private bool TryStartInsertion(Entity<BiomassReclaimerComponent> reclaimer, EntityUid user, EntityUid toProcess, bool needHand)
    {
        // Goobstation - storage items can be used to feed their contents, the delay scales with the total mass
        if (!GoobTryValidateInsertionAndPopup(reclaimer, toProcess, user, out var massToInsert))
            return false;

        var delay = reclaimer.Comp.BaseInsertionDelay * massToInsert;
        return _doAfter.TryStartDoAfter(
            new DoAfterArgs(EntityManager, user, delay, new ReclaimerDoAfterEvent(), reclaimer, target: reclaimer, used: toProcess)
            {
                NeedHand = needHand,
                BreakOnMove = true,
                BreakOnDamage = user != toProcess
            });
    }

    // Goobstation start
    /// <summary>
    /// Like <see cref="TryValidateInsertionAndPopup"/>, but also accepts a storage item that holds at least one
    /// processable entity. Returns the total mass that would be inserted.
    /// </summary>
    protected bool GoobTryValidateInsertionAndPopup(Entity<BiomassReclaimerComponent> reclaimer, EntityUid target, EntityUid user, out float mass)
    {
        mass = 0f;
        if (!PhysicsQuery.TryComp(target, out var physics))
        {
            TryValidateInsertionAndPopup(reclaimer, target, user);
            return false;
        }

        mass = physics.FixturesMass;
        var anyContents = false;
        if (_storageQuery.TryComp(target, out var storage))
        {
            foreach (var item in storage.StoredItems.Keys)
            {
                if (ValidateInsertion(reclaimer, item) != BiomassReclaimerInsertResult.Success || !PhysicsQuery.TryComp(item, out var itemPhysics))
                    continue;

                mass += itemPhysics.FixturesMass;
                anyContents = true;
            }
        }

        if (anyContents && ValidateInsertion(reclaimer, target) is BiomassReclaimerInsertResult.Success or BiomassReclaimerInsertResult.InvalidTarget)
            return true;

        return TryValidateInsertionAndPopup(reclaimer, target, user);
    }
    // Goobstation end

    protected bool TryValidateInsertionAndPopup(Entity<BiomassReclaimerComponent> reclaimer, EntityUid target, EntityUid user)
    {
        var result = ValidateInsertion(reclaimer, target);
        if (GetInsertionFailureLoc(result) is not { } message)
            return true;

        _popup.PopupEntity(Loc.GetString(message), reclaimer, user);
        return false;
    }

    private static LocId? GetInsertionFailureLoc(BiomassReclaimerInsertResult result)
    {
        return result switch
        {
            BiomassReclaimerInsertResult.Success => null,
            BiomassReclaimerInsertResult.InvalidTarget => "biomass-reclaimer-invalid-target",
            BiomassReclaimerInsertResult.Unanchored => "biomass-reclaimer-unanchored",
            BiomassReclaimerInsertResult.Unpowered => "biomass-reclaimer-unpowered",
            BiomassReclaimerInsertResult.TargetAlive => "biomass-reclaimer-safety-enabled",
            BiomassReclaimerInsertResult.Busy => "biomass-reclaimer-busy",
            BiomassReclaimerInsertResult.SoulPresent => "biomass-reclaimer-soul-present",
            _ => throw new ArgumentOutOfRangeException(nameof(result), result, null)
        };
    }

    protected virtual BiomassReclaimerInsertResult ValidateInsertion(Entity<BiomassReclaimerComponent> reclaimer, EntityUid target)
    {
        if (TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target))
            return BiomassReclaimerInsertResult.InvalidTarget;

        if (_activeQuery.HasComp(reclaimer))
            return BiomassReclaimerInsertResult.Busy;

        var isPlant = _produceQuery.HasComp(target);
        if (!IsValidTarget(target))
            return BiomassReclaimerInsertResult.InvalidTarget;

        if (!_transformQuery.GetComponent(reclaimer).Anchored)
            return BiomassReclaimerInsertResult.Unanchored;

        if (!_powerReceiver.IsPowered(reclaimer.Owner))
            return BiomassReclaimerInsertResult.Unpowered;

        return isPlant || !reclaimer.Comp.SafetyEnabled || _mobState.IsDead(target)
            ? BiomassReclaimerInsertResult.Success
            : BiomassReclaimerInsertResult.TargetAlive;
    }

    private bool IsValidTarget(EntityUid target)
    {
        return (_produceQuery.HasComp(target) || _mobStateQuery.HasComp(target)) &&
               PhysicsQuery.HasComp(target);
    }
}
