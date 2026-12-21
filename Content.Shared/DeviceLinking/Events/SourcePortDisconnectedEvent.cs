using Robust.Shared.Prototypes;

namespace Content.Shared.DeviceLinking.Events;

/// <summary>
/// Raised on a source port that got disconnected.
/// </summary>
/// <param name="Port">Source port that was disconnected on this entity.</param>
/// <param name="RemovedPortUid">Einstein Engines - the sink entity on the other end of the removed link.</param>
[ByRefEvent]
public readonly record struct SourcePortDisconnectedEvent(ProtoId<SourcePortPrototype> Port, EntityUid RemovedPortUid = default); // Einstein Engines - added Uid
