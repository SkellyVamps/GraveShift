// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.FixedPoint;
using Content.Shared.Nutrition.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Generic;

namespace Content.Goobstation.Server.StationEvents.Metric.Components;

[RegisterComponent, Access(typeof(FoodMetricSystem))]
public sealed partial class FoodMetricComponent : Component
{
    // Goob - Hunger/Thirst enums were replaced by satiation threshold keys upstream (#34166).
    // Scores apply at or below the given threshold.
    [DataField(customTypeSerializer: typeof(DictionarySerializer<SatiationValue, FixedPoint2>))]
    public Dictionary<SatiationValue, FixedPoint2> ThirstScores =
        new()
        {
            { "Thirsty", 2.0f },
            { "Parched", 5.0f },
        };

    [DataField(customTypeSerializer: typeof(DictionarySerializer<SatiationValue, FixedPoint2>))]
    public Dictionary<SatiationValue, FixedPoint2> HungerScores =
        new()
        {
            { "Peckish", 2.0f },
            { "Starving", 5.0f },
        };

    [DataField(customTypeSerializer: typeof(DictionarySerializer<float, FixedPoint2>))]
    public Dictionary<float, FixedPoint2> ChargeScores =
        new()
        {
            { 0.50f, 1.0f },
            { 0.25f, 2.0f },
            { 0.10f, 5.0f },
        };

}
