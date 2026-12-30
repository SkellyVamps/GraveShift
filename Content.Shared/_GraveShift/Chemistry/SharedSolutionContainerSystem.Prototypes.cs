// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

// Part of official's system, so it has to share its namespace.
namespace Content.Shared.Chemistry.EntitySystems;

public abstract partial class SharedSolutionContainerSystem
{
    /// <summary>
    /// Makes sure that an entity has the solution which a solution prototype describes. The prototype says what the
    /// solution is called and what a new one looks like, so the two cannot disagree. One the entity has already is
    /// left as it is.
    /// </summary>
    /// <param name="entity">The entity that needs the solution. It must have been map initialized, or be in the middle of it.</param>
    /// <param name="prototype">The solution entity to create if there is none.</param>
    /// <param name="solution">The solution that was found or created.</param>
    /// <returns>True if the entity had the solution already.</returns>
    public bool EnsureSolution(
        Entity<SolutionManagerComponent?> entity,
        EntProtoId<SolutionComponent> prototype,
        out Entity<SolutionComponent> solution)
    {
        DebugTools.Assert(LifeStage(entity) == EntityLifeStage.MapInitialized);

        var id = prototype.Get(ProtoMan, Factory).Id;
        if (TryGetOwnSolution(entity, id, out solution))
            return true;

        var manager = EnsureComp<SolutionManagerComponent>(entity);
        var container = ContainerSystem.EnsureContainer<Container>(entity, manager.Container);
        solution = CreateSolution(prototype, container);
        return false;
    }

    /// <summary>
    /// Creates the solutions that an entity's prototype lists, unless that has happened already. For systems that need
    /// them during map initialization, when it is not known whose turn comes first.
    /// </summary>
    public void EnsureListedSolutions(Entity<SolutionManagerComponent?> entity)
    {
        if (SolutionManagerQuery.Resolve(entity, ref entity.Comp, logMissing: false) && entity.Comp.SolutionEnts != null)
            InitializeManager((entity, entity.Comp));
    }

    /// <summary>
    /// Finds a solution on exactly this entity, without asking whether another entity's solutions are used instead or
    /// whether they may be used right now.
    /// </summary>
    private bool TryGetOwnSolution(Entity<SolutionManagerComponent?> entity, string id, out Entity<SolutionComponent> solution)
    {
        if (SolutionQuery.TryComp(entity, out var own) && own.Id == id)
        {
            solution = (entity.Owner, own);
            return true;
        }

        solution = default;
        if (!SolutionManagerQuery.Resolve(entity, ref entity.Comp, logMissing: false))
            return false;

        EnsureListedSolutions(entity);
        return entity.Comp.Solutions.TryGetValue(id, out solution);
    }
}
