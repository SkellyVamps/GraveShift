using Content.Shared.Administration.Logs;
using Content.Shared.Alert; // Goobstation
using Content.Shared.Atmos.Components;
using Content.Shared.Database;
using Content.Shared.IgnitionSource;
using Content.Shared.Toggleable;
using JetBrains.Annotations;

namespace Content.Shared.Atmos.EntitySystems;

public abstract partial class FlammableSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private ISharedAdminLogManager _adminLogger = default!;
    [Dependency] protected SharedIgnitionSourceSystem IgnitionSourceSystem = default!;
    [Dependency] private AlertsSystem _alerts = default!; // Goobstation

    /// <summary>
    /// Adjusts the firestacks of an entity by a value.
    /// </summary>
    [PublicAPI]
    public void AdjustFireStacks(Entity<FlammableComponent?> ent, float relativeFireStacks, bool ignite = false, float fireProtectionPenetration = 0f) // Goob edit
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        SetFireStacks(ent, ent.Comp.FireStacks + relativeFireStacks, ignite, fireProtectionPenetration); // Goob edit
    }

    /// <summary>
    /// Directly sets the firestacks of an entity to some value.
    /// </summary>
    [PublicAPI]
    public void SetFireStacks(Entity<FlammableComponent?> ent, float stacks, bool ignite = false, float fireProtectionPenetration = 0f) // Goob edit
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        // Goob start
        if (stacks <= ent.Comp.FireStacks)
            fireProtectionPenetration = MathF.Max(ent.Comp.FireProtectionPenetration, fireProtectionPenetration);

        if (stacks > 0)
            fireProtectionPenetration = MathHelper.Lerp(ent.Comp.FireProtectionPenetration, fireProtectionPenetration, 1f - ent.Comp.FireStacks / stacks);

        fireProtectionPenetration = Math.Clamp(fireProtectionPenetration, 0f, 1f);
        ent.Comp.FireProtectionPenetration = fireProtectionPenetration;
        // Goob end

        ent.Comp.FireStacks = MathF.Min(MathF.Max(ent.Comp.MinimumFireStacks, stacks), ent.Comp.MaximumFireStacks);
        DirtyField(ent, ent.Comp, nameof(FlammableComponent.FireStacks));

        if (ent.Comp.FireStacks <= 0)
        {
            TryExtinguish((ent, ent.Comp));
        }
        else if (ignite) // Goob - fix ignite being ignored&unused
        {
            Ignite(ent);
        }
        else
        {
            ent.Comp.OnFire |= ignite;
            DirtyField(ent, ent.Comp, nameof(FlammableComponent.OnFire));

            UpdateAppearance((ent, ent.Comp, null));
        }
    }

    /// <summary>
    /// Extinguishes an entity if it can be extinguished.
    /// </summary>
    /// <returns>
    /// Whether <paramref name="ent"/> was extinguished.
    /// </returns>
    [PublicAPI]
    public bool TryExtinguish(Entity<FlammableComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        if (!ent.Comp.OnFire || !ent.Comp.CanExtinguish)
        {
            // Goob - EE https://github.com/Simple-Station/Einstein-Engines/pull/2462
            // Nothing is burning, so it does not need fire updates.
            if (!ent.Comp.OnFire)
                RemCompDeferred<OnFireComponent>(ent.Owner);

            return false;
        }

        RemCompDeferred<OnFireComponent>(ent.Owner); // Goob - EE https://github.com/Simple-Station/Einstein-Engines/pull/2462

        _adminLogger.Add(LogType.Flammable, $"{ToPrettyString(ent):entity} stopped being on fire damage");

        ent.Comp.OnFire = false;
        DirtyField(ent, ent.Comp, nameof(FlammableComponent.OnFire));

        ent.Comp.FireStacks = 0;
        DirtyField(ent, ent.Comp, nameof(FlammableComponent.FireStacks));

        ent.Comp.FireProtectionPenetration = 0f; // Goob - fire prot

        IgnitionSourceSystem.SetIgnited(ent.Owner, false);

        var extinguished = new ExtinguishedEvent();
        RaiseLocalEvent(ent, ref extinguished);

        UpdateAppearance((ent, ent.Comp, null));
        _alerts.ClearAlert(ent.Owner, ent.Comp.FireAlert); // Goob - Fix Fire Alert
        return true;
    }

    /// <summary>
    /// Ignites the entity.
    /// </summary>
    [PublicAPI]
    public void Ignite(Entity<FlammableComponent?> ent, EntityUid? ignitionSource = null, EntityUid? ignitionSourceUser = null) // Goobstation - ignition source is now nullable
    {
        if (!Resolve(ent, ref ent.Comp, false)) // Lavaland Change: SHUT THE FUCK UP FLAMMABLE
            return;

        EnsureComp<OnFireComponent>(ent.Owner); // Goob - EE https://github.com/Simple-Station/Einstein-Engines/pull/2462

        if (ent.Comp.AlwaysCombustible)
        {
            ent.Comp.FireStacks = Math.Max(ent.Comp.FirestacksOnIgnite, ent.Comp.FireStacks);
            DirtyField(ent, ent.Comp, nameof(FlammableComponent.FireStacks));
        }

        if (ent.Comp.FireStacks > 0 && !ent.Comp.OnFire)
        {
            if (!HasOxygen(ent))
                return;

            if (ignitionSourceUser != null)
                _adminLogger.Add(LogType.Flammable, $"{ToPrettyString(ent):target} set on fire by {ToPrettyString(ignitionSourceUser.Value):actor} with {ToPrettyString(ignitionSource):tool}");
            else if (ignitionSource != null) // Goob - nullable
                _adminLogger.Add(LogType.Flammable, $"{ToPrettyString(ent):target} set on fire by {ToPrettyString(ignitionSource):actor}");
            ent.Comp.OnFire = true;
            DirtyField(ent, ent.Comp, nameof(FlammableComponent.OnFire));

            var extinguished = new IgnitedEvent();
            RaiseLocalEvent(ent, ref extinguished);
        }

        UpdateAppearance((ent, ent.Comp, null));
    }

    /// <summary>
    /// Updates the appearance of an entity with <see cref="FlammableComponent"/> to reflect it's current state.
    /// </summary>
    public void UpdateAppearance(Entity<FlammableComponent?, AppearanceComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp1, ref ent.Comp2))
            return;

        _appearance.SetData(ent, FireVisuals.OnFire, ent.Comp1.OnFire, ent.Comp2);
        _appearance.SetData(ent, FireVisuals.FireStacks, ent.Comp1.FireStacks, ent.Comp2);

        if (ent.Comp1.Displacement != null)
            _appearance.SetData(ent, FireVisuals.FireDisplacement, ent.Comp1.Displacement.Value.Id, ent.Comp2);
        else
            _appearance.RemoveData(ent, FireVisuals.FireDisplacement);

        // Also enable toggleable-light visuals
        // This is intended so that matches & candles can re-use code for un-shaded layers on in-hand sprites.
        // However, this could cause conflicts if something is ACTUALLY both a toggleable light and flammable.
        // if that ever happens, then fire visuals will need to implement their own in-hand sprite management.
        _appearance.SetData(ent, ToggleableVisuals.Enabled, ent.Comp1.OnFire, ent.Comp2);
    }

    public void CopyComponent(Entity<FlammableComponent?> entity, EntityUid clone)
    {
        if (!Resolve(entity, ref entity.Comp, false))
            return;

        // Don't clone being on fire here.
        var cloneComp = EnsureComp<FlammableComponent>(clone);
        cloneComp.Displacement = entity.Comp.Displacement;
        cloneComp.AlwaysCombustible = entity.Comp.AlwaysCombustible;
        cloneComp.CanExtinguish = entity.Comp.CanExtinguish;
        cloneComp.Damage = new(entity.Comp.Damage);
        cloneComp.FirestackFade = entity.Comp.FirestackFade;
        cloneComp.FirestacksOnIgnite = entity.Comp.FirestacksOnIgnite;
        cloneComp.MaximumFireStacks = entity.Comp.MaximumFireStacks;
        cloneComp.MinimumFireStacks = entity.Comp.MinimumFireStacks;
        cloneComp.ResistTime = entity.Comp.ResistTime;
        Dirty(clone, cloneComp);

        UpdateAppearance((clone, cloneComp, null));
    }

    /// <summary>
    /// Whether there is enough oxygen for the entity to burn.
    /// </summary>
    protected virtual bool HasOxygen(Entity<FlammableComponent?> ent)
    {
        // Only the server can check for oxygen.
        return true;
    }
}
