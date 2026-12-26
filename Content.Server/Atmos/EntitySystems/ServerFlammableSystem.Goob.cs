using Content.Goobstation.Common.Atmos;
using Content.Goobstation.Common.CCVar;
using Content.Server._Goobstation.Wizard.Systems;
using Content.Server.Atmos.Components;
using Content.Server.Damage.Components;
using Content.Shared.Atmos.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Damage.Systems;
using Content.Shared.Projectiles;
using Robust.Shared.Configuration;

namespace Content.Server.Atmos.EntitySystems;

// Goobstation - Goob's additions to the flammable system. Official moved FlammableSystem to
// Content.Shared (public API) with ServerFlammableSystem on top, so this partial now extends the server class.
public sealed partial class ServerFlammableSystem
{
    [Dependency] private IConfigurationManager _cfg = default!;

    [Dependency] private SpellbladeSystem _spellblade = default!;
    [Dependency] private SharedBodySystem _body = default!;

    private int _addHeatFirestack; // GraveShift - set from the cvar
    private void InitializeGoob()
    {

        SubscribeLocalEvent<FlammableComponent, GetFireStateEvent>(OnGetFireStateEvent);
        SubscribeLocalEvent<IgniteOnCollideComponent, ProjectileHitEvent>(OnProjectileHit);
        SubscribeLocalEvent<IgniteOnHeatDamageComponent, DamageChangedEvent>(OnDamageChanged);

        Subs.CVar(_cfg, GoobCVars.FireStackHeat, value => _addHeatFirestack = value, true);
    }

    private void OnProjectileHit(Entity<IgniteOnCollideComponent> ent, ref ProjectileHitEvent args) // Goobstation
    {
        var otherEnt = args.Target;

        if (!TryComp(otherEnt, out FlammableComponent? flammable))
            return;

        flammable.FireStacks += ent.Comp.FireStacks;
        Ignite((otherEnt, flammable), ent);
        ent.Comp.Count--;

        if (ent.Comp.Count == 0)
            RemCompDeferred<IgniteOnCollideComponent>(ent);
    }

    private void OnGetFireStateEvent(Entity<FlammableComponent> ent, ref GetFireStateEvent args)
    {
        args.OnFire = ent.Comp.OnFire;
    }
}
