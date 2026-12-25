// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.EntityTable;
using Content.Shared.Roles;
using JetBrains.Annotations;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.Skills;

/// <summary>
/// Puts some different random entries of a table, such as skill handbooks, into the bag of a new crew member.
/// </summary>
[UsedImplicitly]
public sealed partial class AddHandbooksSpecial : JobSpecial
{
    [DataField(required: true)]
    public ProtoId<EntityTablePrototype> Table;

    [DataField]
    public int Amount = 3;

    public override void AfterEquip(EntityUid mob)
    {
        IoCManager.Resolve<IEntityManager>().System<CrewSkillsSystem>().GiveBooks(mob, Table, Amount);
    }
}
