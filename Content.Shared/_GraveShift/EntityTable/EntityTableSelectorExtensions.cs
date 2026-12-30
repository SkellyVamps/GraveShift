// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.EntityTable;
using Content.Shared.EntityTable.EntitySelectors;
using Robust.Shared.Prototypes;

namespace Content.Shared._GraveShift.EntityTable;

public static class EntityTableSelectorExtensions
{
    /// <summary>
    /// Everything that a selector could give, whether it is a single entry or a list with lists inside. Conditions
    /// that ask something about "the entry they are on" use this, so that they also work on a list.
    /// </summary>
    public static HashSet<EntProtoId> GetPossibleSpawns(
        this EntityTableSelector selector,
        IEntityManager entMan,
        IPrototypeManager proto,
        EntityTableContext ctx)
    {
        return selector.ListSpawns(entMan, proto, ctx).Select(entry => entry.spawn).ToHashSet();
    }
}
