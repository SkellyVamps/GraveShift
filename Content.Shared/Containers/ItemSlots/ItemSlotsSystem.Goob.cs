using Content.Goobstation.Common.Kitchen;
using Content.Shared.DoAfter;
using Content.Shared.Hands.Components;
using Content.Shared.Materials;

namespace Content.Shared.Containers.ItemSlots;

// Goobstation & Lavaland partial for the main ItemSlots system
public sealed partial class ItemSlotsSystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    [SubscribeLocalEvent]
    private void OnReclaimed(Entity<ItemSlotsComponent> ent, ref GotReclaimedEvent args)
    {
        foreach (var slot in ent.Comp.Slots.Values)
        {
            if (slot.ContainerSlot != null)
                _containers.EmptyContainer(slot.ContainerSlot, destination: args.ReclaimerCoordinates);
        }
    }

    [SubscribeLocalEvent]
    private void HandleDoAfter(Entity<ItemSlotsComponent> ent, ref ItemSlotInteractionDoAfterEvent args)
    {
        if (args.Handled
            || args.Cancelled
            || !ent.Comp.Slots.TryGetValue(args.SlotId, out var slot))
            return;

        if (args.TryEject && slot.HasItem)
            args.Handled = TryEjectToHands(ent, slot, args.User, true, false);
        else if (args.TryInsert && !slot.HasItem && args.Used != null)
            args.Handled = TryInsertWithConditions(ent, args.User, args.Used.Value, false);
    }

    [SubscribeLocalEvent]
    private void OnBeforeBeingButchered(Entity<ItemSlotsComponent> ent, ref BeforeBeingButcheredEvent args)
    {
        var coord = Transform(ent.Owner).Coordinates;

        foreach (var slot in ent.Comp.Slots.Values)
        {
            if (slot.ContainerSlot != null)
                _containers.EmptyContainer(slot.ContainerSlot, destination: coord);
        }
    }

    /// <summary>
    /// Lavaland Change: the standard "use item on slot owner" insertion, moved out of OnInteractUsing.
    /// Starts a do-after instead of inserting if the chosen slot has an <see cref="ItemSlot.InsertDelay"/>.
    /// </summary>
    /// <returns>True if the item was inserted or an insert do-after was started.</returns>
    public bool TryInsertWithConditions(Entity<ItemSlotsComponent> ent, EntityUid user, EntityUid toInsert, bool doAfter = true)
    {
        if (!TryComp(user, out HandsComponent? hands))
            return false;

        if (ent.Comp.Slots.Count == 0)
            return false;

        // If any slot can be inserted into don't show popup.
        // If any whitelist passes, but slot is locked, then show locked.
        // If whitelist fails all, show whitelist fail.

        // valid, insertable slots (if any)
        var slots = new List<ItemSlot>();
        string? whitelistFailPopup = null;
        string? lockedFailPopup = null;

        foreach (var slot in ent.Comp.Slots.Values)
        {
            if (!slot.InsertOnInteract)
                continue;

            if (CanInsert(ent, slot, toInsert, user, slot.Swap))
            {
                slots.Add(slot);
                break; // Goobstation: If an item has multiple ItemSlots, stick with the highest priority and stop looking.
            }
            else
            {
                var allowed = CanInsertWhitelist(toInsert, slot);
                if (lockedFailPopup == null && slot.LockedFailPopup != null && allowed && slot.Locked)
                    lockedFailPopup = slot.LockedFailPopup;

                if (whitelistFailPopup == null && slot.WhitelistFailPopup != null && !allowed)
                    whitelistFailPopup = slot.WhitelistFailPopup;
            }
        }

        if (slots.Count == 0)
        {
            if (lockedFailPopup != null)
                _popupSystem.PopupEntity(Loc.GetString(lockedFailPopup), ent, user);
            else if (whitelistFailPopup != null)
                _popupSystem.PopupEntity(Loc.GetString(whitelistFailPopup), ent, user);
            return false;
        }

        slots.Sort(SortEmpty);

        return TryInsertOrDoAfter(ent, (user, hands), toInsert, slots[0], doAfter);
    }

    /// <summary>
    /// Lavaland Change: tries to start an insert do-after if the slot has an insert delay,
    /// otherwise drops the item from the user's hands (swapping out the current item, if any) and inserts it.
    /// </summary>
    /// <returns>True if the item was inserted or a do-after was started.</returns>
    public bool TryInsertOrDoAfter(EntityUid uid, Entity<HandsComponent?> user, EntityUid toInsert, ItemSlot slot, bool doAfter = true)
    {
        // Handle do-after insert
        if (doAfter && TryStartInsertDoAfter(slot, toInsert, user))
            return true; // We are delaying it to some time

        // Drop the held item onto the floor. Return if the user cannot drop.
        if (_handsSystem.IsHolding(user, toInsert) && !_handsSystem.TryDrop(user, toInsert)) // Goobstation - don't try to drop if not holding
            return false;

        if (slot.Item != null)
            _handsSystem.TryPickupAnyHand(user, slot.Item.Value, handsComp: user.Comp);

        if (!Insert(uid, slot, toInsert, user, excludeUserAudio: true))
            return false;

        if (slot.InsertSuccessPopup.HasValue)
            _popupSystem.PopupEntity(Loc.GetString(slot.InsertSuccessPopup), uid, user);
        return true;
    }

    private bool TryStartInsertDoAfter(ItemSlot slot, EntityUid item, EntityUid? user)
    {
        if (slot.InsertDelay == null || user == null || slot.ID == null)
            return false;

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager,
            user.Value,
            slot.InsertDelay.Value,
            new ItemSlotInteractionDoAfterEvent(slot.ID, false, true),
            slot.ContainerSlot?.Owner,
            item,
            item)
        {
            BreakOnHandChange = true,
            BreakOnMove = true,
            BreakOnDropItem = true,
            BreakOnDamage = true,
        });
    }

    /// <param name="owner">The entity that owns the slot. The do-after event is raised on it.</param>
    private bool TryStartEjectDoAfter(ItemSlot slot, EntityUid owner, EntityUid? user)
    {
        if (slot.EjectDelay == null || user == null || slot.ID == null)
            return false;

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager,
            user.Value,
            slot.EjectDelay.Value,
            new ItemSlotInteractionDoAfterEvent(slot.ID, true, false),
            owner)
        {
            BreakOnHandChange = true,
            BreakOnMove = true,
            BreakOnDropItem = true,
            BreakOnDamage = true,
        });
    }
}
