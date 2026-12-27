using Content.Shared.Body.Events;
using Content.Shared.Body.Prototypes;
using Content.Shared.Metabolism;
using Content.Shared.StatusEffectNew;
using Robust.Shared.Prototypes;

namespace Content.Shared.Body.Systems;

public abstract partial class SharedMetabolizerSystem : EntitySystem
{
    /// <summary>
    /// Updates the metabolic rate multiplier for a given entity,
    /// raising both <see cref="GetMetabolicMultiplierEvent"/> to determine what the multiplier is and <see cref="ApplyMetabolicMultiplierEvent"/> to update relevant components.
    /// </summary>
    /// <param name="uid"></param>
    public void UpdateMetabolicMultiplier(EntityUid uid)
    {
        var getEv = new GetMetabolicMultiplierEvent();
        RaiseLocalEvent(uid, ref getEv);

        var applyEv = new ApplyMetabolicMultiplierEvent(getEv.Multiplier);
        RaiseLocalEvent(uid, ref applyEv);
    }

    /// <summary>
    /// GraveShift: checks if a body has an organ with the given metabolizer type.
    /// Metabolizers are server-side in this fork, so the client always returns false.
    /// </summary>
    public virtual bool BodyHasMetabolizer(EntityUid body, ProtoId<MetabolizerTypePrototype> metabolizer)
    {
        return false;
    }

    // GraveShift start - rushed metabolism, as in official's metabolizer
    [SubscribeLocalEvent]
    private void OnRushedMetabolismApplied(Entity<RushedMetabolismStatusEffectComponent> ent, ref StatusEffectAppliedEvent args)
    {
        UpdateMetabolicMultiplier(args.Target);
    }

    [SubscribeLocalEvent]
    private void OnRushedMetabolismRemoved(Entity<RushedMetabolismStatusEffectComponent> ent, ref StatusEffectRemovedEvent args)
    {
        UpdateMetabolicMultiplier(args.Target);
    }

    [SubscribeLocalEvent]
    private void OnRushedMetabolismMultiplier(Entity<RushedMetabolismStatusEffectComponent> ent,
        ref StatusEffectRelayedEvent<GetMetabolicMultiplierEvent> args)
    {
        var ev = args.Args;
        ev.Multiply(ent.Comp.Multiplier);
        args.Args = ev;
    }
    // GraveShift end
}
