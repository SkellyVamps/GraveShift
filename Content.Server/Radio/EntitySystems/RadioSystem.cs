// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;  // goob - intermap transmitters
using Content.Goobstation.Shared.Communications; // goob - intermap transmitters
using Content.Goobstation.Shared.Loudspeaker.Events; // goob - loudspeakers
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers; // GraveShift
using Content.Server.Chat.Managers; // GraveShift
using Content.Server.Chat.Systems;
using Content.Server._EinsteinEngines.Language;
using Content.Server.Power.Components;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Radio.EntitySystems;
using Content.Shared.Speech;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Replays;
using Robust.Shared.Utility;
using Content.Shared.Access.Systems; // Goobstation
using Content.Shared.Chat.RadioIconsEvents; // Goobstation
using Content.Shared.Whitelist; // Goobstation
using Content.Shared.StatusIcon; // Goobstation
using Content.Goobstation.Shared.Radio; // Goobstation
using Content.Shared.Ghost.Components; // Nuclear-14

namespace Content.Server.Radio.EntitySystems;

/// <inheritdoc/>
public sealed partial class RadioSystem : SharedRadioSystem
{
    [Dependency] private INetManager _netMan = default!;
    [Dependency] private IReplayRecordingManager _replay = default!;
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private EntityQuery<TelecomExemptComponent> _exemptQuery = default!;
    [Dependency] private RadioJobIconSystem _radioIconSystem = default!; // Goobstation - radio icons
    [Dependency] private LanguageSystem _language = default!; // Einstein Engines - Language
    [Dependency] private EntityWhitelistSystem _whitelist = default!; // Goobstation - Whitelisted radio channels
    [Dependency] private IAdminManager _admin = default!; // GraveShift
    [Dependency] private IChatManager _chatManager = default!; // GraveShift

    // set used to prevent radio feedback loops.
    private readonly HashSet<string> _messages = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<IntrinsicRadioReceiverComponent, RadioReceiveEvent>(OnIntrinsicReceive);
        SubscribeLocalEvent<IntrinsicRadioTransmitterComponent, EntitySpokeEvent>(OnIntrinsicSpeak);
        SubscribeLocalEvent<IntrinsicRadioReceiverComponent, RadioReceiveAttemptEvent>(OnIntrinsicReceiveAttempt); // Goobstation
    }

    private void OnIntrinsicSpeak(EntityUid uid, IntrinsicRadioTransmitterComponent component, EntitySpokeEvent args)
    {
        if (args.Channel != null
            && component.Channels.Contains(args.Channel.ID)
            && _whitelist.IsWhitelistPassOrNull(args.Channel.SendWhitelist, uid)) // Goobstation - Whitelisted radio channels
        {
            SendRadioMessage(uid, args.Message, args.Channel, uid, args.Language); // Einstein Engines - Language
            args.Channel = null; // prevent duplicate messages from other listeners.
        }
    }

    //Nuclear-14
    /// <summary>
    /// Gets the message frequency, if there is no such frequency, returns the standard channel frequency.
    /// </summary>
    public int GetFrequency(EntityUid source, RadioChannelPrototype channel)
    {
        // GraveShift - an intercom on several channels uses the frequency of each
        if (TryComp<RadioMicrophoneComponent>(source, out var radioMicrophone) &&
            !(TryComp<IntercomComponent>(source, out var intercom) && intercom.AllChannels))
            return radioMicrophone.Frequency;

        return GetChannelFrequency(channel);
    }

    /// <summary>
    /// Official now stores channel frequencies as a DeviceFrequency, whose id is already in tenths (145.9 -> 1459),
    /// which is what Nuclear-14's tunable radios use.
    /// </summary>
    public static int GetChannelFrequency(RadioChannelPrototype channel)
    {
        return channel.Frequency.FrequencyId;
    }

    private void OnIntrinsicReceive(EntityUid uid, IntrinsicRadioReceiverComponent component, ref RadioReceiveEvent args)
    {
        if (TryComp(uid, out ActorComponent? actor))
        {
            // Einstein Engines - Languages begin
            var msg = args.OriginalChatMsg;

            if (!_language.CanUnderstand(uid, args.Language.ID))
                msg = args.LanguageObfuscatedChatMsg;

            msg = ForListener(msg, uid, actor.PlayerSession, args.MessageSource); // GraveShift
            _netMan.ServerSendMessage(new MsgChatMessage { Message = msg }, actor.PlayerSession.Channel);
            // Einstein Engines - Languages end
        }
    }

    /// <summary>
    /// GraveShift - what one listener is sent. No radio message tells players which entity spoke: leaving it out for
    /// disguised speakers alone would mark them. Speakers still get their own, so that their chat knows the message as
    /// theirs, and active admins get everyone's, with a name that leads to the speaker.
    /// </summary>
    public ChatMessage ForListener(ChatMessage message, EntityUid receiver, ICommonSession listener, EntityUid messageSource)
    {
        if (_admin.IsAdmin(listener))
            return WithSender(message, messageSource, true);

        return receiver == messageSource ? WithSender(message, messageSource, false) : message;
    }

    /// <summary>
    /// GraveShift - a copy that names the entity of the speaker, and optionally links the name to it.
    /// </summary>
    private ChatMessage WithSender(ChatMessage message, EntityUid messageSource, bool link)
    {
        var sender = GetNetEntity(messageSource);
        var wrapped = message.WrappedMessage;
        if (link)
        {
            // The name comes before anything the speaker has typed, so the first one is the link.
            var nobody = NameLinkTarget(NetEntity.Invalid);
            var start = wrapped.IndexOf(nobody, StringComparison.Ordinal);
            if (start >= 0)
                wrapped = wrapped.Remove(start, nobody.Length).Insert(start, NameLinkTarget(sender));
        }

        return new ChatMessage(message.Channel, message.Message, wrapped, sender, message.SenderKey);
    }

    private static string NameLinkTarget(NetEntity entity)
    {
        return $"entity=\"{entity}\" color=";
    }

    // Goobstation - Whitelisted radio channels
    private void OnIntrinsicReceiveAttempt(EntityUid uid, IntrinsicRadioReceiverComponent component, ref RadioReceiveAttemptEvent args)
    {
        args.Cancelled = _whitelist.IsWhitelistFail(args.Channel.ReceiveWhitelist, uid);
    }

    /// <summary>
    /// Send radio message to all active radio listeners
    /// </summary>
    public void SendRadioMessage(
        EntityUid messageSource,
        string message,
        ProtoId<RadioChannelPrototype> channel,
        EntityUid radioSource,
        int? frequency = null, // Nuclear-14
        LanguagePrototype? language = null,
        bool escapeMarkup = true)
    {
        SendRadioMessage(messageSource, message, ProtoMan.Index(channel), radioSource, escapeMarkup: escapeMarkup, frequency: frequency, language: language); // Einstein Engines - Language | Nuclear-14 - Frequency
    }

    /// <inheritdoc/>
    public override void SendRadioMessage(EntityUid messageSource, string message, RadioChannelPrototype channel, EntityUid radioSource, bool escapeMarkup = true)
    {
        // Goob - official's shared radio code (e.g. SharedRadioDeviceSystem.OnListen) calls this overload.
        // Route it to the language/frequency aware one below.
        // Nuclear-14: a radio microphone (handheld radio, intercom) transmits on its own frequency.
        int? frequency = HasComp<RadioMicrophoneComponent>(radioSource) ? GetFrequency(radioSource, channel) : null; // GraveShift
        SendRadioMessage(messageSource, message, channel, radioSource, language: null, frequency: frequency, escapeMarkup: escapeMarkup);
    }

    /// <summary>
    /// Send radio message to all active radio listeners
    /// </summary>
    /// <param name="messageSource">Entity that spoke the message</param>
    /// <param name="radioSource">Entity that picked up the message and will send it, e.g. headset</param>
    public void SendRadioMessage(
        EntityUid messageSource,
        string message,
        RadioChannelPrototype channel,
        EntityUid radioSource,
        LanguagePrototype? language = null,
        int? frequency = null, // Nuclear-14
        bool escapeMarkup = true)
    {
        // Einstein Engines - Language begin
        if (language == null)
            language = _language.GetLanguage(messageSource);

        if (!language.SpeechOverride.AllowRadio && !LanguageRadioOverride(messageSource, ref language)) // Goob
            return;
        // Einstein Engines - Language end

        // TODO if radios ever garble / modify messages, feedback-prevention needs to be handled better than this.
        if (!_messages.Add(message))
            return;

        var evt = new TransformSpeakerNameEvent(messageSource, MetaData(messageSource).EntityName);
        RaiseLocalEvent(messageSource, evt);

        // Goob - Job icons
        // GraveShift - without an ID card a disguised speaker would have no icon at all, which gives them away
        if (_radioIconSystem.TryGetJobIcon(messageSource, out var jobIcon, out var jobName) || evt.Disguised)
        {
            jobIcon ??= "JobIconNoId"; // GraveShift
            var iconEvent = new TransformSpeakerJobIconEvent(messageSource, jobIcon.Value, jobName);
            RaiseLocalEvent(messageSource, iconEvent);

            jobIcon = iconEvent.JobIcon;
            jobName = iconEvent.JobName;
        }

        var key = _chatManager.CreateMessageKey(messageSource); // GraveShift - in place of the entity, see ForListener
        var name = evt.VoiceName;
        name = _chat.ChatNameLinks ? $"[textlink=\"{FormattedMessage.EscapeStringParameter(name)}\" {NameLinkTarget(NetEntity.Invalid)}\"{channel.Color.ToHex()}\"]" : FormattedMessage.EscapeText(name); // GraveShift - no entity

        // GraveShift - only a disguised voice brings its own verb. Otherwise WrapRadioMessage uses the speaker's, as before.
        var speech = evt.Disguised ? _chat.GetSpeechVerb(messageSource, message, evt) : null;

        var content = escapeMarkup
            ? FormattedMessage.EscapeText(message)
            : message;

        // var wrappedMessage = Loc.GetString(speech.Bold ? "chat-radio-message-wrap-bold" : "chat-radio-message-wrap",
        //     ("color", channel.Color),
        //     ("fontType", speech.FontId),
        //     ("fontSize", speech.FontSize),
        //     ("verb", Loc.GetString(_random.Pick(speech.SpeechVerbStrings))),
        //     ("channel", $"\\[{channel.LocalizedName}\\]"),
        //     ("name", name),
        //     ("message", content));
        var wrappedMessage = WrapRadioMessage(messageSource, channel, name, content, language, jobIcon, jobName, frequency, speech); // Einstein Engines - Language | Nuclear-14 - Frequency | GraveShift - speech

        // most radios are relayed to chat, so lets parse the chat message beforehand
        // var chat = new ChatMessage(
        //     ChatChannel.Radio,
        //     message,
        //     wrappedMessage,
        //     NetEntity.Invalid,
        //     null);
        // var chatMsg = new MsgChatMessage { Message = chat };
        // var ev = new RadioReceiveEvent(message, messageSource, channel, radioSource, chatMsg);
        // Goobstation - Chat Pings
        // Added GetNetEntity(messageSource), to source
        var msg = new ChatMessage(ChatChannel.Radio, content, wrappedMessage, NetEntity.Invalid, key); // GraveShift - no entity

        // Einstein Engines - Language begin
        var obfuscated = _language.ObfuscateSpeech(content, language);
        // Goobstation - Chat Pings
        // Added GetNetEntity(messageSource), to source
        var obfuscatedWrapped = WrapRadioMessage(messageSource, channel, name, obfuscated, language, jobIcon, jobName, frequency, speech); // Nuclear-14 - Frequency | GraveShift - speech
        var notUdsMsg = new ChatMessage(ChatChannel.Radio, obfuscated, obfuscatedWrapped, NetEntity.Invalid, key); // GraveShift - no entity
        var ev = new RadioReceiveEvent(messageSource, channel, msg, notUdsMsg, language, radioSource);
        // Einstein Engines - Language end

        var sendAttemptEv = new RadioSendAttemptEvent(channel, radioSource);
        RaiseLocalEvent(ref sendAttemptEv);
        RaiseLocalEvent(radioSource, ref sendAttemptEv);
        var canSend = !sendAttemptEv.Cancelled;

        var sourceMapId = Transform(radioSource).MapID;
        var hasActiveServer = HasActiveServer(sourceMapId, channel.ID);
        var sourceServerExempt = _exemptQuery.HasComp(radioSource);

        var radioQuery = EntityQueryEnumerator<ActiveRadioComponent, TransformComponent>();

        if (frequency == null) // Nuclear-14
            frequency = GetFrequency(messageSource, channel);

        while (canSend && radioQuery.MoveNext(out var receiver, out var radio, out var transform))
        {
            if (!radio.ReceiveAllChannels)
            {
                if (!radio.Channels.Contains(channel.ID) || (TryComp<IntercomComponent>(receiver, out var intercom) &&
                                                             !intercom.SupportedChannels.Contains(channel.ID)))
                    continue;
            }
            if (!HasComp<GhostComponent>(receiver) && GetFrequency(receiver, channel) != frequency) // Nuclear-14
                continue;

            if (!channel.LongRange && transform.MapID != sourceMapId && !radio.GlobalReceive
                && !(HasActiveTransmitter(transform.MapID) && HasActiveTransmitter(sourceMapId))) // goob - intermap transmitters
                continue;

            // don't need telecom server for long range channels or handheld radios and intercoms
            var needServer = !channel.LongRange && !sourceServerExempt;
            if (needServer && !hasActiveServer)
                continue;

            // check if message can be sent to specific receiver
            var attemptEv = new RadioReceiveAttemptEvent(channel, radioSource, receiver);
            RaiseLocalEvent(ref attemptEv);
            RaiseLocalEvent(receiver, ref attemptEv);
            if (attemptEv.Cancelled)
                continue;

            // send the message
            RaiseLocalEvent(receiver, ref ev);
        }

        if (name != Name(messageSource))
            _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Radio message from {ToPrettyString(messageSource):user} as {name} on {channel.LocalizedName}: {message}");
        else
            _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Radio message from {ToPrettyString(messageSource):user} on {channel.LocalizedName}: {message}");

        _replay.RecordServerMessage(WithSender(msg, messageSource, true)); // Einstein Engines - Language | GraveShift - replays name the speaker
        _messages.Remove(message);
    }

    // Einstein Engines - Language begin
    private string WrapRadioMessage(
        EntityUid source,
        RadioChannelPrototype channel,
        string name,
        string message,
        LanguagePrototype language,
        ProtoId<JobIconPrototype>? jobIcon, // Goob edit
        string? jobName = null, // Gaby Radio icons
        int? frequency = null, // Nuclear-14
        SpeechVerbPrototype? speech = null) // GraveShift
    {
        // TODO: code duplication with ChatSystem.WrapMessage
        speech ??= _chat.GetSpeechVerb(source, message); // GraveShift
        var languageColor = channel.Color;

        // Goobstation - Bolded Language Overrides begin
        var wrapId = speech.Bold ? "chat-radio-message-wrap-bold" : "chat-radio-message-wrap";
        if (speech.Bold && language.SpeechOverride.BoldFontId != null)
            wrapId = "chat-radio-message-wrap-bolded-language";
        // Goobstation end

        if (language.SpeechOverride.Color is { } colorOverride)
            languageColor = Color.InterpolateBetween(Color.White, colorOverride, colorOverride.A); // Changed first param to Color.White so it shows color correctly.

        var languageDisplay = language.IsVisibleLanguage
            ? Loc.GetString("chat-manager-language-prefix", ("language", language.ChatName))
            : "";

        // goob start - loudspeakers

        int? loudSpeakFont = null;

        var getLoudspeakerEv = new GetLoudspeakerEvent();
        RaiseLocalEvent(source, ref getLoudspeakerEv);

        if (getLoudspeakerEv.Loudspeakers != null)
            foreach (var loudspeaker in getLoudspeakerEv.Loudspeakers)
            {
                var loudSpeakerEv = new GetLoudspeakerDataEvent();
                RaiseLocalEvent(loudspeaker, ref loudSpeakerEv);

                if (loudSpeakerEv.IsActive && loudSpeakerEv.AffectRadio)
                {
                    loudSpeakFont = loudSpeakerEv.FontSize;
                    break;
                }
            }

        var nameString = jobIcon is null // (unrelated to loudspeakers but still goob)
            ? name
            : Loc.GetString("chat-radio-message-name-with-icon", ("jobIcon", jobIcon), ("jobName", jobName ?? ""), ("name", name));
        // goob end

        // Nuclear-14 start
        string channelText;
        if (channel.ShowFrequency && frequency.HasValue)
            channelText = $"\\[{frequency}\\]";
        else
            channelText = $"\\[{channel.LocalizedName}\\]";
        // Nuclear-14 end

        return Loc.GetString(wrapId,
            ("color", channel.Color),
            ("channelId", channel.ID), // Goob
            ("languageOverride", language.SpeechOverride.Color is null ? "none" : languageColor.ToHex()), // Goob
            ("languageColor", languageColor),
            ("fontType", language.SpeechOverride.FontId ?? speech.FontId),
            ("fontSize", loudSpeakFont ?? language.SpeechOverride.FontSize ?? speech.FontSize), // goob edit - "loudSpeakFont"
            ("boldFontType", language.SpeechOverride.BoldFontId ?? language.SpeechOverride.FontId ?? speech.FontId), // Goob Edit - Custom Bold Fonts
            ("verb", Loc.GetString(_random.Pick(speech.SpeechVerbStrings))),
            ("channel", $"\\[{channel.LocalizedName}\\]"),
            ("name", nameString), // goob
            ("message", message),
            ("language", languageDisplay));
    }
    // Einstein Engines - Language end

    // Goobstation - Voice chat
    // GraveShift - returns false if this radio cannot send at all, such as near a jammer
    // GraveShift - everywhere: for admin ghosts, no telecommunications needed, on any map, and nothing stops the sender.
    // What the receivers go through stays
    public bool GetVoiceReceivers(EntityUid radioSource, RadioChannelPrototype channel, List<EntityUid> receivers, bool everywhere = false)
    {
        var sendAttemptEv = new RadioSendAttemptEvent(channel, radioSource);
        if (!everywhere) // GraveShift
        {
            RaiseLocalEvent(ref sendAttemptEv);
            RaiseLocalEvent(radioSource, ref sendAttemptEv);
        }

        if (sendAttemptEv.Cancelled)
            return false; // GraveShift

        var sourceMapId = Transform(radioSource).MapID;
        var hasActiveServer = HasActiveServer(sourceMapId, channel.ID);
        var sourceServerExempt = everywhere || _exemptQuery.HasComp(radioSource); // GraveShift - everywhere
        var frequency = GetFrequency(radioSource, channel); // GraveShift

        var radioQuery = EntityQueryEnumerator<ActiveRadioComponent, TransformComponent>();
        while (radioQuery.MoveNext(out var receiver, out var radio, out var transform))
        {
            if (!radio.ReceiveAllChannels)
            {
                if (!radio.Channels.Contains(channel.ID) || (TryComp<IntercomComponent>(receiver, out var intercom) &&
                                                             !intercom.SupportedChannels.Contains(channel.ID)))
                    continue;
            }

            // GraveShift - voice goes by the frequency, as typed messages do
            if (!HasComp<GhostComponent>(receiver) && GetFrequency(receiver, channel) != frequency)
                continue;

            if (!everywhere && !channel.LongRange && transform.MapID != sourceMapId && !radio.GlobalReceive // GraveShift - everywhere
                && !(HasActiveTransmitter(transform.MapID) && HasActiveTransmitter(sourceMapId)))
                continue;

            if (!channel.LongRange && !sourceServerExempt && !hasActiveServer)
                continue;

            var attemptEv = new RadioReceiveAttemptEvent(channel, radioSource, receiver);
            RaiseLocalEvent(ref attemptEv);
            RaiseLocalEvent(receiver, ref attemptEv);
            if (attemptEv.Cancelled)
                continue;

            receivers.Add(receiver);
        }

        return true; // GraveShift
    }

    /// <summary>
    /// GraveShift - whether voice from this radio gets anywhere on the channel: it needs a working telecommunications
    /// server on its map, unless the channel or the radio does without one.
    /// </summary>
    public bool HasVoiceServer(EntityUid radioSource, RadioChannelPrototype channel)
    {
        return channel.LongRange ||
               _exemptQuery.HasComp(radioSource) ||
               HasActiveServer(Transform(radioSource).MapID, channel.ID);
    }

    /// <inheritdoc cref="TelecomServerComponent"/>
    private bool HasActiveServer(MapId mapId, string channelId)
    {
        var servers = EntityQuery<TelecomServerComponent, EncryptionKeyHolderComponent, ApcPowerReceiverComponent, TransformComponent>();
        foreach (var (_, keys, power, transform) in servers)
        {
            if (transform.MapID == mapId &&
                power.Powered &&
                keys.Channels.Contains(channelId))
            {
                return true;
            }
        }
        return false;
    }

    /// <inheritdoc cref="TelecomServerComponent"/>
    private bool HasActiveTransmitter(MapId mapId)
    {
        return EntityQuery<TelecomTransmitterComponent, ApcPowerReceiverComponent, TransformComponent>()
            .Any(server => server.Item3.MapID == mapId && server.Item2.Powered);
    }
    // goob end
}
