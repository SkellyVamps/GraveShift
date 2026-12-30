// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common._GraveShift.StatusEffects;
using Content.Goobstation.Shared._GraveShift.Temperature; // GraveShift
using Content.Goobstation.Shared.Shadowling;
using Content.Goobstation.Shared.Shadowling.Components;
using Content.Goobstation.Shared.Shadowling.Components.Abilities.PreAscension;
using Content.Server.Temperature.Components;
using Content.Shared.Actions;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Temperature.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server.Shadowling.Systems.Abilities.PreAscension;

/// <summary>
/// This handles Icy Veins logic. An AOE ability that lowers the temperature
/// of targets nearby and paralyzes them for a very short amount.
/// </summary>
public sealed partial class ShadowlingIcyVeinsSystem : EntitySystem
{
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private Content.Server.Temperature.Systems.TemperatureSystem _temperature = default!;
    [Dependency] private BodyRewarmingSystem _rewarming = default!; // GraveShift
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ShadowlingIcyVeinsComponent, IcyVeinsEvent>(OnIcyVeins);
        SubscribeLocalEvent<ShadowlingIcyVeinsComponent, MapInitEvent>(OnStartup);
        SubscribeLocalEvent<ShadowlingIcyVeinsComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStartup(Entity<ShadowlingIcyVeinsComponent> ent, ref MapInitEvent args)
        => _actions.AddAction(ent.Owner, ref ent.Comp.ActionEnt, ent.Comp.ActionId);

    private void OnShutdown(Entity<ShadowlingIcyVeinsComponent> ent, ref ComponentShutdown args)
        => _actions.RemoveAction(ent.Owner, ent.Comp.ActionEnt);

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_timing.IsFirstTimePredicted)
            return;

        // Target's temperature adjusts to normal in a minute or so after the effect.
        // That means, they won't take lots of damage from this ability but they will be slowed down.
        var query = EntityQueryEnumerator<IcyVeinsTargetComponent>();
        while (query.MoveNext(out var uid, out var target))
        {
            if (TryComp<TemperatureComponent>(uid, out var temp))
            {
                target.Timer -= frameTime;

                if (target.Timer <= 0)
                {
                    _rewarming.HoldRewarming(uid); // GraveShift - a Void Curse at the same time starts the warming again
                    _temperature.ForceChangeTemperature(uid, temp.Temperature - target.DecreaseTempByValue, temp); // Goob - Temperature is access-restricted now
                    if (temp.Temperature <= target.MinTargetTemperature)
                    {
                        RemComp<IcyVeinsTargetComponent>(uid);
                        _rewarming.StartRewarming(uid); // GraveShift - bodies are too heavy now to recover on their own
                    }

                    target.Timer = target.TimeUntilNextDecrease;
                }
            }
        }
    }

    private void OnIcyVeins(EntityUid uid, ShadowlingIcyVeinsComponent component, IcyVeinsEvent args)
    {
        if (args.Handled)
            return;

        foreach (var target in _lookup.GetEntitiesInRange(_transform.GetMapCoordinates(args.Performer), component.Range))
        {
            TryIcyVeins(target, component);
        }

        var effectEnt = Spawn(component.IcyVeinsEffect, _transform.GetMapCoordinates(uid));
        _transform.SetParent(effectEnt, uid);
        _audio.PlayPvs(component.IcyVeinsSound, uid, AudioParams.Default.WithVolume(-1f));
        args.Handled = true;
    }

    private void TryIcyVeins(EntityUid target, ShadowlingIcyVeinsComponent component)
    {
        if (!HasComp<MobStateComponent>(target)
            || !HasComp<TemperatureComponent>(target)
            || HasComp<ShadowlingComponent>(target)
            || HasComp<ThrallComponent>(target))
            return;

        EnsureComp<IcyVeinsTargetComponent>(target);
        _rewarming.HoldRewarming(target); // GraveShift - remembers the temperature from before the chill
        _popup.PopupEntity(Loc.GetString("shadowling-icy-veins-activated"), target, target, PopupType.MediumCaution);

        if (!HasComp<StatusEffectReceiverComponent>(target)) // GraveShift
            return;

        _stun.TryUpdateParalyzeDuration(target, TimeSpan.FromSeconds(component.ParalyzeTime));
    }
}
