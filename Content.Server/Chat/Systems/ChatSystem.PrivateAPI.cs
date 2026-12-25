// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.IdentityManagement;
using Content.Shared.Radio;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Utility;
using Content.Goobstation.Shared.Loudspeaker.Events; // goob - loudspeakers
using System.Collections.Immutable; // Goobstation - Starlight collective mind port
using System.Globalization;
using Content.Server._Goobstation.Wizard.Systems;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Effects;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Server._EinsteinEngines.Language; // Einstein Engines - Language
using Content.Server.Speech; // Einstein Engines - Language
using Content.Server.Players.RateLimiting;
using Content.Shared.Speech.Prototypes;
using Content.Shared.Speech.Components;
using Content.Server.Speech.EntitySystems;
using Content.Shared.Speech.EntitySystems;
using Content.Server.Station.Systems;
using Content.Shared._Goobstation.Wizard.Chuuni;
using Content.Shared.ActionBlocker;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared._Starlight.CollectiveMind; // Goobstation - Starlight collective mind port
using Content.Shared.Examine;
using Content.Shared.Ghost;
using Content.Shared._EinsteinEngines.Language; // Einstein Engines - Language
using Content.Shared.Mobs.Systems;
using Content.Shared.Players.RateLimiting;
using Content.Goobstation.Common.Chat;
using Content.Goobstation.Common.Traits;
using Robust.Server.Player;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;
using Robust.Shared.Replays;
using Content.Shared._RMC14.CCVar;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Traits.Assorted;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{

    // Goobstation - Starlight collective mind port
    private void SendCollectiveMindChat(EntityUid source, string message, CollectiveMindPrototype? collectiveMind)
    {
        if (_mobStateSystem.IsDead(source) || collectiveMind == null || message == "" || !TryComp<CollectiveMindComponent>(source, out var sourseCollectiveMindComp) || !sourseCollectiveMindComp.Minds.ContainsKey(collectiveMind.ID))
            return;

        var clients = Filter.Empty();
        var clientsSeeNames = Filter.Empty();
        var mindQuery = EntityQueryEnumerator<CollectiveMindComponent, ActorComponent>();
        while (mindQuery.MoveNext(out var uid, out var collectMindComp, out var actorComp))
        {
            if (_mobStateSystem.IsDead(uid))
                continue;

            if (collectMindComp.Minds.ContainsKey(collectiveMind.ID) || collectMindComp.HearAll)
            {
                if (collectMindComp.SeeAllNames)
                    clientsSeeNames.AddPlayer(actorComp.PlayerSession);
                else
                    clients.AddPlayer(actorComp.PlayerSession);
            }
        }

        var Number = $"{sourseCollectiveMindComp.Minds[collectiveMind.ID]}";

        var admins = _adminManager.ActiveAdmins
            .Select(p => p.Channel);

        string messageWrap = Loc.GetString("collective-mind-chat-wrap-message",
            ("message", message),
            ("channel", collectiveMind.LocalizedName),
            ("number", Number));
        string namedMessageWrap = Loc.GetString("collective-mind-chat-wrap-message-named",
            ("source", source),
            ("message", message),
            ("channel", collectiveMind.LocalizedName));
        string adminMessageWrap = Loc.GetString("collective-mind-chat-wrap-message-admin",
            ("source", source),
            ("message", message),
            ("channel", collectiveMind.LocalizedName),
            ("number", Number));

        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"CollectiveMind chat from {ToPrettyString(source):Player}: {message}");

        // send to normal clients
        _chatManager.ChatMessageToManyFiltered(clients,
            ChatChannel.CollectiveMind,
            message,
            collectiveMind.ShowNames ? namedMessageWrap : messageWrap,
            source,
            false,
            true,
            collectiveMind.Color);

        // send to normal clients that should always see names, aka ghosts
        _chatManager.ChatMessageToManyFiltered(clientsSeeNames,
            ChatChannel.CollectiveMind,
            message,
            namedMessageWrap,
            source,
            false,
            true,
            collectiveMind.Color);

        // FOR ADMINS
        _chatManager.ChatMessageToMany(ChatChannel.CollectiveMind,
            message,
            adminMessageWrap,
            source,
            false,
            true,
            admins,
            collectiveMind.Color);
    }

    private void SendEntitySpeak(
        EntityUid source,
        string originalMessage,
        ChatTransmitRange range,
        string? nameOverride,
        LanguagePrototype language, // Einstein Engines - Language
        bool hideLog = false,
        bool ignoreActionBlocker = false,
        Color? colorOverride = null // Goobstation
        )
    {
        if (!_actionBlocker.CanSpeak(source) && !ignoreActionBlocker)
            return;

        // The Original Message [-] Einstein Engines - Language
        // Goob - Fix (malformed markup throws)
        var message = FormattedMessage.RemoveMarkupPermissive(originalMessage);  // Remove markup before transforming.
        message = FormattedMessage.EscapeText(message); // Escape after removing markup
        message = TransformSpeech(source, message, language);

        if (message.Length == 0)
            return;

        var speech = GetSpeechVerb(source, message);

        // get the entity's apparent name (if no override provided).
        string name;
        if (nameOverride != null)
        {
            name = nameOverride;
        }
        else
        {
            var nameEv = new TransformSpeakerNameEvent(source, Name(source));
            RaiseLocalEvent(source, nameEv);
            name = nameEv.VoiceName;
            // Check for a speech verb override
            speech = GetSpeechVerb(source, message, nameEv); // GraveShift - knows the voice disguiser
        }

        var messageName = ChatNameLinks ? $"[textlink=\"{FormattedMessage.EscapeStringParameter(name)}\" entity=\"{GetNetEntity(source)}\" entitynamecolor=\"true\"]" : FormattedMessage.EscapeText(name);

        // Einstein Engines - Language begin
        // var wrappedMessage = Loc.GetString((speech.Bold ? "chat-manager-entity-say-bold-wrap-message" : "chat-manager-entity-say-wrap-message") + wrappedMessagePostfix, // Goob edit
        //     ("entityName", name),
        //     ("verb", Loc.GetString(_random.Pick(speech.SpeechVerbStrings))),
        //     ("fontType", speech.FontId),
        //     ("fontSize", speech.FontSize),
        //     ("message", FormattedMessage.EscapeText(message)));

        var typeLOS = SpeakRespectsLOS || language.SpeechOverride.RequireLOS;
        if (!language.SpeechOverride.RequireSpeech && language.SpeechOverride.RequireLOS)
        {
            // Since this is basically an emote, make it act like an emote for identity.
            var ent = Identity.Entity(source, EntityManager);
            name = nameOverride ?? Name(ent);
            // Rebuild the (escaped / linked) display name for the identity name, same as official's messageName above.
            messageName = ChatNameLinks ? $"[textlink=\"{FormattedMessage.EscapeStringParameter(name)}\" entity=\"{GetNetEntity(source)}\" entitynamecolor=\"true\"]" : FormattedMessage.EscapeText(name);
        }

        // The chat message wrapped in a "x says y" string.
        var wrappedMessage = WrapPublicMessage(source, messageName, message, language: language, colorOverride);
        // The chat message obfuscated via language obfuscation.
        var obfuscated = SanitizeInGameICMessage(source, _language.ObfuscateSpeech(message, language), out var emoteStr, true, _configurationManager.GetCVar(CCVars.ChatPunctuation),
        (!CultureInfo.CurrentCulture.IsNeutralCulture && CultureInfo.CurrentCulture.Parent.Name == "en")
        || (CultureInfo.CurrentCulture.IsNeutralCulture && CultureInfo.CurrentCulture.Name == "en"));
        // The language-obfuscated message wrapped in a "x says y" string.
        var wrappedObfuscated = WrapPublicMessage(source, messageName, obfuscated, language: language, colorOverride);
        // Einstein Engines - Language end

        SendInVoiceRange(
            ChatChannel.Local,
            name,
            message,
            wrappedMessage,
            obfuscated,
            wrappedObfuscated,
            source,
            range,
            languageOverride: language, // Einstein Engines - Language
            checkLOS: typeLOS // Floofstation - Check Line-Of-Sight
            );

        var ev = new EntitySpokeEvent(source, message, null, false, language); // Einstein Engines - Language
        RaiseLocalEvent(source, ev, true);

        // To avoid logging any messages sent by entities that are not players, like vendors, cloning, etc.
        // Also doesn't log if hideLog is true.
        if (!HasComp<ActorComponent>(source) || hideLog)
            return;

        if (originalMessage == message)
        {
            if (name != Name(source))
                _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Say from {source} as {name}: {originalMessage}.");
            else
                _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Say from {source}: {originalMessage}.");
        }
        else
        {
            if (name != Name(source))
                _adminLogger.Add(LogType.Chat, LogImpact.Low,
                    $"Say from {source} as {name}, original: {originalMessage}, transformed: {message}.");
            else
                _adminLogger.Add(LogType.Chat, LogImpact.Low,
                    $"Say from {source}, original: {originalMessage}, transformed: {message}.");
        }
    }

    private void SendEntityWhisper(
        EntityUid source,
        string originalMessage,
        ChatTransmitRange range,
        RadioChannelPrototype? channel,
        string? nameOverride,
        LanguagePrototype language, // Einstein Engines - Language
        bool hideLog = false,
        bool ignoreActionBlocker = false,
        Color? colorOverride = null // Goobstation
        )
    {
        if (!_actionBlocker.CanSpeak(source) && !ignoreActionBlocker)
            return;

        // Goob edit start
        var message = FormattedMessage.RemoveMarkupPermissive(originalMessage); // Goob - Fix (malformed markup throws)
        message = FormattedMessage.EscapeText(message);
        message = TransformSpeech(source, message, language); // Einstein Engines - Language
        // Goob edit end
        if (message.Length == 0)
            return;

        // get the entity's name by visual identity (if no override provided).
        string nameIdentity = FormattedMessage.EscapeText(nameOverride ?? Identity.Name(source, EntityManager));
        // get the entity's name by voice (if no override provided).
        string name;
        if (nameOverride != null)
        {
            name = nameOverride;
        }
        else
        {
            var nameEv = new TransformSpeakerNameEvent(source, Name(source));
            RaiseLocalEvent(source, nameEv);
            name = nameEv.VoiceName;
            // GraveShift - from further away the body shows its visible identity, which must not go with a disguised voice
            if (nameEv.Disguised)
                nameIdentity = FormattedMessage.EscapeText(name);
        }
        name = FormattedMessage.EscapeText(name);

        // Goobstation start

        if (!language.SpeechOverride.RequireSpeech && language.SpeechOverride.RequireLOS)
        {
            // Since this is basically an emote, make it act like an emote for identity.
            var ent = Identity.Entity(source, EntityManager);
            name = FormattedMessage.EscapeText(nameOverride ?? Name(ent));
        }

        var languageObfuscatedMessage = SanitizeInGameICMessage(source, _language.ObfuscateSpeech(message, language), out var emoteStr, true, _configurationManager.GetCVar(CCVars.ChatPunctuation),
        (!CultureInfo.CurrentCulture.IsNeutralCulture && CultureInfo.CurrentCulture.Parent.Name == "en")
        || (CultureInfo.CurrentCulture.IsNeutralCulture && CultureInfo.CurrentCulture.Name == "en")); // Einstein Engines - Language

        // Goobstation End

        foreach (var (session, data) in GetRecipients(source, WhisperMuffledRange))
        {
            if (session.AttachedEntity is not { Valid: true } listener)
                continue;
            listener = session.AttachedEntity.Value;

            if (MessageRangeCheck(session, data, range) != MessageRangeCheckResult.Full)
                continue; // Won't get logged to chat, and ghosts are too far away to see the pop-up, so we just won't send it to them.

            // Goob edit start
            var evSight = new ChatMessageOverrideInRange(language.SpeechOverride.RequireSpeech, language.SpeechOverride.RequireSight);
            RaiseLocalEvent(listener, ref evSight);
            if (evSight.Cancelled) continue;
            // Goob edit end

            // Einstein Engines - Language begin
            var canUnderstandLanguage = _language.CanUnderstand(listener, language.ID);
            // How the entity perceives the message depends on whether it can understand its language
            var perceivedMessage = canUnderstandLanguage ? message : languageObfuscatedMessage;

            // Result is the intermediate message derived from the perceived one via obfuscation
            // Wrapped message is the result wrapped in an "x says y" string
            // Floof: handle languages that require LOS
            string result, wrappedMessage;
            if (!language.SpeechOverride.RequireLOS && data.Range <= WhisperClearRange
                || _examineSystem.InRangeUnOccluded(source, listener, WhisperClearRange)
                || data.Observer)
            {
                // Scenario 1: the listener can clearly understand the message
                result = perceivedMessage;
                wrappedMessage = WrapWhisperMessage(source, "chat-manager-entity-whisper-wrap-message", name, result, language, colorOverride);
            }
            else if (_examineSystem.InRangeUnOccluded(source, listener, WhisperMuffledRange)) // UNEDIT FROM Einstein Engines - Language // They are out of date, this has been reverted to current ChatSystem
            {
                // Scenario 2: if the listener is too far, they only hear fragments of the message
                result = ObfuscateMessageReadability(perceivedMessage);
                wrappedMessage = WrapWhisperMessage(source, "chat-manager-entity-whisper-wrap-message", nameIdentity, result, language, colorOverride);
            }
            else
            {
                if (language.SpeechOverride.RequireLOS) // Floof - If there is no LOS, listener sees nothing.
                    continue;

                // Scenario 3: If listener is too far and has no line of sight, they can't identify the whisperer's identity
                result = ObfuscateMessageReadability(perceivedMessage);
                wrappedMessage = WrapWhisperMessage(source, "chat-manager-entity-whisper-unknown-wrap-message", string.Empty, result, language, colorOverride);
            }

            _chatManager.ChatMessageToOne(ChatChannel.Whisper, result, wrappedMessage, source, false, session.Channel);
        }

        var replayWrap = WrapWhisperMessage(source, "chat-manager-entity-whisper-wrap-message", name, message, language, colorOverride);
        _replay.RecordServerMessage(new ChatMessage(ChatChannel.Whisper, message, replayWrap, GetNetEntity(source), null, MessageRangeHideChatForReplay(range)));
        // Einstein Engines - Languages end

        var ev = new EntitySpokeEvent(source, message, channel, true, language); // Einstein Engines - Languages
        RaiseLocalEvent(source, ev, true);
        if (!hideLog)
            if (originalMessage == message)
            {
                if (name != Name(source))
                    _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Whisper from {source} as {name}: {originalMessage}.");
                else
                    _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Whisper from {source}: {originalMessage}.");
            }
            else
            {
                if (name != Name(source))
                    _adminLogger.Add(LogType.Chat, LogImpact.Low,
                    $"Whisper from {source} as {name}, original: {originalMessage}, transformed: {message}.");
                else
                    _adminLogger.Add(LogType.Chat, LogImpact.Low,
                    $"Whisper from {source}, original: {originalMessage}, transformed: {message}.");
            }
    }

    protected override void SendEntityEmote(
        EntityUid source,
        string action,
        ChatTransmitRange range,
        string? nameOverride,
        LanguagePrototype language,
        bool hideLog = false,
        bool checkEmote = true,
        bool ignoreActionBlocker = false,
        NetUserId? author = null,
        bool forced = false // goobstation
        )
    {
        if (!_actionBlocker.CanEmote(source) && !ignoreActionBlocker)
            return;

        // get the entity's apparent name (if no override provided).
        var ent = Identity.Entity(source, EntityManager);
        string name = FormattedMessage.EscapeText(nameOverride ?? Name(ent));
        var message = FormattedMessage.EscapeText(action);

        // Emotes use Identity.Name, since it doesn't actually involve your voice at all.
        var wrappedMessage = Loc.GetString("chat-manager-entity-me-wrap-message",
            ("entityName", name),
            ("entity", ent),
            ("message", FormattedMessage.RemoveMarkupPermissive(message))); // Goob - Fix (malformed markup throws)

        if (checkEmote && !TryEmoteChatInput(source, action))
            return;

        SendInVoiceRange(
            ChatChannel.Emotes,
            name,
            action,
            wrappedMessage,
            obfuscated: "",
            obfuscatedWrappedMessage: "",
            source,
            range,
            author,
            checkLOS: EmoteRespectsLOS // Floofstation - Some things don't go through walls, but they can go through windows.
            ); // Einstein Engines - Language

        if (!hideLog)
            if (name != Name(source))
                _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Emote from {source} as {name}: {action}");
            else
                _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Emote from {source}: {action}");
    }

    // ReSharper disable once InconsistentNaming
    private void SendLOOC(EntityUid source, ICommonSession player, string message, bool hideChat)
    {
        var name = FormattedMessage.EscapeText(Identity.Name(source, EntityManager));
        name = ChatNameLinks ? $"[textlink=\"{FormattedMessage.EscapeStringParameter(name)}\" entity=\"{GetNetEntity(source)}\" color=\"{ChatChannel.LOOC.TextColor().ToHex()}\"]": FormattedMessage.EscapeText(name);
        if (_adminManager.IsAdmin(player))
        {
            if (!_adminLoocEnabled) return;
        }
        else if (!_loocEnabled) return;

        // If crit player LOOC is disabled, don't send the message at all.
        if (!_critLoocEnabled && _mobStateSystem.IsCritical(source))
            return;

        var wrappedMessage = Loc.GetString("chat-manager-entity-looc-wrap-message",
            ("entityName", name),
            ("message", FormattedMessage.EscapeText(message)));

        SendInVoiceRange(
            ChatChannel.LOOC,
            name,
            message,
            wrappedMessage,
            obfuscated: string.Empty,
            obfuscatedWrappedMessage: string.Empty, // will be skipped anyway
            source,
            hideChat ? ChatTransmitRange.HideChat : ChatTransmitRange.Normal,
            player.UserId,
            languageOverride: LanguageSystem.Universal, // Einstein Engines - Language
            checkLOS: LocalOOCRespectsLOS // Floofstation - Check Line-Of-Sight.
            );

        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"LOOC from {source}: {message}");
    }

    private void SendDeadChat(EntityUid source, ICommonSession player, string message, bool hideChat)
    {
        if (!_adminManager.IsAdmin(player) && !_deadChatEnabled)
            return;

        var clients = GetDeadChatClients();
        string wrappedMessage;

        var speech = GetSpeechVerb(source, message); // Goobstation - Dead chat verbs

        if (_adminManager.IsAdmin(player))
        {
            var userName = ChatNameLinks ? $"[textlink=\"{FormattedMessage.EscapeStringParameter(player.Channel.UserName)}\" entity=\"{GetNetEntity(source)}\" color=\"{ChatChannel.Dead.TextColor().ToHex()}\"]" : FormattedMessage.EscapeText(player.Channel.UserName);
            wrappedMessage = Loc.GetString("chat-manager-send-admin-dead-chat-wrap-message",
                ("verb", Loc.GetString(_random.Pick(speech.SpeechVerbStrings))), // Goobstation - Dead chat verbs
                ("adminChannelName", Loc.GetString("chat-manager-admin-channel-name")),
                ("userName", (userName)),
                ("message", FormattedMessage.EscapeText(message)));
            _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Admin dead chat from {source}: {message}");
        }
        else
        {
            var playerName = ChatNameLinks ? $"[textlink=\"{FormattedMessage.EscapeStringParameter(Name(source))}\" entity=\"{GetNetEntity(source)}\" color=\"{ChatChannel.Dead.TextColor().ToHex()}\"]" : FormattedMessage.EscapeText(Name(source));
            wrappedMessage = Loc.GetString("chat-manager-send-dead-chat-wrap-message",
                ("verb", Loc.GetString(_random.Pick(speech.SpeechVerbStrings))), // Goobstation - Dead chat verbs
                ("deadChannelName", Loc.GetString("chat-manager-dead-channel-name")),
                ("playerName", (playerName)),
                ("message", FormattedMessage.EscapeText(message)));
            _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Dead chat from {source}: {message}");
        }

        _chatManager.ChatMessageToMany(ChatChannel.Dead, message, wrappedMessage, source, hideChat, true, clients.ToList(), author: player.UserId);
    }
}
