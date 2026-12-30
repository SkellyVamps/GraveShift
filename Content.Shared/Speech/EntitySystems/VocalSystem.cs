// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Speech; // Goobstation
using Content.Shared.Actions;
using Content.Shared.Chat;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Humanoid;
using Content.Shared.Random.Helpers;
using Content.Shared.Speech.Components;
using JetBrains.Annotations;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared.Speech.EntitySystems;

public sealed partial class VocalSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedChatSystem _chat = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedHumanoidAppearanceSystem _humanoid = default!; // GraveShift

    [SubscribeLocalEvent]
    private void OnMapInit(Entity<VocalComponent> ent, ref MapInitEvent args)
    {
        // try to add scream action when vocal comp added
        _actions.AddAction(ent.Owner, ref ent.Comp.EmoteActionEntity, ent.Comp.EmoteAction);
        LoadSounds(ent); // Goob - sex-based sounds are loaded on init
        Dirty(ent);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<VocalComponent> ent, ref ComponentShutdown args)
    {
        // remove scream action when component removed
        _actions.RemoveAction(ent.Owner, ent.Comp.EmoteActionEntity);
        Dirty(ent);
    }

    [SubscribeLocalEvent]
    private void OnVoiceChanged(Entity<VocalComponent> ent, ref VoiceChangedEvent args)
    {
        LoadSounds(ent); // GraveShift - the voice is stored on the humanoid, and an override wins over it
    }

    // Goob - sex-based emote sounds (VocalComponent.Sounds)
    [SubscribeLocalEvent]
    private void OnSexChanged(Entity<VocalComponent> ent, ref SexChangedEvent args)
    {
        LoadSounds(ent, args.NewSex);
    }

    // DeltaV - support for changing vocal sounds on the go.
    [SubscribeLocalEvent]
    private void OnSoundsChanged(Entity<VocalComponent> ent, ref SoundsChangedEvent args)
    {
        LoadSounds(ent);
    }

    [SubscribeLocalEvent]
    private void OnEmote(Entity<VocalComponent> ent, ref EmoteEvent args)
    {
        if (args.Handled || !args.Emote.Category.HasFlag(EmoteCategory.Vocal))
            return;

        // snowflake case for wilhelm scream easter egg
        if (args.Emote == ent.Comp.ScreamId)
        {
            args.Handled = TryPlayScreamSound(ent, GetEntity(args.Source));
            return;
        }

        // Goobstation start
        if (TryGetEventSounds(ent.Owner, out var evSounds))
        {
            if (evSounds != null)
                args.Handled = _chat.TryPlayEmoteSound(ent.Owner, evSounds, args.Emote);
            return;
        }
        // Goobstation end

        if (ent.Comp.EmoteSounds is not { } sounds)
            return;

        // just play regular sound based on emote proto
        args.Handled = _chat.TryPlayEmoteSound(ent.Owner, ProtoMan.Index(sounds), args.Emote);
    }

    [SubscribeLocalEvent]
    private void OnEmoteAction(Entity<VocalComponent> ent, ref EmoteActionEvent args)
    {
        if (args.Handled)
            return;

        _chat.TryEmoteWithChat(ent.Owner, args.Emote);
        args.Handled = true;
    }

    // Goob - legacy ScreamActionEvent (still used by some Goob actions)
    [SubscribeLocalEvent]
    private void OnScreamAction(Entity<VocalComponent> ent, ref ScreamActionEvent args)
    {
        if (args.Handled)
            return;

        _chat.TryEmoteWithChat(ent.Owner, ent.Comp.ScreamId);
        args.Handled = true;
    }

    /// <summary>
    /// Copy this component's datafields from one entity to another.
    /// This can't use CopyComp because of the ScreamActionEntity DataField, which should not be copied.
    /// </summary>
    [PublicAPI]
    public void CopyComponent(Entity<VocalComponent?> source, EntityUid target)
    {
        if (!Resolve(source, ref source.Comp))
            return;

        var targetComp = Factory.GetComponent<VocalComponent>();
        targetComp.Sounds = source.Comp.Sounds; // Goob
        targetComp.ScreamId = source.Comp.ScreamId;
        targetComp.SpecialScream = source.Comp.SpecialScream;
        targetComp.SpecialScreamProbability = source.Comp.SpecialScreamProbability;
        targetComp.EmoteAction = source.Comp.EmoteAction;
        targetComp.EmoteSounds = source.Comp.EmoteSounds;
        AddComp(target, targetComp, true);
    }

    private bool TryPlayScreamSound(Entity<VocalComponent> ent, EntityUid user)
    {
        // Goobstation start
        if (TryGetEventSounds(ent.Owner, out var evSounds))
            return evSounds != null && _chat.TryPlayEmoteSound(ent.Owner, evSounds, ent.Comp.ScreamId);
        // Goobstation end

        var random = SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(ent.Owner), GetNetEntity(user));
        if (random.Prob(ent.Comp.SpecialScreamProbability))
        {
            if (_net.IsServer) // TODO: replace this call with PlayPredicted when chat is predicted. (Remember to pass `user` and not `ent` as user)
                _audio.PlayPvs(ent.Comp.SpecialScream, ent.Owner, ent.Comp.SpecialScream.Params);
            return true;
        }

        if (ent.Comp.EmoteSounds is not { } sounds)
            return false;

        return _chat.TryPlayEmoteSound(ent.Owner, ProtoMan.Index(sounds), ent.Comp.ScreamId);
    }

    // Goobstation - GetEmoteSoundsEvent lets other systems override the emote sounds.
    // Returns true if the event was handled; sounds is null if the handler gave no valid prototype.
    private bool TryGetEventSounds(EntityUid uid, out EmoteSoundsPrototype? sounds)
    {
        sounds = null;
        var getSoundEv = new GetEmoteSoundsEvent();
        RaiseLocalEvent(uid, ref getSoundEv);
        if (!getSoundEv.Handled)
            return false;

        // an unknown prototype id falls back to the regular sounds, like before
        if (getSoundEv.EmoteSoundProtoId is { } proto && !ProtoMan.TryIndex(proto, out sounds))
            return false;

        return true;
    }

    /// <summary>
    /// Goob - loads <see cref="VocalComponent.EmoteSounds"/>. GraveShift - the first of these that is there:
    /// <see cref="VocalComponent.SoundsOverride"/>, the voice of the humanoid, <see cref="VocalComponent.Sounds"/>.
    /// Entities without <see cref="HumanoidAppearanceComponent"/> are considered <see cref="Sex.Unsexed"/>.
    /// </summary>
    private void LoadSounds(Entity<VocalComponent> ent, Sex? sex = null)
    {
        // GraveShift start
        var humanoidVoice = _humanoid.TryGetTraits(ent, out var traits) ? traits.EmoteVoice : (ProtoId<EmoteSoundsPrototype>?) null;
        sex ??= _humanoid.GetSex(ent);

        ProtoId<EmoteSoundsPrototype> protoId;
        if (ent.Comp.SoundsOverride != null
            && ent.Comp.SoundsOverride.TryGetValue(sex.Value, out var overrideId)
            && ProtoMan.HasIndex(overrideId))
            protoId = overrideId;
        else if (humanoidVoice is { } voice && ProtoMan.HasIndex(voice))
            protoId = voice;
        else if (ent.Comp.Sounds != null
                 && ent.Comp.Sounds.TryGetValue(sex.Value, out var sexId)
                 && ProtoMan.HasIndex(sexId))
            protoId = sexId;
        else
            return;
        // GraveShift end

        ent.Comp.EmoteSounds = protoId;
        Dirty(ent);
    }
}
