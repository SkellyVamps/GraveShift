// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Server.StationEvents.Metric.Components;
using Content.Shared._EinsteinEngines.Silicon.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Nutrition.Prototypes;
using Content.Shared.Roles;
using Prometheus;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server.StationEvents.Metric;

/// <summary>
///   Measure crew's hunger, thirst and charge
/// </summary>
public sealed partial class FoodMetricSystem : ChaosMetricSystem<FoodMetricComponent>
{
    [Dependency] private SatiationSystem _satiation = default!;

    private static readonly Gauge HungerThresholdCount = Metrics.CreateGauge(
        "game_director_metric_food_hunger_threshold_count",
        "Number of entities at a specific hunger threshold.",
        "threshold");

    private static readonly Gauge ThirstThresholdCount = Metrics.CreateGauge(
        "game_director_metric_food_thirst_threshold_count",
        "Number of entities at a specific thirst threshold.",
        "threshold");

    private static readonly Gauge SiliconChargeStateCount = Metrics.CreateGauge(
        "game_director_metric_food_silicon_charge_state_count",
        "Number of silicon entities at a specific normalized charge state.",
        "charge_state");

    private static readonly Gauge HungerChaosCalculated = Metrics.CreateGauge(
        "game_director_metric_food_hunger_chaos_calculated",
        "Calculated chaos value contributed by hunger.");

    private static readonly Gauge ThirstChaosCalculated = Metrics.CreateGauge(
        "game_director_metric_food_thirst_chaos_calculated",
        "Calculated chaos value contributed by thirst.");

    private static readonly Gauge ChargeChaosCalculated = Metrics.CreateGauge(
        "game_director_metric_food_charge_chaos_calculated",
        "Calculated chaos value contributed by silicon charge levels.");


    protected override ChaosMetrics CalculateChaos(EntityUid metricUid, FoodMetricComponent component, CalculateChaosEvent args)
    {
        // Gather hunger and thirst scores
        var query = EntityQueryEnumerator<MindContainerComponent, MobStateComponent>();
        double hungerSc = 0;
        double thirstSc = 0;
        double chargeSc = 0;

        var hungerCounts = new Dictionary<string, int>();
        var thirstCounts = new Dictionary<string, int>();
        var chargeCounts = new Dictionary<string, int>() { {"Critical", 0}, {"Low", 0}, {"Mid", 0} };

        var satiationQ = GetEntityQuery<SatiationComponent>();
        var siliconQ = GetEntityQuery<SiliconComponent>();

        while (query.MoveNext(out var uid, out var mindContainer, out var mobState))
        {
            // Don't count anything that is mindless, do count antags
            if (mindContainer.Mind == null)
                continue;

            if (mobState.CurrentState != MobState.Alive)
                continue;
            if (satiationQ.TryGetComponent(uid, out var satiation))
            {
                thirstSc = CalculateSatiation((uid, satiation), SatiationSystem.Thirst, component.ThirstScores, thirstSc, thirstCounts);
                hungerSc = CalculateSatiation((uid, satiation), SatiationSystem.Hunger, component.HungerScores, hungerSc, hungerCounts);
            }
            chargeSc = CalculateCharge(component, siliconQ, uid, chargeSc, chargeCounts);
        }

        foreach (var (threshold, count) in hungerCounts)
            HungerThresholdCount.WithLabels(threshold).Set(count);
        foreach (var (threshold, count) in thirstCounts)
            ThirstThresholdCount.WithLabels(threshold).Set(count);
        foreach (var kvp in chargeCounts)
            SiliconChargeStateCount.WithLabels(kvp.Key).Set(kvp.Value);

        HungerChaosCalculated.Set(hungerSc);
        ThirstChaosCalculated.Set(thirstSc);
        ChargeChaosCalculated.Set(chargeSc);


        var chaos = new ChaosMetrics(new Dictionary<ChaosMetric, double>()
        {
            {ChaosMetric.Hunger, hungerSc},
            {ChaosMetric.Thirst, thirstSc},
            {ChaosMetric.Charge, chargeSc},
        });
        return chaos;
    }

    protected override void ResetMetrics()
    {
        HungerChaosCalculated.Set(0);
        ThirstChaosCalculated.Set(0);
        ChargeChaosCalculated.Set(0);
        RemoveAllLabels(HungerThresholdCount);
        RemoveAllLabels(ThirstThresholdCount);
        RemoveAllLabels(SiliconChargeStateCount);
    }

    private static void RemoveAllLabels(Gauge gauge)
    {
        foreach (var labels in gauge.GetAllLabelValues().ToList())
            gauge.RemoveLabelled(labels);
    }

    private double CalculateCharge(FoodMetricComponent component,
        EntityQuery<SiliconComponent> siliconQ,
        EntityUid uid,
        double chargeSc,
        Dictionary<string, int> chargeCounts)
    {
        if (!siliconQ.TryGetComponent(uid, out var silicon))
            return chargeSc;
        var chargeStateValue = GetChargeState(silicon.ChargeState);
        var chargeStateLabel = GetChargeStateLabel(chargeStateValue); // Get string label
        chargeSc += component.ChargeScores.GetValueOrDefault(chargeStateValue).Double();
        chargeCounts[chargeStateLabel]++;

        return chargeSc;
    }

    // Goob - Hunger/Thirst components were merged into Satiation upstream (#34166)
    private double CalculateSatiation(Entity<SatiationComponent> ent,
        ProtoId<SatiationTypePrototype> type,
        Dictionary<SatiationValue, FixedPoint2> scores,
        double score,
        Dictionary<string, int> counts)
    {
        if (!ent.Comp.Has(type))
            return score;

        if (_satiation.TryGetValueByThreshold(ent, type, scores, out var value, out _, out _))
            score += value.Double();

        // Label by the name of the threshold band the entity is currently in.
        var bands = _satiation.GetKeysForType(ent, type).ToDictionary(k => (SatiationValue) k, k => k);
        var label = _satiation.TryGetValueByThreshold(ent, type, bands, out var band, out _, out _) && band != null
            ? band
            : "None";
        counts[label] = counts.GetValueOrDefault(label) + 1;

        return score;
    }

    private static float GetChargeState(short chargeState)
    {
        const float mid = 0.5f;
        const float low = 0.25f;
        const float critical = 0.1f;

        var normalizedCharge = chargeState / 10f; // Assuming ChargeState is from 0-10

        return normalizedCharge switch
        {
            <= critical => critical,
            <= low => low,
            _ => mid,
        };
    }

    private static string GetChargeStateLabel(float chargeStateValue)
    {
        const float low = 0.25f;
        const float critical = 0.1f;

        return chargeStateValue switch
        {
            <= critical => "Critical",
            <= low => "Low",
            _ => "Mid",
        };
    }
}
