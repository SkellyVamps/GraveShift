// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Chat;
using Content.Goobstation.Common.Radio;
using Content.Server._EinsteinEngines.Language;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.Radio.EntitySystems;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared.Chat;
using Content.Shared.Examine;
using Content.Shared.Speech;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.NanoChat;

// Typed speech in a call. It follows the radio: voice masks, speech verbs, languages and deafness count the same.
public sealed partial class NanoChatCallSystem
{
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private LanguageSystem _language = default!;

    private static readonly Color CallColor = Color.FromHex("#7FD1C2");

    private void InitializeText()
    {
        // Before the radio, which takes the channel off the event once it has sent the message.
        SubscribeLocalEvent<NanoChatCallerComponent, EntitySpokeEvent>(OnSpoke,
            before: [typeof(HeadsetSystem), typeof(RadioSystem)]);
    }

    private void OnSpoke(Entity<NanoChatCallerComponent> ent, ref EntitySpokeEvent args)
    {
        // A message for the radio is not meant for the call.
        if (args.Source != ent.Owner ||
            args.Channel != null ||
            !TryGetPartner(ent, out var listener) ||
            !TryComp<ActorComponent>(listener, out var actor) ||
            HearsInPerson(ent, listener, args))
        {
            return;
        }

        var language = args.Language;
        if (!language.SpeechOverride.AllowRadio)
        {
            var attempt = new LanguageRadioAttemptEvent(language.ID);
            RaiseLocalEvent(ent, ref attempt);
            if (!attempt.Allowed)
                return;

            if (attempt.TranslateTo != null && _prototypes.TryIndex<LanguagePrototype>(attempt.TranslateTo, out var translated))
                language = translated;
        }

        var hearing = new ChatMessageOverrideInRange(language.SpeechOverride.RequireSpeech, language.SpeechOverride.RequireSight);
        RaiseLocalEvent(listener, ref hearing);
        if (hearing.Cancelled)
            return;

        // The chat has already escaped the markup in it.
        var message = args.Message;
        if (!_language.CanUnderstand(listener, language.ID))
            message = _language.ObfuscateSpeech(message, language);

        _chatManager.ChatMessageToOne(ChatChannel.Radio,
            message,
            WrapCallMessage(ent, message, args.IsWhisper, language),
            EntityUid.Invalid,
            false,
            actor.PlayerSession.Channel);
    }

    /// <summary>
    /// Whether the listener reads the message in the local chat anyway. Measured as the chat does it.
    /// </summary>
    private bool HearsInPerson(EntityUid speaker, EntityUid listener, EntitySpokeEvent args)
    {
        var range = args.IsWhisper ? SharedChatSystem.WhisperClearRange : SharedChatSystem.VoiceRange;
        var from = Transform(speaker);
        var to = Transform(listener);
        if (from.MapID != to.MapID ||
            !from.Coordinates.TryDistance(EntityManager, to.Coordinates, out var distance) ||
            distance > range)
        {
            return false;
        }

        return !args.Language.SpeechOverride.RequireLOS || _examine.InRangeUnOccluded(speaker, listener, range);
    }

    private string WrapCallMessage(EntityUid speaker, string message, bool whisper, LanguagePrototype language)
    {
        var identity = new TransformSpeakerNameEvent(speaker, Name(speaker));
        RaiseLocalEvent(speaker, identity);

        var speech = identity.SpeechVerb != null && _prototypes.TryIndex(identity.SpeechVerb.Value, out var masked)
            ? masked
            : _chat.GetSpeechVerb(speaker, message);

        var style = language.SpeechOverride;
        var color = style.Color is { } languageColor
            ? Color.InterpolateBetween(Color.White, languageColor, languageColor.A)
            : CallColor;

        return Loc.GetString(speech.Bold ? "nanochat-call-message-wrap-bold" : "nanochat-call-message-wrap",
            ("color", CallColor),
            ("tag", FormattedMessage.EscapeText(Loc.GetString("nanochat-call-message-tag"))),
            ("name", FormattedMessage.EscapeText(identity.VoiceName)),
            ("verb", Loc.GetString(whisper ? "nanochat-call-verb-whisper" : _random.Pick(speech.SpeechVerbStrings))),
            ("fontType", style.FontId ?? speech.FontId),
            ("fontSize", style.FontSize ?? speech.FontSize),
            ("messageColor", color),
            ("message", message));
    }
}
