// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Common.Temperature.Components;
using Content.Server._Goobstation.Wizard.Systems;
using Content.Server.Administration.Logs;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Temperature.Components;
using Content.Shared._DV.CosmicCult.Components; // DeltaV
using Content.Shared._Goobstation.Wizard.Spellblade;
using Content.Shared.Alert;
using Content.Shared.Atmos;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.Inventory;
using Content.Shared.Rejuvenate;
using Content.Shared.Temperature;
using Content.Shared.Projectiles;
using Content.Shared.Temperature.Components;
using Content.Shared.Temperature.HeatContainer;
using Content.Shared.Temperature.Systems;
using Content.Goobstation.Shared.Temperature;
using Content.Goobstation.Common.Temperature; // goob edit

namespace Content.Server.Temperature.Systems;

public sealed partial class TemperatureSystem : SharedTemperatureSystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;

    private EntityQuery<TemperatureImmunityComponent> _immuneQuery; // DeltaV

    [Dependency] private readonly SpellbladeSystem _spellblade = default!; // Goobstation

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TemperatureComponent, AtmosExposedUpdateEvent>(OnAtmosExposedUpdate);
        SubscribeLocalEvent<TemperatureComponent, RejuvenateEvent>(OnRejuvenate);
        Subs.SubscribeWithRelay<TemperatureProtectionComponent, BeforeHeatExchangeEvent>(OnBeforeHeatExchange, held: false);

        SubscribeLocalEvent<InternalTemperatureComponent, MapInitEvent>(OnInit);

        SubscribeLocalEvent<ChangeTemperatureOnCollideComponent, ProjectileHitEvent>(ChangeTemperatureOnCollide);

        SubscribeLocalEvent<SpecialLowTempImmunityComponent, TemperatureImmunityEvent>(OnCheckLowTemperatureImmunity); // Goob edit
        SubscribeLocalEvent<SpecialHighTempImmunityComponent, TemperatureImmunityEvent>(OnCheckHighTemperatureImmunity); // Goob edit
        SubscribeLocalEvent<TemperatureDamageComponent, GetTemperatureThresholdsEvent>(OnGetTemperatureThresholds); // goob edit
        SubscribeLocalEvent<TemperatureComponent, GetCurrentTemperatureEvent>(OnGetCurrentTemperature); // Goob edit

        _immuneQuery = GetEntityQuery<TemperatureImmunityComponent>(); // DeltaV

        InitializeDamage();
    }

    protected override void OnMapInit(Entity<TemperatureComponent> entity, ref MapInitEvent args)
    {
        base.OnMapInit(entity, ref args);

        // Make sure entities don't spawn cold!
        if (_thermalRegulatorQuery.TryComp(entity, out var comp))
            entity.Comp.Temperature = comp.NormalBodyTemperature;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // conduct heat from the surface to the inside of entities with internal temperatures
        var query = EntityQueryEnumerator<InternalTemperatureComponent, TemperatureComponent>();
        while (query.MoveNext(out var uid, out var comp, out var temp))
        {
            // don't do anything if they equalized
            var diff = Math.Abs(temp.Temperature - comp.Temperature);
            if (diff < 0.1f)
                continue;

            ConductHeat((uid, temp), ref comp, frameTime, comp.Conductance, true);
        }

        UpdateDamage();
    }

    // Goob start - compatibility shims for Goob callers after official's IHeatContainer temperature refactor (July 2025).
    /// <summary>
    /// Goob - Forcefully sets an entity's temperature, still respecting Goob's temperature immunity hooks.
    /// </summary>
    public void ForceChangeTemperature(EntityUid uid, float temp, TemperatureComponent? temperature = null)
    {
        if (!TemperatureQuery.Resolve(uid, ref temperature))
            return;

        var lastTemp = temperature.Temperature;

        var preEv = new BeforeTemperatureChange(temp, lastTemp, temp - lastTemp);
        RaiseLocalEvent(uid, ref preEv);

        var tempEv = new TemperatureImmunityEvent(temp);
        RaiseLocalEvent(uid, tempEv);

        SetTemperature((uid, temperature), tempEv.CurrentTemperature);
    }

    /// <inheritdoc />
    protected override float GoobAdjustTemperature(EntityUid uid, float newTemperature, float lastTemperature)
    {
        if (MathHelper.CloseTo(newTemperature, lastTemperature))
            return newTemperature;

        var preEv = new BeforeTemperatureChange(newTemperature, lastTemperature, newTemperature - lastTemperature);
        RaiseLocalEvent(uid, ref preEv);

        var tempEv = new TemperatureImmunityEvent(newTemperature);
        RaiseLocalEvent(uid, tempEv);
        newTemperature = tempEv.CurrentTemperature;

        // e.g. max-stack void curse blocks heating
        var attemptEv = new TemperatureChangeAttemptEvent(newTemperature, lastTemperature, newTemperature - lastTemperature);
        RaiseLocalEvent(uid, attemptEv);
        return attemptEv.Cancelled ? lastTemperature : newTemperature;
    }

    /// <summary>
    /// Goob - old 4-argument ChangeHeat signature, forwards to <see cref="SharedTemperatureSystem.ChangeHeat(Entity{TemperatureComponent?}, float, bool)"/>.
    /// </summary>
    public void ChangeHeat(EntityUid uid, float heatAmount, bool ignoreHeatResistance, TemperatureComponent? temperature)
    {
        ChangeHeat((uid, temperature), heatAmount, ignoreHeatResistance);
    }
    // Goob end

    private void OnAtmosExposedUpdate(Entity<TemperatureComponent> entity, ref AtmosExposedUpdateEvent args)
    {
        var transform = args.Transform;

        if (transform.MapUid == null)
            return;

        // TODO ATMOS: Atmos heat containers!!!
        var atmosContainer = new HeatContainer(_atmosphere.GetHeatCapacity(args.GasMixture, false), args.GasMixture.Temperature);
        ConductHeat(entity.AsNullable(), ref atmosContainer, args.DeltaTime, args.ConductivityMod);
        args.GasMixture.Temperature = atmosContainer.Temperature;
    }

    private void OnInit(Entity<InternalTemperatureComponent> entity, ref MapInitEvent args)
    {
        if (!TemperatureQuery.TryComp(entity, out var temp))
            return;

        // TODO: This shouldn't copy temperature component, but this component is so niche it's not worth the effort of fixing.
        entity.Comp.Temperature = temp.Temperature;
        entity.Comp.HeatCapacity = temp.HeatCapacity;
    }

    private void OnRejuvenate(Entity<TemperatureComponent> entity, ref RejuvenateEvent args)
    {
        SetTemperature(entity.AsNullable(), _thermalRegulatorQuery.CompOrNull(entity)?.NormalBodyTemperature ?? Atmospherics.T20C);
    }

    private void OnBeforeHeatExchange(Entity<TemperatureProtectionComponent> entity, ref BeforeHeatExchangeEvent args)
    {
        // TODO: Proper coverage modifiers!!! This should be its own system which relays to inventory and then based on coverage spits out a modifier!
        args.HeatTransferModifier *= entity.Comp.Coefficient;
    }

    private void ChangeTemperatureOnCollide(Entity<ChangeTemperatureOnCollideComponent> ent, ref ProjectileHitEvent args)
    {
        ChangeHeat(args.Target, ent.Comp.Heat, ent.Comp.IgnoreHeatResistance);// adjust the temperature
    }
}
