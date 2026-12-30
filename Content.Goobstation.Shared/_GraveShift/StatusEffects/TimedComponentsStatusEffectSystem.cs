// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common._GraveShift.StatusEffects;
using Content.Shared.Alert;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Goobstation.Shared._GraveShift.StatusEffects;

/// <summary>
/// Gives and takes the components of <see cref="TimedComponentsStatusEffectComponent"/>.
/// </summary>
public sealed partial class TimedComponentsStatusEffectSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private EntityQuery<StatusEffectComponent> _effectQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        // After the alert is cleared, so that listeners of our own event can show another one in its place.
        SubscribeLocalEvent<TimedComponentsStatusEffectComponent, StatusEffectRemovedEvent>(OnRemoved,
            after: [typeof(StatusEffectAlertSystem)]);

        // After the alert is updated, to put its start time back.
        SubscribeLocalEvent<TimedComponentsStatusEffectComponent, StatusEffectEndTimeUpdatedEvent>(OnEndTimeUpdated,
            after: [typeof(StatusEffectAlertSystem)]);
    }

    [SubscribeLocalEvent]
    private void OnApplied(Entity<TimedComponentsStatusEffectComponent> ent, ref StatusEffectAppliedEvent args)
    {
        // An effect that came from the server rather than from the client's own prediction.
        if (_net.IsClient && !IsClientSide(ent))
            GrantReceived(ent, args.Target);
        else
            Grant(ent, args.Target);
    }

    [SubscribeLocalEvent]
    private void OnReapplied(Entity<TimedComponentsStatusEffectComponent> ent, ref TimedStatusEffectReappliedEvent args)
    {
        // Something else may have taken the component away in the meantime: applying the effect again brings it back,
        // also when that does not make the effect last longer.
        if (_effectQuery.TryComp(ent, out var effect) && effect.Applied)
            Grant(ent, args.Target);

        ent.Comp.AlertStart = null;

        if (args.Adding
            && TryComp<StatusEffectAlertComponent>(ent, out var alert)
            && _alerts.TryGetAlertState(args.Target, ProtoMan.Index(alert.Alert).AlertKey, out var state))
            ent.Comp.AlertStart = state.Cooldown?.startTime;
    }

    /// <summary>
    /// Added time makes the alert's cooldown longer, but does not start it anew.
    /// </summary>
    private void OnEndTimeUpdated(Entity<TimedComponentsStatusEffectComponent> ent, ref StatusEffectEndTimeUpdatedEvent args)
    {
        if (ent.Comp.AlertStart is not { } start)
            return;

        ent.Comp.AlertStart = null;

        if (args.EndTime is { } end && TryComp<StatusEffectAlertComponent>(ent, out var alert) && alert.ShowDuration)
            _alerts.ShowAlert(args.Target, alert.Alert, cooldown: (start, end));
    }

    private void OnRemoved(Entity<TimedComponentsStatusEffectComponent> ent, ref StatusEffectRemovedEvent args)
    {
        if (TerminatingOrDeleted(args.Target))
            return;

        foreach (var name in ent.Comp.Granted)
        {
            // The client may not know a component that only exists on the server.
            if (!Factory.TryGetRegistration(name, out var registration))
                continue;

            // The server's state already says whether the target still has this one.
            if (_timing.ApplyingState && registration.NetID != null)
                continue;

            RemComp(args.Target, registration.Type);
        }

        if (_timing.ApplyingState || Prototype(ent) is not { } prototype)
            return;

        var ev = new TimedStatusEffectEndedEvent(prototype.ID);
        RaiseLocalEvent(args.Target, ref ev);
    }

    /// <summary>
    /// These effects run on game time: a target that is paused, for example while polymorphed, does not save its effects up.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnUnpaused(Entity<TimedComponentsStatusEffectComponent> ent, ref EntityUnpausedEvent args)
    {
        if (_effectQuery.TryComp(ent, out var effect)
            && effect.AppliedTo is { } target
            && Prototype(ent) is { } prototype)
            _status.TryRemoveTime(target, prototype.ID, args.PausedTime);
    }

    private void Grant(Entity<TimedComponentsStatusEffectComponent> ent, EntityUid target)
    {
        foreach (var (name, entry) in ent.Comp.Components)
        {
            if (HasComp(target, Factory.GetRegistration(name).Type))
                continue;

            EntityManager.AddComponent(target, entry);

            if (ent.Comp.Granted.Contains(name))
                continue;

            ent.Comp.Granted.Add(name);
            Dirty(ent);
        }
    }

    /// <summary>
    /// Networked components arrive by themselves, so only add the others, and only those the server added too.
    /// </summary>
    private void GrantReceived(Entity<TimedComponentsStatusEffectComponent> ent, EntityUid target)
    {
        foreach (var (name, entry) in ent.Comp.Components)
        {
            var registration = Factory.GetRegistration(name);

            if (registration.NetID == null && ent.Comp.Granted.Contains(name) && !HasComp(target, registration.Type))
                EntityManager.AddComponent(target, entry);
        }
    }
}
