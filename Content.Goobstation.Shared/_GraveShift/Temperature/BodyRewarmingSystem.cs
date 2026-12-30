// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Atmos;
using Content.Shared.Temperature.Components;
using Content.Shared.Temperature.Systems;

namespace Content.Goobstation.Shared._GraveShift.Temperature;

/// <summary>
/// Void Curse, Icy Veins and the wizard's ice cube take a number of degrees, not an amount of heat. They were made for
/// Goob's light bodies, which were warm again within half a minute. With official's heat capacity that takes
/// a quarter of an hour of cold damage, so this gives the lost warmth back at the old pace.
/// Only the server chills anybody, so nothing happens on the client.
/// </summary>
public sealed partial class BodyRewarmingSystem : EntitySystem
{
    /// <summary>
    /// Kelvin per second at any temperature. The body's own heat gave a light human about this much.
    /// </summary>
    private const float BaseRate = 1f;

    /// <summary>
    /// Extra kelvin per second for each kelvin the body is below its target. Stands in for room air.
    /// </summary>
    private const float RatePerKelvin = 0.08f;

    private const float StepSeconds = 1f;
    private const float MaxSeconds = 60f;

    [Dependency] private SharedTemperatureSystem _temperature = default!;

    [Dependency] private EntityQuery<TemperatureComponent> _temperatureQuery = default!;

    /// <summary>
    /// Starts to warm the body, or goes on doing so. Call this before the chill, so that the temperature to return to
    /// is the one from before, or after it if <see cref="HoldRewarming"/> was called before.
    /// </summary>
    /// <param name="uid">The chilled body.</param>
    /// <param name="minimumTarget">Warm at least up to this temperature, even if the body was colder before.</param>
    public void StartRewarming(EntityUid uid, float minimumTarget = 0f)
    {
        if (Refresh(uid) is not { } comp)
            return;

        comp.TargetTemperature = Math.Max(comp.TargetTemperature, minimumTarget);
        comp.Warming = true;
    }

    /// <summary>
    /// Remembers the temperature to return to, but doesn't warm the body until <see cref="StartRewarming"/> is called.
    /// </summary>
    public void HoldRewarming(EntityUid uid)
    {
        if (Refresh(uid) is { } comp)
            comp.Warming = false;
    }

    private BodyRewarmingComponent? Refresh(EntityUid uid)
    {
        if (!_temperatureQuery.TryComp(uid, out var temperature))
            return null;

        if (!EnsureComp<BodyRewarmingComponent>(uid, out var comp))
        {
            // Somebody who was overheated doesn't get that back.
            comp.TargetTemperature = Math.Min(temperature.Temperature, Atmospherics.T37C);
        }

        comp.TimeLeft = MaxSeconds;
        return comp;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<BodyRewarmingComponent, TemperatureComponent>();
        while (query.MoveNext(out var uid, out var comp, out var temperature))
        {
            comp.TimeLeft -= frameTime;
            if (comp.TimeLeft <= 0f)
            {
                RemCompDeferred(uid, comp);
                continue;
            }

            comp.NextStep -= frameTime;
            if (comp.NextStep > 0f)
                continue;

            comp.NextStep += StepSeconds;
            if (!comp.Warming)
                continue;

            var missing = comp.TargetTemperature - temperature.Temperature;
            if (missing <= 0f)
            {
                RemCompDeferred(uid, comp);
                continue;
            }

            // Through ChangeHeat, so that whatever blocks heating still does, such as a full Void Curse.
            var degrees = Math.Min(missing, (BaseRate + RatePerKelvin * missing) * StepSeconds);
            _temperature.ChangeHeat((uid, temperature), degrees * temperature.HeatCapacity, ignoreHeatResistance: true);

            if (degrees >= missing)
                RemCompDeferred(uid, comp);
        }
    }
}
