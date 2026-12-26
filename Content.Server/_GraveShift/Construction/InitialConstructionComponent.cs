// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Construction;
using Content.Shared.Construction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Construction.Steps;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._GraveShift.Construction;

/// <summary>
/// What someone is crafting or building right now, while they wait for it to be done. It is on the builder, so it
/// goes away together with them.
/// </summary>
[RegisterComponent, UnsavedComponent, Access(typeof(ConstructionSystem))]
public sealed partial class InitialConstructionComponent : Component
{
    /// <summary>
    /// The builds by the number that their do-after carries.
    /// </summary>
    [ViewVariables]
    public readonly Dictionary<int, InitialConstruction> Builds = new();
}

/// <summary>
/// One build that has taken its materials and waits for its do-after.
/// </summary>
public sealed class InitialConstruction
{
    /// <summary>
    /// The container on the builder with the materials that are used up.
    /// </summary>
    public required Container Materials;

    /// <summary>
    /// The containers on the builder with what the finished thing keeps, by the name they get on it.
    /// </summary>
    public readonly Dictionary<string, Container> Stored = new();

    /// <summary>
    /// The steps that were done with those materials.
    /// </summary>
    public readonly List<ConstructionGraphStep> Steps = new();

    public required ConstructionGraphPrototype Graph;
    public required ConstructionGraphEdge Edge;
    public required ConstructionGraphNode TargetNode;
    public required EntityCoordinates Coordinates;
    public required Angle Angle;

    /// <summary>
    /// Only for a structure. An item goes to the hands of the builder.
    /// </summary>
    public required StructureRequest? Structure;
}

/// <summary>
/// The construction ghost that a structure is built from.
/// </summary>
/// <param name="Prototype">The construction recipe.</param>
/// <param name="Ack">The number by which the client knows the ghost.</param>
/// <param name="Session">The player who asked for it. Null for a machine.</param>
public sealed record StructureRequest(string Prototype, int Ack, ICommonSession? Session);
