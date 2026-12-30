// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Bed.Sleep;
using Content.Shared.Medical.Cryogenics;

namespace Content.Server.Medical;

// Shitmed Change - patients inside a cryo pod get the sleep action.
// Moved here from InsideCryoPodSystem.cs, which official removed when cryo pods migrated to ContainerAir (#47171).
public sealed partial class CryoPodSystem
{
    public override void InitializeInsideCryoPod()
    {
        base.InitializeInsideCryoPod();

        SubscribeLocalEvent<InsideCryoPodComponent, MapInitEvent>(OnInsideMapInit);
        SubscribeLocalEvent<InsideCryoPodComponent, ComponentRemove>(OnInsideRemove);
    }

    private void OnInsideMapInit(Entity<InsideCryoPodComponent> ent, ref MapInitEvent args)
    {
        _actionsSystem.AddAction(ent.Owner, ref ent.Comp.SleepAction, SleepingSystem.SleepActionId, ent.Owner);
    }

    private void OnInsideRemove(Entity<InsideCryoPodComponent> ent, ref ComponentRemove args)
    {
        _actionsSystem.RemoveAction(ent.Owner, ent.Comp.SleepAction);
        _sleepingSystem.TryWaking(ent.Owner);
    }
}
