using Content.Shared.StatusEffectNew;
using Content.Shared.Whitelist;
using Robust.Shared.Physics.Events;

namespace Content.Goobstation.Shared.Wraith.Collisions;

public abstract partial class SharedStatusEffectOnCollideGhostSystem : EntitySystem
{
    [Dependency] private StatusEffectsSystem _statusEffectsSystem = default!;
    [Dependency] private EntityWhitelistSystem _entityWhitelist = default!;
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StatusEffectOnCollideGhostComponent, StartCollideEvent>(OnCollide);
    }

    private void OnCollide(Entity<StatusEffectOnCollideGhostComponent> ent, ref StartCollideEvent args)
    {
        if (ent.Comp.Whitelist is {} whitelist
            && !_entityWhitelist.IsValid(whitelist, args.OtherEntity))
            return;

        // GraveShift - new status effects
        if (ent.Comp.Refresh)
            _statusEffectsSystem.TryUpdateStatusEffectDuration(args.OtherEntity, ent.Comp.StatusEffect, ent.Comp.Duration);
        else
            _statusEffectsSystem.TryAddStatusEffectDuration(args.OtherEntity, ent.Comp.StatusEffect, ent.Comp.Duration);

        var ev = new StatusEffectOnCollideEvent(ent.Comp.Duration);
        RaiseLocalEvent(args.OtherEntity, ref ev);
    }
}
