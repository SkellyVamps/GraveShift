// SPDX-License-Identifier: MIT

using System.Numerics;
using Content.Shared.CardboardBox.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Content.Shared.Movement.Components;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Vehicle;
using Content.Shared.Vehicle.Components;
using Content.Shared.Vehicle.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Shared.CardboardBox;

public abstract partial class SharedCardboardBoxSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedEntityStorageSystem _storage = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private StealthSystem _stealth = default!;
    [Dependency] private VehicleSystem _vehicle = default!;

    [SubscribeLocalEvent]
    private void OnInteracted(Entity<CardboardBoxComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled)
            return;

        if (!TryComp<EntityStorageComponent>(ent, out var box))
            return;

        if (!args.Complex)
        {
            if (box.Open || !box.Contents.Contains(args.User))
                return;
        }

        args.Handled = true;
        _storage.ToggleOpen(args.User, ent, box);

        // GraveShift - start: whoever closes the box from inside moves it, not whoever happened to be put in first
        if (box.Open
            || !box.Contents.Contains(args.User)
            || !TryComp<VehicleComponent>(ent, out var vehicle)
            || vehicle.Operator == args.User
            || !_vehicle.CanOperate((ent, vehicle), args.User))
            return;

        _vehicle.TryRemoveOperator((ent, vehicle));
        _vehicle.TrySetOperator((ent, vehicle), args.User);
        // GraveShift - end
    }

    [SubscribeLocalEvent]
    private void BeforeStorageOpen(Entity<CardboardBoxComponent> ent, ref StorageBeforeOpenEvent args)
    {
        if (ent.Comp.Quiet)
            return;

        if (!_vehicle.TryGetOperator(ent.Owner, out var operatorEnt))
            return;

        if (_timing.CurTime <= ent.Comp.EffectCooldown)
            return;

        if (_net.IsServer)
            RaiseNetworkEvent(new PlayBoxEffectMessage(GetNetEntity(ent), GetNetEntity(operatorEnt.Value.Owner)));

        _audio.PlayPredicted(ent.Comp.EffectSound, ent, args.User);
        ent.Comp.EffectCooldown = _timing.CurTime + ent.Comp.CooldownDuration;
        Dirty(ent);
    }

    [SubscribeLocalEvent]
    private void AfterStorageOpen(Entity<CardboardBoxComponent> ent, ref StorageAfterOpenEvent args)
    {
        // If this box has a stealth/chameleon effect, disable the stealth effect while the box is open.
        if (!TryComp<StealthComponent>(ent, out var stealth))
            return;

        _stealth.SetEnabled(ent, false, stealth);
    }

    [SubscribeLocalEvent]
    private void AfterStorageClosed(Entity<CardboardBoxComponent> ent, ref StorageAfterCloseEvent args)
    {
        // If this box has a stealth/chameleon effect, enable the stealth effect.
        if (!TryComp<StealthComponent>(ent, out var stealth))
            return;

        _stealth.SetEnabled(ent, true, stealth);
        _stealth.SetVisibility(ent, stealth.Data.MaxVisibility);
    }

    /// <summary>
    /// GraveShift - The box passes its damage to who moves it, or to the first mob inside if nobody there is able to.
    /// Official's vehicles only know the first of these.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnDamage(Entity<CardboardBoxComponent> ent, ref DamageChangedEvent args)
    {
        // The client gets the occupant's damage from the server.
        if (_timing.ApplyingState)
            return;

        if (args.DamageDelta == null || !args.DamageIncreased || GetDamagedOccupant(ent) is not { } occupant)
            return;

        _damageable.ChangeDamage(occupant, args.DamageDelta, origin: args.Origin);
    }

    // GraveShift
    private EntityUid? GetDamagedOccupant(EntityUid box)
    {
        if (_vehicle.GetOperatorOrNull(box) is { } driver)
            return driver;

        if (!TryComp<EntityStorageComponent>(box, out var storage))
            return null;

        foreach (var occupant in storage.Contents.ContainedEntities)
        {
            if (HasComp<MobMoverComponent>(occupant))
                return occupant;
        }

        return null;
    }

    [SubscribeLocalEvent]
    private void OnOperatorSet(Entity<CardboardBoxComponent> ent, ref VehicleOperatorSetEvent args)
    {
        if (args.NewOperator != null || args.OldOperator == null)
            return;

        _physics.SetLinearVelocity(ent, Vector2.Zero);
    }
}
