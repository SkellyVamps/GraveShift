// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._EinsteinEngines.Forensics.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Forensics.Components;
using Content.Shared.Inventory.Events;

namespace Content.Shared.Forensics.Systems;

/// <summary>
/// Einstein Engines scent tracking, ported from the old server-side ForensicsSystem onto the predicted shared one.
/// </summary>
public sealed partial class ForensicsSystem
{
    [SubscribeLocalEvent]
    private void OnEquip(Entity<ScentComponent> ent, ref DidEquipEvent args)
    {
        ApplyScent(ent, args.Equipment);
    }

    [SubscribeLocalEvent(after: [typeof(BloodstreamSystem)])]
    private void OnScentInit(Entity<ScentComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.Scent = GenerateFingerprint(length: 5);
        Dirty(ent);

        var updatecomp = EnsureComp<ForensicsComponent>(ent);
        updatecomp.Scent = ent.Comp.Scent;

        Dirty(ent, updatecomp);
    }

    /// <summary>
    /// Leaves the scent of <paramref name="user"/> on <paramref name="target"/>.
    /// </summary>
    private void ApplyScent(Entity<ScentComponent> user, EntityUid target)
    {
        if (_scentQuery.HasComp(target))
            return;

        var component = EnsureComp<ForensicsComponent>(target);
        component.Scent = user.Comp.Scent;

        Dirty(target, component);
    }

    /// <summary>
    /// Gives an entity with a <see cref="ScentComponent"/> a new scent after it was cleaned,
    /// and puts the new scent on everything it is wearing.
    /// </summary>
    private void RegenerateScent(EntityUid target, ForensicsComponent targetComp)
    {
        if (!_scentQuery.TryComp(target, out var scentComp))
            return;

        var generatedscent = GenerateFingerprint(length: 5);
        scentComp.Scent = generatedscent;
        Dirty(target, scentComp);
        targetComp.Scent = generatedscent;

        if (!_inventory.TryGetSlots(target, out var slotDefinitions))
            return;

        foreach (var slot in slotDefinitions)
        {
            if (!_inventory.TryGetSlotEntity(target, slot.Name, out var slotEnt))
                continue;

            EnsureComp<ForensicsComponent>(slotEnt.Value, out var recipientComp);
            recipientComp.Scent = generatedscent;

            Dirty(slotEnt.Value, recipientComp);
        }
    }
}
