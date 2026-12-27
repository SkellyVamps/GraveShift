// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Robust.Shared.Containers;

namespace Content.Shared.Body.Systems;

/// <summary>
/// Everything other code needs to know about where limbs and organs are, without knowing how they are stored. Only the
/// files of this system may use the names of the containers. BodyStorageNamesTest checks that.
/// </summary>
public abstract partial class SharedBodySystem
{
    /// <summary>
    /// The limb in the middle of the body that all others hang on, usually the chest. Unlike
    /// <see cref="TryGetRootPart"/> it does not complain about something that has no body.
    /// </summary>
    public EntityUid? GetRootPartOrNull(Entity<BodyComponent?> body)
    {
        return Resolve(body, ref body.Comp, logMissing: false)
            ? body.Comp.RootContainer?.ContainedEntity
            : null;
    }

    /// <summary>
    /// The limb in the named slot of another limb.
    /// </summary>
    public bool TryGetPartInSlot(EntityUid parent, string slotId, [NotNullWhen(true)] out EntityUid? part)
    {
        part = null;
        if (!Containers.TryGetContainer(parent, GetPartSlotContainerId(slotId), out var container)
            || container.ContainedEntities.Count == 0)
            return false;

        part = container.ContainedEntities[0];
        return true;
    }

    /// <summary>
    /// The name of the slot a limb has on its parent limb. False if it does not hang on that limb.
    /// </summary>
    public bool TryGetSlotOfPart(EntityUid parent, EntityUid part, [NotNullWhen(true)] out string? slotId)
    {
        slotId = null;
        if (!Containers.TryGetContainingContainer(parent, part, out var container))
            return false;

        slotId = GetPartSlotContainerIdFromContainer(container.ID);
        return slotId != null;
    }

    /// <summary>
    /// Takes a limb off without asking whether that is allowed and without putting it anywhere, for a limb that is
    /// deleted right after. False if it does not hang on anything.
    /// </summary>
    public bool ForceDetachPart(EntityUid part)
    {
        if (!Containers.TryGetContainingContainer((part, null, null), out var container))
            return false;

        Containers.Remove(part, container, reparent: false, force: true);
        return true;
    }

    /// <summary>
    /// The name a person's hand has while this limb is that hand.
    /// </summary>
    public static string GetHandName(BodyPartComponent hand)
    {
        return GetPartSlotContainerId(hand.ParentSlot?.Id ?? string.Empty);
    }

    /// <summary>
    /// The limb slot of a hand with this name, the other way around from <see cref="GetHandName"/>. Null for a hand that
    /// is no limb.
    /// </summary>
    public static string? GetSlotOfHand(string handName)
    {
        return GetPartSlotContainerIdFromContainer(handName);
    }

    /// <summary>
    /// What is in the named organ slot of a limb, null if it is empty. False if there is no such slot.
    /// </summary>
    public bool TryGetOrganSlotContent(EntityUid part, string slotId, out EntityUid? organ)
    {
        organ = null;
        if (!Containers.TryGetContainer(part, GetOrganContainerId(slotId), out var container)
            || container is not ContainerSlot slot)
            return false;

        organ = slot.ContainedEntity;
        return true;
    }

    /// <summary>
    /// Puts something into an organ slot without asking whether it may go there. The slot has to be empty.
    /// </summary>
    public bool ForceInsertOrgan(EntityUid part, EntityUid organ, string slotId)
    {
        return Containers.TryGetContainer(part, GetOrganContainerId(slotId), out var container)
            && Containers.Insert(organ, container, force: true);
    }

    /// <summary>
    /// Takes an organ out and puts something else in its place, which does not have to be an organ.
    /// </summary>
    public bool ReplaceOrgan(EntityUid organ, EntityUid replacement)
    {
        if (!Containers.TryGetContainingContainer((organ, null, null), out var container))
            return false;

        Containers.Remove(organ, container);
        return Containers.Insert(replacement, container);
    }

    /// <summary>
    /// Everything a new limb or organ on a limb leads to. The link between the wounds always comes last, also where the
    /// body itself has nothing to do: for limbs that are off and for something put into the chest.
    /// </summary>
    private void OnInsertedIntoPart(Entity<BodyPartComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        OnBodyPartInserted(ent, ref args);
        _woundSystem.AddWoundableToParent(ent, args.Entity);
    }

    /// <summary>
    /// The same for a limb or organ that is taken off.
    /// </summary>
    private void OnRemovedFromPart(Entity<BodyPartComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        OnBodyPartRemoved(ent, ref args);
        _woundSystem.RemoveWoundableFromParent(ent, args.Entity);
    }
}
