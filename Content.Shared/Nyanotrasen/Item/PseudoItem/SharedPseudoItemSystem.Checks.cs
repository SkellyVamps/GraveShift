// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Item;
using Content.Shared.Storage;

namespace Content.Shared.Nyanotrasen.Item.PseudoItem;

public partial class SharedPseudoItemSystem
{
    /// <summary>
    ///   Checks if the pseudo-item can be inserted into the specified storage entity.
    /// </summary>
    /// <remarks>
    ///   This function uses the size and shape of the pseudo-item if the entity doesn't have an item component.
    /// </remarks>
    public bool CheckItemFits(Entity<PseudoItemComponent?> itemEnt, Entity<StorageComponent?> storageEnt)
    {
        if (!Resolve(itemEnt, ref itemEnt.Comp) || !Resolve(storageEnt, ref storageEnt.Comp))
            return false;

        if (!TryComp(itemEnt.Owner, out MetaDataComponent? _))
            return false;

        // GraveShift - no longer makes up an item component that belongs to no entity
        if (!TryComp<ItemComponent>(itemEnt, out var item))
        {
            return _storage.CanInsert((storageEnt.Owner, storageEnt.Comp),
                itemEnt.Owner,
                itemEnt.Comp.Size,
                itemEnt.Comp.Shape,
                out _,
                ignoreStacks: true);
        }

        return _storage.CanInsert(storageEnt, itemEnt, out _, storageEnt.Comp, item, ignoreStacks: true);
    }
}
