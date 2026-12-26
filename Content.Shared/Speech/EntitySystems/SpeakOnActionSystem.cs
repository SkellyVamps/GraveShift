using Content.Shared.Speech.Components;
using Content.Shared.Actions.Events;
using Content.Shared.ActionBlocker;
using Content.Shared.Chat;
using Content.Shared.Damage.Systems; // Goob
using Content.Shared.FixedPoint; // Goob
using Content.Shared.Magic.Components; // Goob
using Content.Shared._Goobstation.Wizard.Chuuni; // Goob
using Content.Shared._Shitmed.Damage; // Goob
using Content.Shared._Shitmed.Targeting; // Goob
using Content.Shared.Dataset;
using Content.Shared.Random.Helpers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared.Speech.EntitySystems;

public sealed partial class SpeakOnActionSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedChatSystem _chat = default!;
    [Dependency] private DamageableSystem _damageable = default!; // Goob
    [Dependency] private IGameTiming _timing = default!;

    [SubscribeLocalEvent]
    private void OnActionPerformed(Entity<SpeakOnActionComponent> ent, ref ActionPerformedEvent args)
    {
        var user = args.Performer;
        var random = SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(ent));

        // If we can't speak, we can't speak.
        if (!HasComp<SpeechComponent>(user) || !_actionBlocker.CanSpeak(user))
            return;

        if (!random.Prob(ent.Comp.SpeakChance))
            return;

        // Goob. TODO: Remove Aviu from this plane of existence for whatever has occured here.
        var speech = GetDialogue(ent.Comp.DialogueDataset, random) ?? ent.Comp.Sentence;

        if (TryComp(ent, out MagicComponent? magic))
        {
            var invocationEv = new GetSpellInvocationEvent(magic.School, args.Performer);
            RaiseLocalEvent(args.Performer, invocationEv);
            if (invocationEv.Invocation.HasValue)
                speech = invocationEv.Invocation;
            if (invocationEv.ToHeal.GetTotal() > FixedPoint2.Zero)
            {
                _damageable.TryChangeDamage(args.Performer,
                    -invocationEv.ToHeal,
                    true,
                    false,
                    targetPart: TargetBodyPart.All,
                    splitDamage: SplitDamageBehavior.SplitEnsureAll); // Shitmed Change
            }
        }
        // Goob end

        if (string.IsNullOrWhiteSpace(speech))
            return;

        _chat.TrySendInGameICMessage(user, Loc.GetString(speech), InGameICChatType.Speak, false);
    }

    private string? GetDialogue(ProtoId<LocalizedDatasetPrototype>? dialogue, IRobustRandom random)
    {
        if (!ProtoMan.TryIndex(dialogue, out var proto))
            return null;

        return random.Pick(proto.Values);
    }
}
