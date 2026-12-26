// SPDX-License-Identifier: MIT

using System.Diagnostics.CodeAnalysis;
using Content.Shared._Shitmed.Humanoid.Events;
using Content.Shared.Actions;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Mobs;
using Content.Shared.Toggleable;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

namespace Content.Shared.Wagging;

// Goobstation - official moved this system to shared and rewrote it on top of the "Nubody" visual body/organ markings
// (SharedVisualBodySystem, WaggingComponent.Layer/Organ/Suffix). Goob keeps HumanoidAppearanceComponent markings with
// MarkingPrototype.Wagging variants, so this is Goob's (formerly Content.Server) wagging logic, ported to shared,
// with official's prediction-friendly bits (DirtyField, desired state, handled actions) applied on top.
// The contents of the former Content.Server/Wagging/WaggingSystem.Goob.cs partial live here too.

/// <summary>
/// Adds an action to toggle the wagging animation for tails markings that support it.
/// </summary>
public sealed partial class WaggingSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private MarkingManager _markingManager = default!; // Goob

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WaggingComponent, HumanoidMarkingsChangedEvent>(OnMarkingsChanged); // Goob
        SubscribeLocalEvent<WaggingComponent, ProfileLoadFinishedEvent>(OnProfileLoadFinished); // Goob
    }

    /// <summary>
    /// Adds the wagging action during initialization.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnWaggingMapInit(Entity<WaggingComponent> ent, ref MapInitEvent args)
    {
        RefreshWaggingAction(ent); // Goob
    }

    /// <summary>
    /// Removes the wagging action during shutdown.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnWaggingShutdown(Entity<WaggingComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    /// <summary>
    /// Attempts to toggle the wagging action.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnWaggingToggle(Entity<WaggingComponent> ent, ref ToggleActionEvent args)
    {
        if (args.Handled)
            return;

        if (!TryToggleWagging(ent.AsNullable()))
            return;

        args.Handled = true;
    }

    /// <summary>
    /// Tries to disable wagging when the mob state changes.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnMobStateChanged(Entity<WaggingComponent> ent, ref MobStateChangedEvent args)
    {
        TryToggleWagging(ent.AsNullable(), false);
    }

    /// <summary>
    /// If <paramref name="desired"/> provided - attempts to set wagging to it, otherwise tries to toggle wagging.
    /// </summary>
    /// <param name="ent">The entity to toggle.</param>
    /// <param name="desired">The desired wagging state.</param>
    /// <param name="humanoid">Humanoid appearance of the entity.</param>
    /// <returns>Whether wagging was toggled.</returns>
    [PublicAPI]
    public bool TryToggleWagging(Entity<WaggingComponent?> ent, bool? desired = null, HumanoidAppearanceComponent? humanoid = null)
    {
        if (!Resolve(ent, ref ent.Comp) || !Resolve(ent, ref humanoid))
            return false;

        if (desired == ent.Comp.Wagging)
            return false;

        if (!humanoid.MarkingSet.Markings.TryGetValue(MarkingCategories.Tail, out var markings))
            return false;

        if (markings.Count == 0)
            return false;

        ent.Comp.Wagging = !ent.Comp.Wagging;
        var wag = ent.Comp.Wagging; // Goob

        for (var idx = 0; idx < markings.Count; idx++) // Animate all possible tails
        {
            var currentMarkingId = markings[idx].MarkingId;
            // Goob start
            string? newMarkingId;
            if (!(wag
                    ? TryGetWaggingMarking(currentMarkingId, out newMarkingId)
                    : TryGetStillMarking(currentMarkingId, out newMarkingId)))
                continue;
            // Goob end

            if (!_prototype.HasIndex<MarkingPrototype>(newMarkingId))
            {
                Log.Warning($"{ToPrettyString(ent)} tried toggling wagging but {newMarkingId} marking doesn't exist");
                continue;
            }

            SetMarkingId((ent, humanoid), MarkingCategories.Tail, idx, newMarkingId);
        }

        ent.Comp.Wagging = wag; // Goob - SetMarkingId raises HumanoidMarkingsChangedEvent which refreshes Wagging
        DirtyField(ent, nameof(WaggingComponent.Wagging));
        return true;
    }

    /// <summary>
    /// Goob - shared copy of the server HumanoidAppearanceSystem.SetMarkingId, since this system moved to shared.
    /// Replaces the marking at an index in a category, keeping its colors.
    /// </summary>
    private void SetMarkingId(Entity<HumanoidAppearanceComponent> humanoid, MarkingCategories category, int index, string markingId)
    {
        if (index < 0
            || !_markingManager.MarkingsByCategory(category).TryGetValue(markingId, out var markingPrototype)
            || !humanoid.Comp.MarkingSet.TryGetCategory(category, out var markings)
            || index >= markings.Count)
        {
            return;
        }

        var marking = markingPrototype.AsMarking();
        for (var i = 0; i < marking.MarkingColors.Count && i < markings[index].MarkingColors.Count; i++)
        {
            marking.SetColor(i, markings[index].MarkingColors[i]);
        }

        humanoid.Comp.MarkingSet.Replace(category, index, marking);
        Dirty(humanoid);

        var ev = new HumanoidMarkingsChangedEvent();
        RaiseLocalEvent(humanoid, ref ev);
    }

    // Goob start - formerly Content.Server/Wagging/WaggingSystem.Goob.cs
    public bool TryGetWaggingMarking(string id, [NotNullWhen(true)] out string? wagging)
    {
        return _markingManager.TryGetWaggingMarking(id, out wagging);
    }

    public bool TryGetStillMarking(string id, [NotNullWhen(true)] out string? still)
    {
        return _markingManager.TryGetStillMarking(id, out still);
    }

    private void OnMarkingsChanged(Entity<WaggingComponent> ent, ref HumanoidMarkingsChangedEvent args)
    {
        RefreshWaggingAction(ent);
    }

    private void OnProfileLoadFinished(EntityUid uid, WaggingComponent component, ProfileLoadFinishedEvent args)
    {
        RefreshWaggingAction((uid, component));
    }

    public void RefreshWaggingAction(Entity<WaggingComponent> ent)
    {
        if (LifeStage(ent) < EntityLifeStage.MapInitialized || TerminatingOrDeleted(ent))
            return;

        if (HasWaggableTail(ent, out var wagging))
        {
            ent.Comp.Wagging = wagging;
            DirtyField(ent.AsNullable(), nameof(WaggingComponent.Wagging));
            if (ent.Comp.ActionEntity == null)
            {
                _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action, ent);
                DirtyField(ent.AsNullable(), nameof(WaggingComponent.ActionEntity));
            }
            return;
        }

        ent.Comp.Wagging = false;
        _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
        ent.Comp.ActionEntity = null;
        DirtyField(ent.AsNullable(), nameof(WaggingComponent.Wagging));
        DirtyField(ent.AsNullable(), nameof(WaggingComponent.ActionEntity));
    }

    public bool HasWaggableTail(Entity<WaggingComponent> ent, out bool wagging)
    {
        wagging = false;
        if (!TryComp<HumanoidAppearanceComponent>(ent, out var humanoid)
            || !humanoid.MarkingSet.Markings.TryGetValue(MarkingCategories.Tail, out var markings))
            return false;

        var waggable = false;
        foreach (var marking in markings)
        {
            if (TryGetStillMarking(marking.MarkingId, out _))
                wagging = waggable = true;
            else if (TryGetWaggingMarking(marking.MarkingId, out _))
                waggable = true;
        }

        return waggable;
    }
    // Goob end
}
