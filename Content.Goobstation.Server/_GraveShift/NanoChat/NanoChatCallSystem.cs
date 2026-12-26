// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common._GraveShift.NanoChat;
using Content.Goobstation.Shared._GraveShift.NanoChat;
using Content.Server._DV.CartridgeLoader.Cartridges;
using Content.Server.Administration.Logs;
using Content.Server.PDA.Ringer;
using Content.Server.Power.Components;
using Content.Shared._DV.CartridgeLoader.Cartridges;
using Content.Shared._DV.NanoChat;
using Content.Shared.ActionBlocker;
using Content.Shared.Alert;
using Content.Shared.CartridgeLoader;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.PDA;
using Content.Shared.Popups;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server._GraveShift.NanoChat;

/// <summary>
/// Calls between two PDAs: ringing, answering, and everything that ends a call. The voice chat asks here who is
/// talking to whom; typed speech is passed on in the other half of this class.
/// See Docs/Designs/nanochat-calls.md.
/// </summary>
public sealed partial class NanoChatCallSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private CartridgeLoaderSystem _loader = default!;
    [Dependency] private NanoChatCartridgeSystem _program = default!;
    [Dependency] private NanoChatDirectorySystem _directory = default!;
    [Dependency] private RingerSystem _ringer = default!;
    [Dependency] private SharedNanoChatSystem _nanoChat = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public static readonly ProtoId<AlertPrototype> IncomingAlert = "NanoChatCallIncoming";
    public static readonly ProtoId<AlertPrototype> OutgoingAlert = "NanoChatCallOutgoing";
    public static readonly ProtoId<AlertPrototype> ActiveAlert = "NanoChatCallActive";
    private static readonly ProtoId<AlertCategoryPrototype> CallAlerts = "NanoChatCall";

    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(0.25);
    private static readonly TimeSpan RingInterval = TimeSpan.FromSeconds(3);

    /// <summary>
    /// How far a person can be from the PDA they are calling with, in tiles.
    /// </summary>
    private const float PdaReach = 2f;

    private readonly List<Call> _calls = new();
    private readonly Dictionary<EntityUid, Call> _byPerson = new();
    private readonly Dictionary<(EntityUid Caller, EntityUid Callee), TimeSpan> _lastRing = new();
    private bool _enabled;
    private TimeSpan _ringTime;
    private TimeSpan _ringCooldown;
    private TimeSpan _nextCheck;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, NanoChatCallCVars.Enabled, value => _enabled = value, true);
        Subs.CVar(_cfg, NanoChatCallCVars.RingTime, value => _ringTime = TimeSpan.FromSeconds(value), true);
        Subs.CVar(_cfg, NanoChatCallCVars.RingCooldown, value => _ringCooldown = TimeSpan.FromSeconds(value), true);

        SubscribeLocalEvent<NanoChatCallButtonEvent>(OnButton);
        SubscribeLocalEvent<NanoChatAnswerAlertEvent>(OnAnswerAlert);
        SubscribeLocalEvent<NanoChatHangUpAlertEvent>(OnHangUpAlert);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        InitializeText();
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _calls.Clear();
        _byPerson.Clear();
        _lastRing.Clear();
        _nextCheck = TimeSpan.Zero;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (_calls.Count == 0 || now < _nextCheck)
            return;

        _nextCheck = now + CheckInterval;
        foreach (var call in _calls.ToArray())
        {
            // An earlier call in this list may have ended it.
            if (!_calls.Contains(call) || EndIfBroken(call) || call.Active)
                continue;

            if (now >= call.RingUntil)
            {
                End(call, "nanochat-call-end-no-answer", "nanochat-call-end-missed", "not answered");
                continue;
            }

            if (now >= call.NextRing)
                Ring(call, now);
        }
    }

    #region For other systems

    /// <summary>
    /// The person somebody is talking to in a call. Not while it is still ringing.
    /// </summary>
    public bool TryGetPartner(EntityUid person, out EntityUid partner)
    {
        partner = default;
        if (!_byPerson.TryGetValue(person, out var call) || !call.Active)
            return false;

        partner = call.Other(person).Person;
        return !TerminatingOrDeleted(partner);
    }

    /// <summary>
    /// What a PDA shows about the call it is in.
    /// </summary>
    public NanoChatCallPhase GetPhase(EntityUid pda, out string? otherName, out string? otherJob)
    {
        otherName = null;
        otherJob = null;
        foreach (var call in _calls)
        {
            if (call.Caller.Pda != pda && call.Callee.Pda != pda)
                continue;

            var outgoing = call.Caller.Pda == pda;
            var other = outgoing ? call.Callee : call.Caller;
            otherName = other.Name;
            otherJob = other.Job;
            if (call.Active)
                return NanoChatCallPhase.Active;

            return outgoing ? NanoChatCallPhase.Outgoing : NanoChatCallPhase.Incoming;
        }

        return NanoChatCallPhase.None;
    }

    /// <summary>
    /// Why no call can be made from a PDA at the moment.
    /// </summary>
    public NanoChatCallBlock GetBlock(EntityUid pda)
    {
        if (!_enabled)
            return NanoChatCallBlock.SwitchedOff;

        if (CompOrNull<PdaComponent>(pda)?.ContainedId is not { } card ||
            CompOrNull<NanoChatCardComponent>(card)?.Number == null)
        {
            return NanoChatCallBlock.NoCard;
        }

        var map = Transform(pda).MapID;
        if (map == MapId.Nullspace ||
            _loader.TryGetProgram<NanoChatCartridgeComponent>(pda) is not { } program)
        {
            return NanoChatCallBlock.NoSignal;
        }

        if (!HasServer(map, program.Comp.RadioChannel))
            return NanoChatCallBlock.NoServer;

        return CanSend(pda, program) ? NanoChatCallBlock.None : NanoChatCallBlock.NoSignal;
    }

    #endregion

    #region Buttons

    private void OnButton(ref NanoChatCallButtonEvent args)
    {
        switch (args.Button)
        {
            case NanoChatUiMessageType.Call when args.Number is { } number:
                StartCall(args.Actor, args.Loader, number, args.Name, args.Job);
                break;
            case NanoChatUiMessageType.AcceptCall:
                Accept(args.Actor);
                break;
            case NanoChatUiMessageType.HangUp:
                HangUp(args.Actor);
                break;
        }
    }

    private void OnAnswerAlert(NanoChatAnswerAlertEvent args)
    {
        args.Handled = Accept(args.User);
    }

    private void OnHangUpAlert(NanoChatHangUpAlertEvent args)
    {
        args.Handled = HangUp(args.User);
    }

    /// <summary>
    /// Rings the PDA that answers to a number.
    /// </summary>
    /// <param name="name">Name in the list or chat the call was made from. It decides if two people have this number.</param>
    /// <param name="job">Job title there.</param>
    public bool StartCall(EntityUid user, EntityUid pda, uint number, string? name = null, string? job = null)
    {
        if (GetRefusal(user, pda, number, name, job, out var caller, out var callee) is { } refusal)
        {
            Notify(user, refusal);
            return false;
        }

        var now = _timing.CurTime;
        var call = new Call(CreateParty(caller!), CreateParty(callee!), now + _ringTime);

        // Without this, dialling numbers at random would tell the names of hidden people.
        if (!callee!.Listed)
        {
            call.Callee.Name = _nanoChat.GetRecipient(caller!.Card, number)?.Name ?? $"#{number:D4}";
            call.Callee.Job = null;
        }

        _calls.Add(call);
        _byPerson[call.Caller.Person] = call;
        _byPerson[call.Callee.Person] = call;
        _lastRing[(call.Caller.Person, call.Callee.Person)] = now;

        _alerts.ShowAlert(call.Caller.Person, OutgoingAlert);
        _alerts.ShowAlert(call.Callee.Person, IncomingAlert);
        Notify(user, "nanochat-call-ringing", call.Callee.Name);
        AnnounceRing(call, now);
        RefreshWindows(call);

        _adminLog.Add(LogType.Action,
            LogImpact.Low,
            $"{ToPrettyString(call.Caller.Person):user} is calling {ToPrettyString(call.Callee.Person):target} over NanoChat");
        return true;
    }

    /// <returns>The text to show if the call cannot be made.</returns>
    private string? GetRefusal(
        EntityUid user,
        EntityUid pda,
        uint number,
        string? name,
        string? job,
        out NanoChatHolder? caller,
        out NanoChatHolder? callee)
    {
        caller = null;
        callee = null;

        if (_byPerson.ContainsKey(user))
            return "nanochat-call-refused-own-call";

        if (GetBlock(pda) is var block && block != NanoChatCallBlock.None)
            return NanoChatCallText.GetBlock(block);

        if (!_blocker.CanConsciouslyPerformAction(user) ||
            !_directory.TryGetHolder(pda, out caller) ||
            caller.Person != user)
        {
            return "nanochat-call-refused-not-carried";
        }

        if (!_directory.TryFind(caller.Map, user, number, name, job, out callee))
            return caller.Number == number ? "nanochat-call-refused-self" : "nanochat-call-refused-unreachable";

        if (!CanReceive(caller.Cartridge, callee.Pda, callee.Cartridge))
            return "nanochat-call-refused-unreachable";

        if (_byPerson.ContainsKey(callee.Person))
            return "nanochat-call-refused-busy";

        if (_lastRing.TryGetValue((user, callee.Person), out var last) && _timing.CurTime < last + _ringCooldown)
            return "nanochat-call-refused-too-soon";

        return null;
    }

    /// <summary>
    /// Answers the call that is ringing for a person.
    /// </summary>
    public bool Accept(EntityUid user)
    {
        if (!_byPerson.TryGetValue(user, out var call) || call.Active || call.Callee.Person != user)
            return false;

        if (!_blocker.CanConsciouslyPerformAction(user) || EndIfBroken(call))
            return false;

        call.Active = true;
        foreach (var party in call.Parties)
        {
            EnsureComp<NanoChatCallerComponent>(party.Person);
            _alerts.ShowAlert(party.Person, ActiveAlert);
            Notify(party.Person, "nanochat-call-started", call.Other(party.Person).Name);
        }

        RefreshWindows(call);
        _adminLog.Add(LogType.Action,
            LogImpact.Low,
            $"{ToPrettyString(call.Callee.Person):user} answered the NanoChat call of {ToPrettyString(call.Caller.Person):target}");
        return true;
    }

    /// <summary>
    /// Ends a person's call, whether it is running, still ringing for the other one, or ringing for them.
    /// </summary>
    public bool HangUp(EntityUid user)
    {
        if (!_byPerson.TryGetValue(user, out var call))
            return false;

        var caller = call.Caller.Person == user;
        if (call.Active)
        {
            const string own = "nanochat-call-end-own";
            const string other = "nanochat-call-end-other";
            End(call, caller ? own : other, caller ? other : own, "hung up", user);
        }
        else if (caller)
        {
            End(call, "nanochat-call-end-own", "nanochat-call-end-missed", "given up by the caller", user);
        }
        else
        {
            End(call, "nanochat-call-end-declined", "nanochat-call-end-own", "declined", user);
        }

        return true;
    }

    #endregion

    #region Ringing

    private void AnnounceRing(Call call, TimeSpan now)
    {
        call.NextRing = now + RingInterval;
        if (IsSilent(call.Callee))
            return;

        // This rings the PDA once and puts a line in the chat of the person who has it.
        _loader.SendNotification(call.Callee.Pda,
            Loc.GetString("nanochat-call-notification-title"),
            call.Caller.Job == null
                ? Loc.GetString("nanochat-call-notification", ("name", call.Caller.Name))
                : Loc.GetString("nanochat-call-notification-job", ("name", call.Caller.Name), ("job", call.Caller.Job)));
    }

    private void Ring(Call call, TimeSpan now)
    {
        call.NextRing = now + RingInterval;
        if (!IsSilent(call.Callee))
            _ringer.RingerPlayRingtone(call.Callee.Pda);
    }

    private bool IsSilent(Party party)
    {
        return _nanoChat.GetNotificationsMuted(party.Card) ||
               CompOrNull<CartridgeLoaderComponent>(party.Pda)?.NotificationsEnabled != true;
    }

    #endregion

    #region Ending

    /// <summary>
    /// Ends a call that can no longer go on.
    /// </summary>
    /// <returns>Whether it did.</returns>
    private bool EndIfBroken(Call call)
    {
        var sameMap = !TerminatingOrDeleted(call.Caller.Pda) &&
                      !TerminatingOrDeleted(call.Callee.Pda) &&
                      Transform(call.Caller.Pda).MapID == Transform(call.Callee.Pda).MapID;

        // Problems both of them share.
        foreach (var party in call.Parties)
        {
            if (TerminatingOrDeleted(party.Pda))
                continue;

            var block = GetBlock(party.Pda);
            if (block == NanoChatCallBlock.SwitchedOff || block == NanoChatCallBlock.NoServer && sameMap)
            {
                var text = NanoChatCallText.GetBlock(block);
                End(call, text, text, block == NanoChatCallBlock.NoServer ? "telecommunications down" : "calls switched off");
                return true;
            }
        }

        var callerFault = GetFault(call.Caller, true);
        // Whether the person called is awake shows only in that nobody answers.
        var calleeFault = GetFault(call.Callee, call.Active);
        if (callerFault == null && calleeFault == null && !sameMap)
        {
            callerFault = calleeFault = "nanochat-call-block-signal";
        }

        if (callerFault == null && calleeFault == null)
            return false;

        // The other side learns only that the line is dead, not what happened.
        End(call,
            callerFault ?? "nanochat-call-end-lost",
            calleeFault ?? (call.Active ? "nanochat-call-end-lost" : "nanochat-call-end-missed"),
            $"broken, caller: {callerFault ?? "fine"}, called: {calleeFault ?? "fine"}");
        return true;
    }

    /// <returns>What is wrong on one side of a call, as the text for that person.</returns>
    private string? GetFault(Party party, bool attentive)
    {
        if (TerminatingOrDeleted(party.Person) || TerminatingOrDeleted(party.Pda))
            return "nanochat-call-end-pda";

        if (CompOrNull<PdaComponent>(party.Pda)?.ContainedId != party.Card)
            return "nanochat-call-block-card";

        if (attentive && !_blocker.CanConsciouslyPerformAction(party.Person))
            return "nanochat-call-end-unconscious";

        var carrier = _directory.GetCarrier(party.Pda);
        if (carrier != party.Person && (carrier != null || !IsNear(party)))
            return "nanochat-call-end-pda";

        return GetBlock(party.Pda) == NanoChatCallBlock.None ? null : "nanochat-call-block-signal";
    }

    private bool IsNear(Party party)
    {
        return _transform.GetMapCoordinates(party.Pda).InRange(_transform.GetMapCoordinates(party.Person), PdaReach);
    }

    private void End(Call call, string callerText, string calleeText, string reason, EntityUid? by = null)
    {
        _calls.Remove(call);
        // The wait starts when the ringing stops, or a caller who never gives up could keep a PDA ringing.
        if (!call.Active)
            _lastRing[(call.Caller.Person, call.Callee.Person)] = _timing.CurTime;

        foreach (var party in call.Parties)
        {
            _byPerson.Remove(party.Person);
            if (TerminatingOrDeleted(party.Person))
                continue;

            RemComp<NanoChatCallerComponent>(party.Person);
            _alerts.ClearAlertCategory(party.Person, CallAlerts);
            Notify(party.Person, party == call.Caller ? callerText : calleeText, call.Other(party.Person).Name);
        }

        RefreshWindows(call);
        var ending = by is { } person ? $"{reason} by {ToPrettyString(person)}" : reason;
        _adminLog.Add(LogType.Action,
            LogImpact.Low,
            $"NanoChat call from {ToPrettyString(call.Caller.Person):user} to {ToPrettyString(call.Callee.Person):target} ended: {ending}");
    }

    #endregion

    private void Notify(EntityUid person, string text, string? other = null)
    {
        _popup.PopupEntity(Loc.GetString(text, ("name", other ?? string.Empty)), person, person);
    }

    private void RefreshWindows(Call call)
    {
        foreach (var party in call.Parties)
        {
            if (!TerminatingOrDeleted(party.Cartridge))
                _program.RefreshOpenUi(party.Cartridge);
        }
    }

    private Party CreateParty(NanoChatHolder holder)
    {
        return new Party(holder.Person, holder.Pda, holder.Cartridge, holder.Card)
        {
            Name = holder.Name ?? Loc.GetString("nanochat-call-unknown"),
            Job = holder.Job,
        };
    }

    /// <summary>
    /// Whether a powered telecommunications server on a map carries a channel. This is the radio's own rule.
    /// </summary>
    private bool HasServer(MapId map, ProtoId<RadioChannelPrototype> channel)
    {
        var query = EntityQueryEnumerator<TelecomServerComponent, EncryptionKeyHolderComponent, ApcPowerReceiverComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var keys, out var power, out var xform))
        {
            if (xform.MapID == map && power.Powered && keys.Channels.Contains(channel))
                return true;
        }

        return false;
    }

    // The next two ask what the radio asks, so that whatever silences a radio silences a call.
    private bool CanSend(EntityUid pda, Entity<NanoChatCartridgeComponent> program)
    {
        var attempt = new RadioSendAttemptEvent(_prototypes.Index(program.Comp.RadioChannel), program);
        RaiseLocalEvent(ref attempt);
        RaiseLocalEvent(pda, ref attempt);
        return !attempt.Cancelled && CanReceive(program, pda, program);
    }

    private bool CanReceive(EntityUid source, EntityUid pda, EntityUid cartridge)
    {
        if (!TryComp<NanoChatCartridgeComponent>(cartridge, out var program))
            return false;

        var attempt = new RadioReceiveAttemptEvent(_prototypes.Index(program.RadioChannel), source, cartridge);
        RaiseLocalEvent(ref attempt);
        RaiseLocalEvent(pda, ref attempt);
        return !attempt.Cancelled;
    }

    private sealed class Party(EntityUid person, EntityUid pda, EntityUid cartridge, EntityUid card)
    {
        public readonly EntityUid Person = person;
        public readonly EntityUid Pda = pda;
        public readonly EntityUid Cartridge = cartridge;
        public readonly EntityUid Card = card;
        public string Name = string.Empty;
        public string? Job;
    }

    private sealed class Call(Party caller, Party callee, TimeSpan ringUntil)
    {
        public readonly Party Caller = caller;
        public readonly Party Callee = callee;
        public readonly Party[] Parties = [caller, callee];
        public readonly TimeSpan RingUntil = ringUntil;
        public TimeSpan NextRing;
        public bool Active;

        public Party Other(EntityUid person)
        {
            return Caller.Person == person ? Callee : Caller;
        }
    }
}
