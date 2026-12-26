using Content.Shared.Actions;

namespace Content.Goobstation.Shared.Vehicles;

public sealed partial class HornActionEvent : InstantActionEvent;
public sealed partial class SirenActionEvent : InstantActionEvent;

[ByRefEvent]
public readonly record struct VehicleHornedEvent(EntityUid Operator);

/// <summary>
/// GraveShift - Raised on a vehicle when its operator starts to drive it, which needs its key, or stops driving it.
/// </summary>
[ByRefEvent]
public readonly record struct VehicleDriverChangedEvent(EntityUid Driver, bool Driving);
