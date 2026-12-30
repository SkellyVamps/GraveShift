// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.Construction.Completions;
using Content.Server.Construction.Components;
using Content.Shared.Construction;
using Content.Shared.Construction.Steps;
using Content.Shared.Tools;
using Robust.Shared.Prototypes;

namespace Content.Server.Construction;

// GraveShift - which construction steps count as building for crew skills.
public sealed partial class ConstructionSystem
{
    private static readonly ProtoId<ToolQualityPrototype> PryingTool = "Prying";

    /// <summary>
    /// Whether a step builds something up: its edge leads further from the start of the graph. When in doubt it
    /// does not, so that a building skill never helps to break in or take apart.
    /// </summary>
    /// <remarks>
    /// Some graphs also reach a wreck or a loose part only through the finished thing (a cut fence, a conveyor
    /// belt pried off the floor), which is further from the start as well. Those steps pry, or give material
    /// back, so both count as taking apart.
    /// </remarks>
    private bool IsConstructive(EntityUid uid, ConstructionComponent construction, ConstructionGraphEdge? edge, ConstructionGraphStep step)
    {
        if (edge == null
            || step is ToolConstructionGraphStep tool && tool.Tool == PryingTool
            || GetCurrentGraph(uid, construction) is not { Start: { } start } graph
            || !graph.Nodes.ContainsKey(construction.Node)
            || !graph.Nodes.ContainsKey(edge.Target)
            || !graph.TryPath(start, construction.Node, out var here)
            || !graph.TryPath(start, edge.Target, out var there)
            || there.Length <= here.Length)
            return false;

        return !edge.Completed.Concat(edge.Steps.SelectMany(other => other.Completed)).Any(GivesBack);
    }

    private static bool GivesBack(IGraphAction action)
    {
        return action is SpawnPrototype or GivePrototype or DestroyEntity or EmptyContainer or EmptyAllContainers;
    }
}
