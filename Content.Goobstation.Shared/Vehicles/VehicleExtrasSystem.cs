// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Shared._vg.TileMovement;
using Content.Shared.Access.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Audio;
using Content.Shared.Buckle.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Destructible;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mech.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Vehicle;
using Content.Shared.Vehicle.Components;
using Content.Shared.Vehicle.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Goobstation.Shared.Vehicles;

/// <summary>
/// GraveShift - Goob's vehicle features on top of official's <see cref="VehicleSystem"/>, which decides who operates a vehicle.
/// </summary>
public sealed partial class VehicleExtrasSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAmbientSoundSystem _ambientSound = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedVirtualItemSystem _virtualItem = default!;
    [Dependency] private VehicleSystem _vehicle = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;

    private static readonly EntProtoId HornActionId = "ActionHorn";
    private static readonly EntProtoId SirenActionId = "ActionSiren";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VehicleExtrasComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<VehicleExtrasComponent, VehicleOperatorSetEvent>(OnOperatorSet);
        SubscribeLocalEvent<VehicleExtrasComponent, VehicleCanRunEvent>(OnCanRun);
        SubscribeLocalEvent<VehicleExtrasComponent, CanMoveUpdatedEvent>(OnCanMoveUpdated);

        SubscribeLocalEvent<VehicleExtrasComponent, StrappedEvent>(OnStrapped);
        SubscribeLocalEvent<VehicleExtrasComponent, UnstrappedEvent>(OnUnstrapped);
        SubscribeLocalEvent<VehicleExtrasComponent, GetAdditionalAccessEvent>(OnGetAdditionalAccess);

        SubscribeLocalEvent<VehicleExtrasComponent, HornActionEvent>(OnHorn);
        SubscribeLocalEvent<VehicleExtrasComponent, SirenActionEvent>(OnSiren);
        SubscribeLocalEvent<VehicleExtrasComponent, ItemSlotEjectAttemptEvent>(OnItemSlotEject);
        SubscribeLocalEvent<VehicleExtrasComponent, BreakageEventArgs>(OnBreak);
        SubscribeLocalEvent<VehicleExtrasComponent, DamageChangedEvent>(OnRepair);
        SubscribeLocalEvent<VehicleExtrasComponent, RefreshWeightlessModifiersEvent>(OnRefreshWeightlessModifiers);
        SubscribeLocalEvent<RelayInputMoverComponent, UpdateCanMoveEvent>(OnDriverCanMove);
    }

    private void OnStartup(Entity<VehicleExtrasComponent> ent, ref ComponentStartup args)
    {
        // Tells everybody whether the engine is running before anyone has touched the vehicle.
        if (_net.IsServer)
            _vehicle.RefreshCanRun(ent.Owner);
    }

    private void OnRefreshWeightlessModifiers(Entity<VehicleExtrasComponent> ent, ref RefreshWeightlessModifiersEvent args)
    {
        args.WeightlessModifier = 0;
    }

    private void OnOperatorSet(Entity<VehicleExtrasComponent> ent, ref VehicleOperatorSetEvent args)
    {
        if (args.OldOperator != null)
        {
            if (ent.Comp.HornAction is { } horn)
                _actions.RemoveAction(horn);
            if (ent.Comp.SirenAction is { } siren)
                _actions.RemoveAction(siren);

            if (ent.Comp.ActiveOverlay is { } overlay)
                QueueDel(overlay);
            ent.Comp.ActiveOverlay = null;
        }

        if (args.NewOperator is { } newOperator)
        {
            if (ent.Comp.HornSound != null)
                _actions.AddAction(newOperator, ref ent.Comp.HornAction, HornActionId, ent);
            if (ent.Comp.SirenSound != null)
                _actions.AddAction(newOperator, ref ent.Comp.SirenAction, SirenActionId, ent);

            SetupOverlay(ent);
        }

        UpdateDriver(ent);
    }

    private void SetupOverlay(Entity<VehicleExtrasComponent> ent)
    {
        if (ent.Comp.OverlayPrototype == null || _net.IsClient)
            return;

        var overlay = SpawnAttachedTo(ent.Comp.OverlayPrototype, Transform(ent).Coordinates);
        _transform.SetParent(overlay, ent);
        _transform.SetLocalPosition(overlay, Vector2.Zero);
        _transform.SetLocalRotation(overlay, Angle.Zero);
        ent.Comp.ActiveOverlay = overlay;
    }

    private void OnCanRun(Entity<VehicleExtrasComponent> ent, ref VehicleCanRunEvent args)
    {
        if (ent.Comp.IsBroken)
            args.CanRun = false;
    }

    private void OnCanMoveUpdated(Entity<VehicleExtrasComponent> ent, ref CanMoveUpdatedEvent args)
    {
        if (_timing.ApplyingState)
            return;

        // Only an engine with a key makes a sound. Not args.CanMove: this event is also passed on from the operator.
        if (HasComp<GenericKeyedVehicleComponent>(ent))
            _ambientSound.SetAmbience(ent, _actionBlocker.CanMove(ent));

        UpdateDriver(ent);
    }

    /// <summary>
    /// Tells the vehicle when somebody starts or stops to drive it: gets on or off, or the engine starts or stops under them.
    /// </summary>
    private void UpdateDriver(Entity<VehicleExtrasComponent> ent)
    {
        if (!TryComp<VehicleComponent>(ent, out var vehicle))
            return;

        var driver = _actionBlocker.CanMove(ent) ? vehicle.Operator : null;
        if (ent.Comp.Driver == driver)
            return;

        var oldDriver = ent.Comp.Driver;
        ent.Comp.Driver = driver;
        Dirty(ent);

        if (oldDriver != null)
        {
            RemComp<TileMovementComponent>(ent);

            var stopEv = new VehicleDriverChangedEvent(oldDriver.Value, false);
            RaiseLocalEvent(ent, ref stopEv);
        }

        if (driver != null)
        {
            if (HasComp<TileMovementComponent>(driver))
                EnsureComp<TileMovementComponent>(ent);

            var startEv = new VehicleDriverChangedEvent(driver.Value, true);
            RaiseLocalEvent(ent, ref startEv);
        }
    }

    private void OnHorn(Entity<VehicleExtrasComponent> ent, ref HornActionEvent args)
    {
        if (args.Handled
            || ent.Comp.HornSound == null
            || _vehicle.GetOperatorOrNull(ent.Owner) != args.Performer)
            return;

        _audio.PlayPvs(ent.Comp.HornSound, ent);
        args.Handled = true;

        var hornedEv = new VehicleHornedEvent(args.Performer);
        RaiseLocalEvent(ent, ref hornedEv);
    }

    private void OnSiren(Entity<VehicleExtrasComponent> ent, ref SirenActionEvent args)
    {
        if (args.Handled
            || ent.Comp.SirenSound == null
            || _vehicle.GetOperatorOrNull(ent.Owner) != args.Performer)
            return;

        ent.Comp.SirenStream = ent.Comp.SirenEnabled
            ? _audio.Stop(ent.Comp.SirenStream)
            : _audio.PlayPvs(ent.Comp.SirenSound, ent)?.Entity;
        ent.Comp.SirenEnabled = !ent.Comp.SirenEnabled;
        args.Handled = true;
    }

    /// <summary>
    /// Handcuffed people cannot drive any of these vehicles or a mech, not even those that need no hands.
    /// </summary>
    private void OnDriverCanMove(Entity<RelayInputMoverComponent> ent, ref UpdateCanMoveEvent args)
    {
        // The relay is still there while it is being removed. Somebody who gets off must be able to walk away.
        if (ent.Comp.LifeStage > ComponentLifeStage.Running)
            return;

        if ((HasComp<VehicleExtrasComponent>(ent.Comp.RelayEntity) || HasComp<MechComponent>(ent.Comp.RelayEntity))
            && TryComp<CuffableComponent>(ent, out var cuffable)
            && !cuffable.CanStillInteract)
            args.Cancel();
    }

    private void OnItemSlotEject(Entity<VehicleExtrasComponent> ent, ref ItemSlotEjectAttemptEvent args)
    {
        if (!ent.Comp.PreventEjectOfKey
            || !TryComp<GenericKeyedVehicleComponent>(ent, out var keyed)
            || args.Slot.ID != keyed.ContainerId
            || _vehicle.GetOperatorOrNull(ent.Owner) is not { } driver
            || args.User == driver)
            return;

        args.Cancelled = true;
    }

    private void OnBreak(Entity<VehicleExtrasComponent> ent, ref BreakageEventArgs args)
    {
        SetBroken(ent, true);
    }

    private void OnRepair(Entity<VehicleExtrasComponent> ent, ref DamageChangedEvent args)
    {
        if (ent.Comp.IsBroken && args.Damageable.TotalDamage == FixedPoint2.Zero)
            SetBroken(ent, false);
    }

    private void SetBroken(Entity<VehicleExtrasComponent> ent, bool broken)
    {
        ent.Comp.IsBroken = broken;
        Dirty(ent);
        _vehicle.RefreshCanRun(ent.Owner);
    }

    #region Mounts that walk by themselves

    // Trevor the horse is not a vehicle: nobody steers him, so he has no operator. His rider still holds on to him.

    private void OnStrapped(Entity<VehicleExtrasComponent> ent, ref StrappedEvent args)
    {
        // A client also gets this for everybody who already sits there when the mount comes into view.
        if (_timing.ApplyingState
            || HasComp<VehicleComponent>(ent)
            || !TryComp<VehicleHandBlockerComponent>(ent, out var blocker)
            || !HasComp<HandsComponent>(args.Buckle))
            return;

        _virtualItem.TrySpawnUnremoveableVirtualItemInHand(ent, args.Buckle, blocker.BlockedHands, dropOthers: true);
    }

    private void OnUnstrapped(Entity<VehicleExtrasComponent> ent, ref UnstrappedEvent args)
    {
        if (!_timing.ApplyingState && !HasComp<VehicleComponent>(ent))
            _virtualItem.DeleteInHandsMatching(args.Buckle, ent);
    }

    private void OnGetAdditionalAccess(Entity<VehicleExtrasComponent> ent, ref GetAdditionalAccessEvent args)
    {
        if (!HasComp<VehicleComponent>(ent) && TryComp<StrapComponent>(ent, out var strap))
            args.Entities.UnionWith(strap.BuckledEntities);
    }

    #endregion
}
