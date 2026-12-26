using Robust.Shared.Prototypes;

namespace Content.Shared.DeviceLinking.Events;

/// <summary>
/// Raised on a sink port that got disconnected.
/// </summary>
/// <param name="Port">Sink port that was disconnected on this entity.</param>
/// <param name="RemovedPortUid">Einstein Engines - the source entity on the other end of the removed link.</param>
[ByRefEvent]
public readonly record struct SinkPortDisconnectedEvent(ProtoId<SinkPortPrototype> Port, EntityUid RemovedPortUid = default); // Einstein Engines - added Uid
