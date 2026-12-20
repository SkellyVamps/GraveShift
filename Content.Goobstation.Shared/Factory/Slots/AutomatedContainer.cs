// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Containers;

namespace Content.Goobstation.Shared.Factory.Slots;

/// <summary>
/// Abstraction over a <see cref="BaseContainer"/> on the machine.
/// </summary>
public sealed partial class AutomatedContainer : AutomationSlot
{
    /// <summary>
    /// The ID of the container to use.
    /// </summary>
    [DataField(required: true)]
    public string ContainerId = string.Empty;

    [DataField(required: true)]
    public int MaxItems;

    private SharedContainerSystem _container;

    public BaseContainer Container;

    public override void Initialize()
    {
        base.Initialize();

        _container = EntMan.System<SharedContainerSystem>();

        // GraveShift - entities loaded from older maps may not have the container yet
        // (official renamed the disposal unit's container), so create it if it is missing.
        Container = _container.TryGetContainer(Owner, ContainerId, out var existing)
            ? existing
            : _container.EnsureContainer<Container>(Owner, ContainerId);
    }

    public override bool Insert(EntityUid item)
    {
        return base.Insert(item) && _container.Insert(item, Container);
    }

    public override bool CanInsert(EntityUid item)
    {
        return base.CanInsert(item)
            && Container.Count < MaxItems
            && _container.CanInsert(item, Container);
    }

    public override EntityUid? GetItem(EntityUid? filter)
    {
        foreach (var item in Container.ContainedEntities)
        {
            if (_filter.IsAllowed(filter, item))
                return item;
        }

        return null;
    }
}
