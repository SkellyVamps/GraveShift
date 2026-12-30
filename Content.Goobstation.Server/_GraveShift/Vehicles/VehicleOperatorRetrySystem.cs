// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.ActionBlocker;
using Content.Shared.Buckle.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Vehicle.Components;
using Content.Shared.Vehicle.Systems;
using Robust.Shared.Containers;

namespace Content.Goobstation.Server._GraveShift.Vehicles;

/// <summary>
/// Official's vehicles look for an operator only when somebody gets on. This looks again when somebody who already sits
/// in one becomes able to act, for example a patient who wakes up in a wheelchair or a rider whose handcuffs come off.
/// It also lets an operator move again whose stun has ended.
/// </summary>
public sealed partial class VehicleOperatorRetrySystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private VehicleSystem _vehicle = default!;

    // Looked at one tick after the change. Until then, whatever held them back is still in the middle of its removal:
    // a stun still blocks interaction, and the hands still hold what the handcuffs put there.
    private HashSet<EntityUid> _changed = new();
    private HashSet<EntityUid> _ready = new();

    private bool _updating;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MobMoverComponent, CanMoveUpdatedEvent>(OnCanMoveUpdated);
    }

    private void OnCanMoveUpdated(Entity<MobMoverComponent> ent, ref CanMoveUpdatedEvent args)
    {
        if (!_updating)
            _changed.Add(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Changes made here must not queue the same person again, or it would go on every tick.
        _updating = true;
        foreach (var uid in _ready)
        {
            if (GetVehicle(uid) is not { } vehicle)
                continue;

            if (vehicle.Comp.Operator == null)
                _vehicle.TrySetOperator(vehicle, uid);
            else if (vehicle.Comp.Operator == uid && !_actionBlocker.CanMove(uid))
                _actionBlocker.UpdateCanMove(uid);
        }
        _updating = false;

        _ready.Clear();
        (_ready, _changed) = (_changed, _ready);
    }

    /// <summary>
    /// Finds the vehicle that the entity sits on or in, in the place of its operator.
    /// </summary>
    private Entity<VehicleComponent>? GetVehicle(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid))
            return null;

        EntityUid seat;
        if (TryComp<BuckleComponent>(uid, out var buckle) && buckle.BuckledTo is { } strap && HasComp<StrapVehicleComponent>(strap))
            seat = strap;
        else if (_container.TryGetContainingContainer(uid, out var container)
                 && TryComp<ContainerVehicleComponent>(container.Owner, out var containerVehicle)
                 && containerVehicle.ContainerId == container.ID)
            seat = container.Owner;
        else
            return null;

        return TryComp<VehicleComponent>(seat, out var vehicle) ? (seat, vehicle) : null;
    }
}
