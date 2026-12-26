// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._GraveShift.Chemistry;
using Content.Shared.Chemistry.Components.SolutionManager;
using Robust.Shared.Containers;

// Part of official's system, so it has to share its namespace.
namespace Content.Shared.Chemistry.EntitySystems;

public abstract partial class SharedSolutionContainerSystem
{
    /// <summary>
    /// Gives an entity from an older map file the solutions that were saved with it. They replace those of its prototype.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnMapSolutionsInit(Entity<MapSolutionsComponent> ent, ref MapInitEvent args)
    {
        var manager = EnsureComp<SolutionManagerComponent>(ent);
        var container = ContainerSystem.EnsureContainer<Container>(ent, manager.Container);

        // Solutions that were saved as entities.
        foreach (var name in ent.Comp.Containers)
        {
            if (!ContainerSystem.TryGetContainer(ent, $"solution@{name}", out var saved)
                || saved is not ContainerSlot { ContainedEntity: { } savedUid } slot
                || !SolutionQuery.TryComp(savedUid, out var savedSolution))
            {
                continue;
            }

            if (TryGetOwnSolution((ent.Owner, manager), name, out var solution))
            {
                // Shutting the slot down deletes the saved entity, which empties its solution and the look of this one.
                solution.Comp.Solution = savedSolution.Solution.Clone();
                ContainerSystem.ShutdownContainer(slot);
                UpdateChemicals(solution, needsReactionsProcessing: false);
                continue;
            }

            savedSolution.Id = name; // The old format kept the name in the slot only.
            ContainerSystem.Insert(savedUid, container, force: true);
            ContainerSystem.ShutdownContainer(slot);
        }

        // Solutions that were saved as data. Only the map gives their names, so there is no prototype to ask for.
        foreach (var (name, saved) in ent.Comp.Solutions ?? new())
        {
            if (!TryGetOwnSolution((ent.Owner, manager), name, out var solution))
                solution = CreateDefaultSolution((ent.Owner, manager), name);

            solution.Comp.Solution = saved;
            UpdateChemicals(solution, needsReactionsProcessing: false);
        }

        ent.Comp.Solutions = null;
        RemCompDeferred<MapSolutionsComponent>(ent);
    }
}
