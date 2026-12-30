// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;

namespace Content.Shared._GraveShift.Chemistry;

/// <summary>
/// Reads the "SolutionContainerManager" data that older map files still hold for single containers.
/// It exists only for map files: prototypes use <see cref="SolutionComponent"/> or <see cref="SolutionManagerComponent"/>.
/// </summary>
/// <remarks>
/// Takes the place of official's obsolete component of that name. Can be removed once all maps have been saved without it.
/// </remarks>
[RegisterComponent, ComponentProtoName("SolutionContainerManager"), Access(typeof(SharedSolutionContainerSystem))]
public sealed partial class MapSolutionsComponent : Component
{
    /// <summary>
    /// The names of the solutions that were saved as entities, each in a container slot of its own.
    /// </summary>
    [DataField]
    public HashSet<string> Containers = new();

    /// <summary>
    /// The solutions that were saved as plain data, by name. Null once the entity had been map initialized.
    /// </summary>
    [DataField]
    public Dictionary<string, Solution>? Solutions;
}
