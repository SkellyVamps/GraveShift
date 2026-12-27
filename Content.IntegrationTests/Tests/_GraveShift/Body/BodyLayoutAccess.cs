// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.FixedPoint;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// The only place where the tests of body layout, organs and antagonists look inside the body components, for facts
/// that no system has a function for. If the way bodies are stored changes, only this file has to follow.
/// </summary>
public static class BodyLayoutAccess
{
    /// <summary>
    /// The name of the body, only used as a heading in the recorded file.
    /// </summary>
    public static string BodyName(IEntityManager entMan, EntityUid body)
    {
        return entMan.GetComponent<BodyComponent>(body).Prototype?.Id ?? "none";
    }

    /// <summary>
    /// The name of a hand without what the way of storage adds to it.
    /// </summary>
    public static string HandName(string hand)
    {
        return hand.Replace(SharedBodySystem.PartSlotContainerIdPrefix, "");
    }

    /// <summary>
    /// How many legs count for walking, and how many are needed for full speed.
    /// </summary>
    public static (int Legs, int Required) Legs(IEntityManager entMan, EntityUid body)
    {
        var comp = entMan.GetComponent<BodyComponent>(body);
        return (comp.LegEntities.Count, comp.RequiredLegs);
    }

    /// <summary>
    /// The slots a limb has for other limbs, taken or not.
    /// </summary>
    public static IEnumerable<BodyPartSlot> LimbSlots(BodyPartComponent limb)
    {
        return limb.Children.Values;
    }

    /// <summary>
    /// The slots a limb has for organs, with what is in them.
    /// </summary>
    public static IEnumerable<(string Slot, EntityUid? Organ)> OrganSlots(IEntityManager entMan, EntityUid limb)
    {
        var containers = entMan.System<SharedContainerSystem>();
        foreach (var slot in entMan.GetComponent<BodyPartComponent>(limb).Organs.Keys)
        {
            EntityUid? organ = null;
            if (containers.TryGetContainer(limb, SharedBodySystem.GetOrganContainerId(slot), out var container)
                && container.ContainedEntities.Count > 0)
                organ = container.ContainedEntities[0];

            yield return (slot, organ);
        }
    }

    /// <summary>
    /// What is in the named organ slot of a limb. Fails if there is no such slot.
    /// </summary>
    public static EntityUid? OrganIn(IEntityManager entMan, EntityUid limb, string slot)
    {
        return OrganSlots(entMan, limb).Single(s => s.Slot == slot).Organ;
    }

    /// <summary>
    /// The limb slot name an organ belongs in.
    /// </summary>
    public static string OwnSlot(IEntityManager entMan, EntityUid organ)
    {
        return entMan.GetComponent<OrganComponent>(organ).SlotId;
    }

    /// <summary>
    /// The person an organ is in, directly or through a limb.
    /// </summary>
    public static EntityUid? BodyOf(IEntityManager entMan, EntityUid organ)
    {
        return entMan.GetComponent<OrganComponent>(organ).Body;
    }

    /// <summary>
    /// The health an organ has left, and its most.
    /// </summary>
    public static (FixedPoint2 Now, FixedPoint2 Cap) Health(IEntityManager entMan, EntityUid organ)
    {
        var comp = entMan.GetComponent<OrganComponent>(organ);
        return (comp.OrganIntegrity, comp.IntegrityCap);
    }

    /// <summary>
    /// The place in a chest where a surgeon can leave an item.
    /// </summary>
    public static ItemSlot Cavity(IEntityManager entMan, EntityUid chest)
    {
        return entMan.GetComponent<BodyPartComponent>(chest).ItemInsertionSlot;
    }
}
