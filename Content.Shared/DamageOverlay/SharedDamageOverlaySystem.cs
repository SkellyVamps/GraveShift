using Content.Shared.Damage.Components;
using Content.Shared._Shitmed.Medical.Surgery.Consciousness.Components; // Shitmed Change
using Content.Shared._Shitmed.Medical.Surgery.Consciousness.Systems; // Shitmed Change
using Content.Shared.Body.Components; // Shitmed Change
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Traits.Assorted;

namespace Content.Shared.DamageOverlay;

/// <summary>
/// A system that updates the damage overlay when a player's damage changes.
/// </summary>
public abstract partial class SharedDamageOverlaySystem : EntitySystem
{
    [Dependency] private MobThresholdSystem _mobThresholdSystem = default!;
    [Dependency] private ConsciousnessSystem _consciousness = default!; // Shitmed Change
    [Dependency] private StatusEffectsSystem _statusEffects = default!;

    [Dependency] private EntityQuery<BodyComponent> _bodyQuery = default!; // Shitmed Change
    [Dependency] private EntityQuery<ConsciousnessComponent> _consciousnessQuery = default!; // Shitmed Change
    [Dependency] private EntityQuery<DamageableComponent> _damageableQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<MobThresholdsComponent> _thresholdsQuery = default!;

    [SubscribeLocalEvent]
    protected virtual void OnStartup(Entity<DamageOverlayComponent> entity, ref ComponentStartup args)
    {
        EnsureOverlay(entity);
        UpdateOverlays(entity);
    }

    [SubscribeLocalEvent]
    private void OnMobStateChanged(Entity<DamageOverlayComponent> entity, ref MobStateChangedEvent args)
    {
        UpdateOverlays(entity, args.Component);
    }

    protected void ClearOverlay(Entity<DamageOverlayComponent> entity)
    {
        entity.Comp.CurrentState = MobState.Alive;
        entity.Comp.DeadLevel = 0f;
        entity.Comp.CritLevel = 0f;
        entity.Comp.PainLevel = 0f;
        entity.Comp.OxygenLevel = 0f;

        DirtyField(entity, entity.Comp, nameof(DamageOverlayComponent.CurrentState));
        DirtyField(entity, entity.Comp, nameof(DamageOverlayComponent.PainLevel));
        DirtyField(entity, entity.Comp, nameof(DamageOverlayComponent.OxygenLevel));
        DirtyField(entity, entity.Comp, nameof(DamageOverlayComponent.CritLevel));
        DirtyField(entity, entity.Comp, nameof(DamageOverlayComponent.DeadLevel));
    }

    // Goob - official's version uses InjurableComponent which this fork doesn't have.
    // Ported Goob's DamageOverlayUiController logic: Shitmed bodies use consciousness, everything else uses damageable.
    // MobThresholdChecked is a network event here (Shitmed), the client system recalculates for the local entity on it.
    protected void UpdateOverlays(Entity<DamageOverlayComponent> entity,
        MobStateComponent? mobState = null,
        BodyComponent? body = null,
        DamageableComponent? damageable = null,
        MobThresholdsComponent? thresholds = null)
    {
        if (mobState == null && !_mobStateQuery.TryComp(entity, out mobState) ||
            thresholds == null && !_thresholdsQuery.TryComp(entity, out thresholds) ||
            body == null && !_bodyQuery.TryComp(entity, out body)
            && damageable == null && !_damageableQuery.TryComp(entity, out damageable))
            return;

        if (!thresholds.ShowOverlays)
        {
            ClearOverlay(entity);
            return; //this entity intentionally has no overlays
        }

        entity.Comp.CurrentState = mobState.CurrentState;

        if (body == null && damageable != null)
        {
            if (!_mobThresholdSystem.TryGetIncapThreshold(entity, out var foundThreshold, thresholds))
                return; //this entity cannot die or crit!!

            var critThreshold = foundThreshold.Value;
            switch (mobState.CurrentState)
            {
                case MobState.Alive:
                {
                    FixedPoint2 painLevel = 0;
                    entity.Comp.PainLevel = 0;
                    if (damageable.DamagePerGroup.TryGetValue("Brute", out var bruteDamage))
                        entity.Comp.PainLevel = FixedPoint2.Min(1f, bruteDamage / critThreshold).Float();

                    if (damageable.DamagePerGroup.TryGetValue("Airloss", out var oxyDamage))
                        entity.Comp.OxygenLevel = FixedPoint2.Min(1f, oxyDamage / critThreshold).Float();

                    if (!_statusEffects.TryEffectsWithComp<PainNumbnessStatusEffectComponent>(entity, out _))
                    {
                        foreach (var painDamageType in damageable.PainDamageGroups)
                        {
                            damageable.DamagePerGroup.TryGetValue(painDamageType, out var painDamage);
                            painLevel += painDamage;
                        }

                        entity.Comp.PainLevel = FixedPoint2.Min(1f, painLevel / critThreshold).Float();
                    }

                    if (entity.Comp.PainLevel < 0.05f) // Don't show damage overlay if they're near enough to max.
                        entity.Comp.PainLevel = 0;

                    entity.Comp.CritLevel = 0;
                    entity.Comp.DeadLevel = 0;
                    break;
                }
                case MobState.Critical:
                {
                    if (!_mobThresholdSystem.TryGetDeadPercentage(entity,
                            FixedPoint2.Max(0.0, _mobThresholdSystem.CheckVitalDamage(entity, damageable)), // GoobStation
                            out var critLevel))
                        return;

                    entity.Comp.CritLevel = critLevel.Value.Float();
                    entity.Comp.PainLevel = 0;
                    entity.Comp.DeadLevel = 0;
                    break;
                }
                case MobState.Dead:
                {
                    entity.Comp.PainLevel = 0;
                    entity.Comp.CritLevel = 0;
                    break;
                }
            }
        }
        else if (body != null)
        {
            // Shitmed Change
            if (!_consciousnessQuery.TryComp(entity, out var consciousness))
                return;

            switch (mobState.CurrentState)
            {
                case MobState.Alive:
                {
                    entity.Comp.CritLevel = 0;
                    entity.Comp.DeadLevel = 0;

                    if (consciousness.Consciousness <= 0 || consciousness.Consciousness >= consciousness.Cap)
                    {
                        entity.Comp.PainLevel = 0;
                        break;
                    }

                    entity.Comp.PainLevel = FixedPoint2.Min(1f,
                            (consciousness.Cap - consciousness.Consciousness) / (consciousness.Cap - consciousness.Threshold))
                        .Float();

                    if (_consciousness.TryGetNerveSystem(entity, out var nerveSys) &&
                        _consciousness.TryGetConsciousnessModifier(entity, nerveSys.Value, out var modifier, "Suffocation"))
                    {
                        entity.Comp.OxygenLevel = FixedPoint2.Min(1f, modifier.Value.Change / (consciousness.Cap - consciousness.Threshold)).Float();
                    }

                    if (entity.Comp.PainLevel < 0.05f) // Don't show damage overlay if they're near enough to max.
                        entity.Comp.PainLevel = 0;

                    break;
                }
                case MobState.Critical:
                {
                    entity.Comp.CritLevel = FixedPoint2.Min(1f,
                            (consciousness.Threshold - consciousness.Consciousness) / consciousness.Threshold)
                        .Float();

                    entity.Comp.PainLevel = 0;
                    entity.Comp.DeadLevel = 0;
                    break;
                }
                case MobState.Dead:
                {
                    entity.Comp.PainLevel = 0;
                    entity.Comp.CritLevel = 0;
                    break;
                }
            }
        }

        DirtyField(entity, entity.Comp, nameof(DamageOverlayComponent.CurrentState));
        DirtyField(entity, entity.Comp, nameof(DamageOverlayComponent.PainLevel));
        DirtyField(entity, entity.Comp, nameof(DamageOverlayComponent.OxygenLevel));
        DirtyField(entity, entity.Comp, nameof(DamageOverlayComponent.CritLevel));
        DirtyField(entity, entity.Comp, nameof(DamageOverlayComponent.DeadLevel));
    }

    protected virtual void EnsureOverlay(Entity<DamageOverlayComponent> entity) { }
}
