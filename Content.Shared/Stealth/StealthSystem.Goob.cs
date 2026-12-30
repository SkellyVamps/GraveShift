// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Stealth.Components;

namespace Content.Shared.Stealth;

// Goobstation - Goob's stealth additions (was in StealthSystem.cs) on top of official's stealth refactor (#46932).
// Official split stealth into a provider (StealthComponent, on the mob itself if Innate, or on clothing/items)
// and the cloaked state (InStealthComponent, on the cloaked entity). StealthOnMoveComponent is gone:
// movement rates are part of StealthData and are used when StealthData.ChangeOnMovement is true.
public abstract partial class StealthSystem
{
    /// <summary>
    /// Caches Goob's per-provider flags on the cloaked entity.
    /// Attacking / taking damage reveals unless every provider opts out, thermal immunity is granted by any provider.
    /// </summary>
    private void GoobApplyProviderFlags(Entity<InStealthComponent> ent, List<Entity<StealthComponent>> providers)
    {
        var revealOnAttack = false;
        var revealOnDamage = false;
        var thermalsImmune = false;
        var threshold = 0f;

        foreach (var provider in providers)
        {
            if (provider.Comp.Prioritized)
            {
                revealOnAttack = provider.Comp.RevealOnAttack;
                revealOnDamage = provider.Comp.RevealOnDamage;
                thermalsImmune = provider.Comp.ThermalsImmune;
                threshold = provider.Comp.Threshold;
                break;
            }

            revealOnAttack |= provider.Comp.RevealOnAttack;
            revealOnDamage |= provider.Comp.RevealOnDamage;
            thermalsImmune |= provider.Comp.ThermalsImmune;
            threshold = Math.Max(threshold, provider.Comp.Threshold);
        }

        if (ent.Comp.RevealOnAttack != revealOnAttack)
        {
            ent.Comp.RevealOnAttack = revealOnAttack;
            DirtyField(ent, ent.Comp, nameof(InStealthComponent.RevealOnAttack));
        }

        if (ent.Comp.RevealOnDamage != revealOnDamage)
        {
            ent.Comp.RevealOnDamage = revealOnDamage;
            DirtyField(ent, ent.Comp, nameof(InStealthComponent.RevealOnDamage));
        }

        if (ent.Comp.ThermalsImmune != thermalsImmune)
        {
            ent.Comp.ThermalsImmune = thermalsImmune;
            DirtyField(ent, ent.Comp, nameof(InStealthComponent.ThermalsImmune));
        }

        if (!MathHelper.CloseTo(ent.Comp.Threshold, threshold))
        {
            ent.Comp.Threshold = threshold;
            DirtyField(ent, ent.Comp, nameof(InStealthComponent.Threshold));
        }
    }

    /// <summary>
    /// Gives the entity its own (innate) stealth that does not change with movement and returns the provider component.
    /// This is what "StealthComponent without StealthOnMoveComponent" was before the refactor.
    /// </summary>
    /// <param name="visibility">If not null, the fixed visibility to use. -1.5 is fully invisible, 1 is fully visible.</param>
    public StealthComponent EnsureStaticStealth(EntityUid uid, float? visibility = null)
    {
        var stealth = EnsureComp<StealthComponent>(uid);
        stealth.Data.ChangeOnMovement = false;
        if (visibility != null)
            stealth.Data.Visibility = visibility;
        Dirty(uid, stealth);

        RefreshTargetStealth((uid, stealth));

        if (visibility != null && TryComp<InStealthComponent>(uid, out var inStealth))
            SetVisibility(uid, visibility.Value, inStealth);

        return stealth;
    }

    /// <summary>
    /// Gives the entity its own (innate) stealth that fades in while standing still and fades out when moving.
    /// This is what "StealthComponent + StealthOnMoveComponent" was before the refactor.
    /// Null arguments keep the current value.
    /// </summary>
    public StealthComponent EnsureMovementStealth(
        EntityUid uid,
        float? passiveVisibilityRate = null,
        float? movementVisibilityRate = null,
        TimeSpan? noMoveTime = null,
        bool? breakOnMove = null)
    {
        var stealth = EnsureComp<StealthComponent>(uid);
        stealth.Data.ChangeOnMovement = true;
        stealth.Data.PassiveVisibilityRate = passiveVisibilityRate ?? stealth.Data.PassiveVisibilityRate;
        stealth.Data.MovementVisibilityRate = movementVisibilityRate ?? stealth.Data.MovementVisibilityRate;
        stealth.Data.NoMoveTime = noMoveTime ?? stealth.Data.NoMoveTime;
        stealth.Data.BreakOnMove = breakOnMove ?? stealth.Data.BreakOnMove;
        Dirty(uid, stealth);

        RefreshTargetStealth((uid, stealth));
        return stealth;
    }

    /// <summary>
    /// Sets the visibility of an entity cloaked by its own <see cref="StealthComponent"/>.
    /// For a provider that does not change with movement the value is also stored as its fixed visibility.
    /// Does nothing to the cloak if the entity is not currently cloaked.
    /// </summary>
    public void SetVisibility(EntityUid uid, float value, StealthComponent stealth)
    {
        if (!stealth.Data.ChangeOnMovement && stealth.Data.Visibility != value)
        {
            stealth.Data.Visibility = value;
            Dirty(uid, stealth);
        }

        if (TryComp<InStealthComponent>(uid, out var inStealth))
            SetVisibility(uid, value, inStealth);
    }

    /// <summary>
    /// <see cref="ModifyVisibility(EntityUid, float, InStealthComponent?)"/> for callers that only know the provider.
    /// </summary>
    public void ModifyVisibility(EntityUid uid, float delta, StealthComponent stealth)
    {
        if (TryComp<InStealthComponent>(uid, out var inStealth))
            ModifyVisibility(uid, delta, inStealth);
    }

    /// <summary>
    /// <see cref="GetVisibility(EntityUid, InStealthComponent?)"/> for callers that only know the provider.
    /// Returns 1 (fully visible) if the entity is not currently cloaked.
    /// </summary>
    public float GetVisibility(EntityUid uid, StealthComponent stealth)
    {
        return TryComp<InStealthComponent>(uid, out var inStealth) ? GetVisibility(uid, inStealth) : 1f;
    }

    /// <summary>
    /// Returns true if the entity is currently cloaked by anything.
    /// </summary>
    public bool IsStealthed(EntityUid uid)
    {
        return HasComp<InStealthComponent>(uid);
    }

    public void SetThermalsImmune(EntityUid uid, bool value, StealthComponent? comp = null)
    {
        if (!Resolve(uid, ref comp))
            return;

        comp.ThermalsImmune = value;
        Dirty(uid, comp);
        RefreshTargetStealth((uid, comp));
    }

    public void SetRevealOnAttack(Entity<StealthComponent> ent, bool state)
    {
        ent.Comp.RevealOnAttack = state;
        Dirty(ent);
        RefreshTargetStealth(ent);
    }

    public void SetRevealOnDamage(Entity<StealthComponent> ent, bool state)
    {
        ent.Comp.RevealOnDamage = state;
        Dirty(ent);
        RefreshTargetStealth(ent);
    }
}
