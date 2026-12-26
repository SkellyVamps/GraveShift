// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Server.Blob;
using Content.Goobstation.Server.IntrinsicVoiceModulator;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.IntrinsicVoiceModulator.Components;
using Content.Goobstation.Shared.VoiceChat;
using Content.Server.Administration.Logs;
using Content.Shared._Shitcode.Heretic.Systems;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Actions;
using Content.Shared.CCVar;
using Content.Shared.ChangeNameInContainer;
using Content.Shared.Chat;
using Content.Shared.Chat.RadioIconsEvents;
using Content.Shared.Database;
using Content.Shared.Ghost.Components;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.IdentityManagement.Components;
using Content.Shared.Implants;
using Content.Shared.Implants.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Roles.Jobs;
using Content.Shared.Speech;
using Content.Shared.Speech.EntitySystems;
using Content.Shared.StatusIcon;
using Content.Shared.VoiceMask;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server._GraveShift.VoiceChat;

/// <summary>
/// The voice disguiser: who has one, the player's setting, and the name, style and voice that others get instead of the
/// real ones. The client only asks; everything is decided here.
/// </summary>
/// <remarks>
/// <see cref="Refresh"/> looks at what the body carries. It runs whenever the name or the voice is needed, so the two can
/// never disagree about whether the disguise is on.
/// </remarks>
public sealed partial class VoiceDisguiseSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IdentitySystem _identity = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NamingSystem _naming = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private SharedJobSystem _job = default!;
    [Dependency] private VoiceChatSystem _voice = default!;

    /// <summary>
    /// Species whose names the made-up names look like, whatever the species of the player.
    /// </summary>
    private const string NameSpecies = "Human";

    private const int NameAttempts = 20;
    private const int MaxChangesPerSecond = 5;

    private static readonly TimeSpan ChangeWindow = TimeSpan.FromSeconds(1);
    private static readonly ProtoId<JobIconPrototype> NoIdIcon = "JobIconNoId";

    /// <summary>
    /// A test ends by itself after this long.
    /// </summary>
    public static readonly TimeSpan TestDuration = TimeSpan.FromSeconds(30);

    private readonly Dictionary<NetUserId, (TimeSpan Start, int Count)> _changes = new();
    private readonly Dictionary<EntityUid, (ICommonSession Session, TimeSpan End)> _tests = new();
    private readonly List<EntityUid> _endedTests = new();
    private int _maxNameLength;

    public override void Initialize()
    {
        base.Initialize();

        // The disguiser has the last word on the name, so it runs after everything else that changes it.
        SubscribeLocalEvent<VoiceDisguiseComponent, TransformSpeakerNameEvent>(OnTransformName, after:
        [
            typeof(InventorySystem),
            typeof(SharedSubdermalImplantSystem),
            typeof(SharedActionsSystem),
            typeof(IntrinsicVoiceModulatorSystem),
            typeof(SharedShadowCloakSystem),
            typeof(ChangeNameInContainerSystem),
            typeof(VoiceOverrideSystem),
            typeof(BlobMobSystem),
        ]);
        SubscribeLocalEvent<VoiceDisguiseComponent, TransformSpeakerJobIconEvent>(OnTransformJobIcon, after:
        [
            typeof(InventorySystem),
            typeof(IntrinsicVoiceModulatorSystem),
        ]);
        SubscribeLocalEvent<VoiceDisguiseComponent, TransformSpeechEvent>(OnTransformSpeech, before: [typeof(AccentSystem)]);
        SubscribeLocalEvent<VoiceDisguiseComponent, SeeIdentityAttemptEvent>(OnSeeIdentity);
        SubscribeLocalEvent<VoiceDisguiseComponent, DidEquipEvent>(OnDidEquip);
        SubscribeLocalEvent<VoiceDisguiseComponent, DidUnequipEvent>(OnDidUnequip);
        SubscribeLocalEvent<VoiceDisguiseComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<EncryptionKeyHolderComponent, EncryptionChannelsChangedEvent>(OnKeysChanged);

        SubscribeNetworkEvent<VoiceDisguiseToggleEvent>(OnToggle);
        SubscribeNetworkEvent<VoiceDisguiseSetVoiceEvent>(OnSetVoice);
        SubscribeNetworkEvent<VoiceDisguiseSetNameEvent>(OnSetName);
        SubscribeNetworkEvent<VoiceDisguiseSetStyleEvent>(OnSetStyle);
        SubscribeNetworkEvent<VoiceDisguiseTestEvent>(OnTest);

        Subs.CVar(_cfg, CCVars.MaxNameLength, value => _maxNameLength = value, true);
        _player.PlayerStatusChanged += OnPlayerStatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _player.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_tests.Count == 0)
            return;

        _endedTests.Clear();
        foreach (var (uid, test) in _tests)
        {
            if (_timing.CurTime >= test.End ||
                TerminatingOrDeleted(uid) ||
                test.Session.AttachedEntity != uid ||
                _mobState.IsDead(uid))
            {
                _endedTests.Add(uid);
            }
        }

        foreach (var uid in _endedTests)
        {
            EndTest(uid);
        }
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.Disconnected)
            _changes.Remove(args.Session.UserId);
    }

    #region State

    /// <summary>
    /// Looks at what the body carries now. Returns null for a body that never had a disguiser or a mask.
    /// </summary>
    public VoiceDisguiseComponent? Refresh(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid) || HasComp<GhostComponent>(uid))
            return null;

        var implant = FindImplant(uid);
        var available = implant != null || HasDisguiserRadio(uid);
        var mask = HasMask(uid);

        if (!TryComp<VoiceDisguiseComponent>(uid, out var disguise))
        {
            if (!available && !mask)
                return null;

            disguise = AddComp<VoiceDisguiseComponent>(uid);
            disguise.RolledName = RollName();
        }

        Entity<VoiceDisguiseComponent> ent = (uid, disguise);
        if (disguise.Available != available || disguise.MaskUnlocked != mask)
        {
            var sourceChanged = disguise.Available != available;
            disguise.Available = available;
            disguise.MaskUnlocked = mask;
            Dirty(ent);

            if (sourceChanged && disguise.On)
            {
                _adminLog.Add(LogType.Action, LogImpact.Medium,
                    $"{ToPrettyString(uid):player} {(available ? "has a voice disguiser again, switched on" : "lost their voice disguiser while it was on")}: {Describe(ent)}");
            }

            if (!available)
                EndTest(uid);

            _voice.OnDisguiseChanged(uid);
        }

        UpdateImplant(ent, implant);
        return disguise;
    }

    /// <summary>
    /// The voice others have to hear from this body, apart from muffling and megaphones. A built-in voice of the species
    /// comes first, then a disguiser, then an old mask.
    /// </summary>
    public VoiceEffect GetVoice(EntityUid uid)
    {
        var disguise = Refresh(uid);
        if (TryComp<VoiceChatEffectComponent>(uid, out var builtIn) && builtIn.Effect != VoiceEffect.None)
            return builtIn.Effect;

        if (disguise == null)
            return VoiceEffect.None;

        return disguise.Active || disguise.MaskUnlocked || IsTesting(uid)
            ? VoiceDisguiseVoices.Picked(disguise)
            : VoiceEffect.None;
    }

    /// <summary>
    /// Whether the character's own voice still sounds through the one of <see cref="GetVoice"/>, which has to be asked
    /// first. Old masks set to no voice, a radio or muffling lay themselves over it; everything else takes its place.
    /// </summary>
    public bool KeepsCharacterVoice(EntityUid uid)
    {
        if (TryComp<VoiceChatEffectComponent>(uid, out var builtIn) && builtIn.Effect != VoiceEffect.None)
            return false;

        if (!TryComp<VoiceDisguiseComponent>(uid, out var disguise))
            return true;

        if (disguise.Active || IsTesting(uid))
            return false;

        return !disguise.MaskUnlocked ||
               VoiceDisguiseVoices.Picked(disguise) is VoiceEffect.None or VoiceEffect.Radio or VoiceEffect.Muffled;
    }

    /// <summary>
    /// Whether the voice of <see cref="GetVoice"/> comes from this worn mask.
    /// </summary>
    public bool IsVoiceFromMask(EntityUid uid, EntityUid item)
    {
        return TryComp<VoiceMaskComponent>(item, out var mask) && mask.Active &&
               TryComp<VoiceDisguiseComponent>(uid, out var disguise) && disguise.MaskUnlocked && !disguise.Active && !IsTesting(uid) &&
               !(TryComp<VoiceChatEffectComponent>(uid, out var builtIn) && builtIn.Effect != VoiceEffect.None);
    }

    /// <summary>
    /// Whether the player listens to their own changed voice, so that nobody else hears them.
    /// </summary>
    public bool IsTesting(EntityUid uid)
    {
        return _tests.ContainsKey(uid);
    }

    private bool HasDisguiserRadio(EntityUid uid)
    {
        if (!_prototypes.Resolve(VoiceDisguiserChannelsPrototype.Default, out var listed))
            return false;

        if (TryComp<WearingHeadsetComponent>(uid, out var wearing) &&
            TryComp<HeadsetComponent>(wearing.Headset, out var headset) &&
            headset.Enabled &&
            headset.IsEquipped &&
            TryComp<EncryptionKeyHolderComponent>(wearing.Headset, out var keys) &&
            keys.Channels.Any(channel => listed.Channels.Contains(channel)))
        {
            return true;
        }

        return TryComp<IntrinsicRadioTransmitterComponent>(uid, out var transmitter) &&
               transmitter.Channels.Any(channel => listed.Channels.Contains(channel));
    }

    private Entity<VoiceMaskComponent>? FindImplant(EntityUid uid)
    {
        if (!TryComp<ImplantedComponent>(uid, out var implanted))
            return null;

        foreach (var implant in implanted.ImplantContainer.ContainedEntities)
        {
            if (TryComp<VoiceMaskComponent>(implant, out var mask) && mask.OverrideIdentity)
                return (implant, mask);
        }

        return null;
    }

    /// <summary>
    /// Whether an old voice mask is in use: worn, implanted or built in. The identity mask implant is a disguiser instead.
    /// </summary>
    private bool HasMask(EntityUid uid)
    {
        if (HasComp<IntrinsicVoiceModulatorComponent>(uid))
            return true;

        if (_inventory.TryGetContainerSlotEnumerator(uid, out var slots, SlotFlags.WITHOUT_POCKET))
        {
            while (slots.NextItem(out var item))
            {
                if (TryComp<VoiceMaskComponent>(item, out var mask) && mask.Active)
                    return true;
            }
        }

        if (!TryComp<ImplantedComponent>(uid, out var implanted))
            return false;

        foreach (var implant in implanted.ImplantContainer.ContainedEntities)
        {
            if (TryComp<VoiceMaskComponent>(implant, out var mask) && mask.Active && !mask.OverrideIdentity)
                return true;
        }

        return false;
    }

    /// <summary>
    /// What only the identity mask implant does: the shown name also replaces the examined one, and renames the agent ID
    /// that is worn. Switching off gives the card its earlier name back.
    /// </summary>
    private void UpdateImplant(Entity<VoiceDisguiseComponent> ent, Entity<VoiceMaskComponent>? implant)
    {
        var disguise = ent.Comp;
        var name = disguise.Active && implant != null ? disguise.ShownName : null;
        var previous = disguise.ImplantName;
        if (name == previous)
            return;

        disguise.ImplantName = name;
        _identity.QueueIdentityUpdate(ent);

        if (name == null)
        {
            if (disguise.RenamedCard is { } renamed &&
                TryComp<IdCardComponent>(renamed, out var renamedCard) &&
                renamedCard.FullName == previous)
            {
                _idCard.TryChangeFullName(renamed, disguise.CardName, renamedCard);
            }

            disguise.RenamedCard = null;
            disguise.CardName = null;
            return;
        }

        var hasCard = _idCard.TryGetIdCardFromInventorySlot(ent, out var card);
        var cardName = card?.Comp.FullName;

        var ev = new VoiceMaskNameUpdatedEvent(implant!.Value, previous, name);
        RaiseLocalEvent(ent, ref ev);

        if (!hasCard || card!.Value.Comp.FullName == cardName || disguise.RenamedCard == card.Value.Owner)
            return;

        disguise.RenamedCard = card.Value.Owner;
        disguise.CardName = cardName;
    }

    /// <summary>
    /// An ordinary name that nobody in the round has.
    /// </summary>
    private string RollName()
    {
        var name = _naming.GetName(NameSpecies);
        for (var attempt = 1; attempt < NameAttempts && IsNameTaken(name); attempt++)
        {
            name = _naming.GetName(NameSpecies);
        }

        return name;
    }

    private bool IsNameTaken(string name)
    {
        var query = AllEntityQuery<MindContainerComponent, MetaDataComponent>();
        while (query.MoveNext(out _, out _, out var metadata))
        {
            if (string.Equals(metadata.EntityName, name, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private string Describe(Entity<VoiceDisguiseComponent> ent)
    {
        var source = FindImplant(ent) != null ? "implant" : HasDisguiserRadio(ent) ? "radio" : ent.Comp.MaskUnlocked ? "mask" : "none";
        return $"shown as {ent.Comp.ShownName}, voice {VoiceDisguiseVoices.Picked(ent.Comp)}, radio icon {ent.Comp.JobIcon ?? NoIdIcon}, source {source}";
    }

    private void OnDidEquip(Entity<VoiceDisguiseComponent> ent, ref DidEquipEvent args)
    {
        Refresh(ent);
    }

    private void OnDidUnequip(Entity<VoiceDisguiseComponent> ent, ref DidUnequipEvent args)
    {
        Refresh(ent);
    }

    private void OnKeysChanged(Entity<EncryptionKeyHolderComponent> ent, ref EncryptionChannelsChangedEvent args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        var wearer = Transform(ent).ParentUid;
        if (HasComp<VoiceDisguiseComponent>(wearer))
            Refresh(wearer);
    }

    private void OnShutdown(Entity<VoiceDisguiseComponent> ent, ref ComponentShutdown args)
    {
        EndTest(ent);
    }

    #endregion

    #region What others get

    private void OnTransformName(Entity<VoiceDisguiseComponent> ent, ref TransformSpeakerNameEvent args)
    {
        if (Refresh(ent) is not { Active: true } disguise)
            return;

        args.VoiceName = disguise.ShownName;
        args.SpeechVerb = disguise.SpeechVerb ?? SharedChatSystem.DefaultSpeechVerb;
        args.Disguised = true;
    }

    private void OnTransformJobIcon(Entity<VoiceDisguiseComponent> ent, ref TransformSpeakerJobIconEvent args)
    {
        if (Refresh(ent) is not { Active: true } disguise)
            return;

        args.JobIcon = disguise.JobIcon ?? NoIdIcon;
        args.JobName = _prototypes.TryIndex(args.JobIcon, out var icon) && _job.TryFindJobFromIcon(icon, out var job)
            ? job.LocalizedName
            : null;
    }

    private void OnTransformSpeech(Entity<VoiceDisguiseComponent> ent, ref TransformSpeechEvent args)
    {
        if (Refresh(ent) is { Active: true, HideAccent: true })
            args.Cancel();
    }

    // Runs while the identities are being updated, so it must not queue another update.
    private void OnSeeIdentity(Entity<VoiceDisguiseComponent> ent, ref SeeIdentityAttemptEvent args)
    {
        if (ent.Comp.ImplantName is { } name && FindImplant(ent) != null)
            args.NameOverride = name;
    }

    #endregion

    #region Requests

    private void OnToggle(VoiceDisguiseToggleEvent ev, EntitySessionEventArgs args)
    {
        TrySwitch(args.SenderSession, ev.On);
    }

    private void OnSetVoice(VoiceDisguiseSetVoiceEvent ev, EntitySessionEventArgs args)
    {
        TrySetVoice(args.SenderSession, ev.Voice);
    }

    private void OnSetName(VoiceDisguiseSetNameEvent ev, EntitySessionEventArgs args)
    {
        TrySetName(args.SenderSession, ev.Name);
    }

    private void OnSetStyle(VoiceDisguiseSetStyleEvent ev, EntitySessionEventArgs args)
    {
        TrySetStyle(args.SenderSession, ev.HideAccent, ev.SpeechVerb, ev.JobIcon);
    }

    private void OnTest(VoiceDisguiseTestEvent ev, EntitySessionEventArgs args)
    {
        // The player has to know for certain whether others can hear them. The end of a test is told by EndTest.
        var started = TryTest(args.SenderSession, ev.Testing);
        if (ev.Testing)
            RaiseNetworkEvent(new VoiceDisguiseTestEvent(started), args.SenderSession);
    }

    /// <summary>
    /// Switches the disguise of the player's body. This and the methods below take whatever a client sends.
    /// </summary>
    public bool TrySwitch(ICommonSession session, bool on)
    {
        if (!TryGetDisguise(session, out var ent) || !ent.Comp.Available || !TryCountChange(session.UserId))
            return false;

        if (ent.Comp.On == on)
            return true;

        ent.Comp.On = on;
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(ent.Owner):player} switched their voice disguiser {(on ? "on" : "off")}: {Describe(ent)}");
        Changed(ent);
        return true;
    }

    public bool TrySetVoice(ICommonSession session, VoiceEffect voice)
    {
        if (!TryGetDisguise(session, out var ent) ||
            !VoiceDisguiseVoices.For(ent.Comp).Contains(voice) ||
            !TryCountChange(session.UserId))
        {
            return false;
        }

        if (ent.Comp.Voice == voice)
            return true;

        ent.Comp.Voice = voice;
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(ent.Owner):player} picked a voice for their voice disguise: {Describe(ent)}");
        Changed(ent);
        return true;
    }

    /// <summary>
    /// The name of a crew member is allowed: passing for someone else is what this is for.
    /// </summary>
    public bool TrySetName(ICommonSession session, string? name)
    {
        // Counted before the name is looked at, so that long names cannot keep the server busy.
        if (!TryGetDisguise(session, out var ent) || !ent.Comp.Available || !TryCountChange(session.UserId))
            return false;

        if (name != null && name.Length > _maxNameLength)
            return false;

        var cleaned = name == null ? string.Empty : new string(name.Where(character => !char.IsControl(character)).ToArray()).Trim();
        var typed = cleaned.Length == 0 ? null : cleaned;
        if (ent.Comp.FakeName == typed)
            return true;

        ent.Comp.FakeName = typed;
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(ent.Owner):player} set the name of their voice disguise: {Describe(ent)}");
        Changed(ent);
        return true;
    }

    public bool TrySetStyle(
        ICommonSession session,
        bool hideAccent,
        ProtoId<SpeechVerbPrototype>? speechVerb,
        ProtoId<JobIconPrototype>? jobIcon)
    {
        if (!TryGetDisguise(session, out var ent) ||
            !ent.Comp.Available ||
            !TryCountChange(session.UserId) ||
            speechVerb is { } verb && !_prototypes.HasIndex(verb) ||
            jobIcon is { } icon && !IsSelectableIcon(icon))
        {
            return false;
        }

        if (ent.Comp.HideAccent == hideAccent && ent.Comp.SpeechVerb == speechVerb && ent.Comp.JobIcon == jobIcon)
            return true;

        ent.Comp.HideAccent = hideAccent;
        ent.Comp.SpeechVerb = speechVerb;
        ent.Comp.JobIcon = jobIcon;
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(ent.Owner):player} set the style of their voice disguise: accent {(hideAccent ? "hidden" : "kept")}, speech {speechVerb ?? SharedChatSystem.DefaultSpeechVerb}, {Describe(ent)}");
        Dirty(ent);
        return true;
    }

    /// <summary>
    /// Starts or stops the test. While it runs, only the player hears what they say.
    /// </summary>
    public bool TryTest(ICommonSession session, bool testing)
    {
        if (!TryGetDisguise(session, out var ent))
            return false;

        // Never refused: until it ends, nobody else hears the player.
        if (!testing)
        {
            EndTest(ent);
            return true;
        }

        if (!ent.Comp.Available || !TryCountChange(session.UserId))
            return false;

        _tests[ent] = (session, _timing.CurTime + TestDuration);
        _voice.OnDisguiseChanged(ent);
        return true;
    }

    private void EndTest(EntityUid uid)
    {
        if (!_tests.Remove(uid, out var test))
            return;

        if (!TerminatingOrDeleted(uid))
            _voice.OnDisguiseChanged(uid);

        if (test.Session.Status != SessionStatus.Disconnected)
            RaiseNetworkEvent(new VoiceDisguiseTestEvent(false), test.Session);
    }

    private void Changed(Entity<VoiceDisguiseComponent> ent)
    {
        Dirty(ent);
        UpdateImplant(ent, FindImplant(ent));
        _voice.OnDisguiseChanged(ent);
    }

    private bool TryGetDisguise(ICommonSession session, out Entity<VoiceDisguiseComponent> ent)
    {
        ent = default;
        if (session.Status != SessionStatus.InGame ||
            session.AttachedEntity is not { } uid ||
            _mobState.IsDead(uid) ||
            Refresh(uid) is not { } disguise)
        {
            return false;
        }

        ent = (uid, disguise);
        return true;
    }

    private bool TryCountChange(NetUserId user)
    {
        // Real time: the game may be paused.
        var now = _timing.RealTime;
        if (!_changes.TryGetValue(user, out var changes) || now - changes.Start >= ChangeWindow)
            changes = (now, 0);

        if (changes.Count >= MaxChangesPerSecond)
            return false;

        _changes[user] = (changes.Start, changes.Count + 1);
        return true;
    }

    /// <summary>
    /// The same icons as on an agent ID card.
    /// </summary>
    private bool IsSelectableIcon(ProtoId<JobIconPrototype> icon)
    {
        foreach (var group in _prototypes.EnumeratePrototypes<JobIconGroupPrototype>())
        {
            if (group.Icons.Contains(icon))
                return true;
        }

        return false;
    }

    #endregion
}
