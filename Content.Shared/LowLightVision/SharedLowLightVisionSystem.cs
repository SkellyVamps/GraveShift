// SPDX-License-Identifier: MIT

using Content.Shared.Actions;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Overlays;
using Content.Shared.StatusEffectNew;

namespace Content.Shared.LowLightVision;

/// <summary>
/// Shows/hides the <see cref="LowLightVisionOverlay"/> based on whether the observed
/// entity has a <see cref="LowLightVisionComponent"/> equipped.
/// </summary>
public abstract partial class SharedLowLightVisionSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;

    [SubscribeLocalEvent]
    private void OnStartup(Entity<LowLightVisionComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.RelayOverlay)
            return;

        RefreshOverlay(ent);
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    [SubscribeLocalEvent]
    private void OnRefreshStatusEffect(Entity<LowLightVisionComponent> ent, ref StatusEffectRelayedEvent<RefreshLowLightVisionEvent> args)
    {
        // Do not add if disabled or the component is shutting down.
        // Shutting down components still pick up events, so when it gets shutdown it would not correctly update the overlay.
        if (!ent.Comp.Enabled || ent.Comp.LifeStage > ComponentLifeStage.Running)
            return;

        args.Args.Entities.Add(ent);
    }

    [SubscribeLocalEvent]
    private void OnRemove(Entity<LowLightVisionComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.RelayOverlay)
            return;

        RefreshOverlay(ent);
        _actions.RemoveAction(ent.Owner, ent.Comp.ActionEntity);
    }

    [SubscribeLocalEvent]
    private void OnCompEquip(Entity<LowLightVisionComponent> ent, ref GotEquippedEvent args)
    {
        if (!ent.Comp.RelayOverlay)
            return;

        RefreshOverlay(args.EquipTarget);
        _actions.AddAction(args.EquipTarget, ref ent.Comp.ActionEntity, ent.Comp.Action, ent);
    }

    [SubscribeLocalEvent]
    private void OnCompUnequip(Entity<LowLightVisionComponent> ent, ref GotUnequippedEvent args)
    {
        if (!ent.Comp.RelayOverlay)
            return;

        RefreshOverlay(args.EquipTarget);
    }

    [SubscribeLocalEvent]
    protected virtual void OnRefreshEquipmentHud(Entity<LowLightVisionComponent> ent, ref InventoryRelayedEvent<RefreshLowLightVisionEvent> args)
    {
        OnRefreshComponentHud(ent, ref args.Args);
    }

    [SubscribeLocalEvent]
    protected virtual void OnRefreshComponentHud(Entity<LowLightVisionComponent> ent, ref RefreshLowLightVisionEvent args)
    {
        // Do not add if disabled or the component is shutting down.
        // Shutting down components still pick up events, so when it gets shutdown it would not correctly update the overlay.
        if (!ent.Comp.Enabled || ent.Comp.LifeStage > ComponentLifeStage.Running)
            return;

        args.Entities.Add(ent);
    }

    [SubscribeLocalEvent]
    private void OnToggleLowLightVisionEvent(ToggleLowLightVisionEvent args)
    {
        var ent = args.Action.Comp.Container;

        if (!TryComp<LowLightVisionComponent>(ent, out var lowLightVisionComp))
            return;

        SetEnabled(ent.Value, !lowLightVisionComp.Enabled, args.Performer);
        args.Handled = true;
    }

    /// <summary>
    /// Enables or disables the component.
    /// </summary>
    /// <param name="ent">The night vision to toggle.</param>
    /// <param name="enabled">Whether to enable or disable.</param>
    /// <param name="viewer">Viewer of the night vision, used to refresh their overlay. If null, assumes the night vision entity is the viewer.</param>
    public void SetEnabled(Entity<LowLightVisionComponent?> ent, bool enabled, EntityUid? viewer = null)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        if (ent.Comp.Enabled == enabled)
            return;

        ent.Comp.Enabled = enabled;
        Dirty(ent);
        RefreshOverlay(viewer ?? ent);
    }

    protected virtual void RefreshOverlay(EntityUid entity) { }
}

[ByRefEvent]
public record struct RefreshLowLightVisionEvent() : IInventoryRelayEvent
{
    public SlotFlags TargetSlots => SlotFlags.WITHOUT_POCKET;
    public List<Entity<LowLightVisionComponent>> Entities = new();
}
