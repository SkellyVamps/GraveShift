// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.Projectiles;
using Content.Goobstation.Common._GraveShift.StatusEffects; // GraveShift
using Content.Shared.Throwing;

namespace Content.Shared._White.Collision.Blur;

public sealed class BlurOnCollideSystem : EntitySystem
{
    [Dependency] private readonly Content.Shared.StatusEffectNew.StatusEffectsSystem _statusNew = default!; // GraveShift - official blindness status effect

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BlurOnCollideComponent, ProjectileHitEvent>(OnProjectileHit);
        SubscribeLocalEvent<BlurOnCollideComponent, ThrowDoHitEvent>(OnEntityHit);
    }

    private void OnEntityHit(Entity<BlurOnCollideComponent> ent, ref ThrowDoHitEvent args)
    {
        ApplyEffects(args.Target, ent.Comp);
    }

    private void OnProjectileHit(Entity<BlurOnCollideComponent> ent, ref ProjectileHitEvent args)
    {
        ApplyEffects(args.Target, ent.Comp);
    }

    private void ApplyEffects(EntityUid target, BlurOnCollideComponent component)
    {
        if (component.BlurTime > TimeSpan.Zero)
        {
            _statusNew.TryUpdateStatusEffectDuration(target, TimedStatusEffects.BlurryVision, component.BlurTime);
        }

        if (component.BlindTime > TimeSpan.Zero)
        {
            _statusNew.TryUpdateStatusEffectDuration(target, BlindnessSystem.BlindingStatusEffect, component.BlindTime);
        }
    }
}
