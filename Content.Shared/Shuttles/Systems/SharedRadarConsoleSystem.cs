// SPDX-License-Identifier: MIT

using Content.Shared.Shuttles.Components;

namespace Content.Shared.Shuttles.Systems;

public abstract class SharedRadarConsoleSystem : EntitySystem
{
    public const float DefaultMaxRange = 256f;

    protected virtual void UpdateState(EntityUid uid, RadarConsoleComponent component)
    {
    }

    public void SetRange(EntityUid uid, float value, RadarConsoleComponent component)
    {
        if (component.MaxRange.Equals(value))
            return;

        component.MaxRange = value;
        Dirty(uid, component);
        UpdateState(uid, component);
    }

    // GraveShift - the view variables window only knows the component, so look up which entity has it.
    internal void SetRangeFromViewVariables(RadarConsoleComponent component, float value)
    {
        var query = AllEntityQuery<RadarConsoleComponent>();
        while (query.MoveNext(out var uid, out var other))
        {
            if (!ReferenceEquals(component, other))
                continue;

            SetRange(uid, value, component);
            return;
        }
    }
}
