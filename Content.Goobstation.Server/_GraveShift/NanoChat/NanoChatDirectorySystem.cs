// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Goobstation.Common._GraveShift.NanoChat;
using Content.Goobstation.Shared._GraveShift.NanoChat;
using Content.Server._DV.CartridgeLoader.Cartridges;
using Content.Shared._DV.CartridgeLoader.Cartridges;
using Content.Shared._DV.NanoChat;
using Content.Shared.Access.Components;
using Content.Shared.CartridgeLoader;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Components;
using Content.Shared.PDA;
using Content.Shared.Roles;
using Content.Shared.Station.Systems;
using Content.Shared.StatusIcon;
using Robust.Server.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server._GraveShift.NanoChat;

/// <summary>
/// The NanoChat contact list: who carries a PDA that can be reached, and what the others may read about them.
/// It goes by what is on the ID card alone, so that a disguise cannot be told from the real thing.
/// See Docs/Designs/nanochat-calls.md.
/// </summary>
public sealed partial class NanoChatDirectorySystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private NanoChatCallSystem _calls = default!;
    [Dependency] private NanoChatCartridgeSystem _program = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(1);

    // Icons of the antagonists and of the teams CentCom sends.
    private static readonly ProtoId<JobIconGroupPrototype>[] HiddenIconGroups =
    [
        "AntagonistIconGroup",
        "TaskForceIconGroup",
    ];

    // Names of these count wherever they stand in a title. Other single words, such as "commander" or "thief",
    // are too common for that.
    private static readonly ProtoId<JobIconPrototype>[] HiddenWords =
    [
        "JobIconSyndicate",
        "JobIconPirate",
        "JobIconNinja",
        "JobIconWizard",
    ];

    // Titles of visitors from outside the station that belong to no job.
    private static readonly LocId[] HiddenTitles =
    [
        "merits-inspector-job-title",
        "job-name-futureagent",
        "job-name-exec",
    ];

    // Antagonists whose names are ordinary words that may stand on anybody's card.
    private static readonly ProtoId<AntagPrototype>[] OrdinaryAntags =
    [
        "Apprentice",
        "Contractor",
        "CorporateAgent",
        "GenericFreeAgent",
        "Survivor",
        "TempGeminiGhostRoleAntag", // Familiar
    ];

    // The same for jobs from outside the station.
    private static readonly ProtoId<JobPrototype>[] OrdinaryJobs =
    [
        "Diplomat",
    ];

    private readonly HashSet<string> _ordinaryTitles = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _stationTitles = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _hiddenTitles = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _hiddenPhrases = new(StringComparer.OrdinalIgnoreCase);
    private bool _titlesRead;

    private readonly List<NanoChatHolder> _holders = new();
    private readonly List<NanoChatHolder> _listed = new();
    private readonly List<(EntityUid Cartridge, EntityUid Loader)> _open = new();
    private readonly Dictionary<EntityUid, (List<NanoChatRecipient>? Contacts, NanoChatCallUiState Call)> _sent = new();
    private TimeSpan _collectedAt = TimeSpan.MinValue;
    private TimeSpan _nextRefresh;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<NanoChatBuildUiEvent>(OnBuildUi);
        SubscribeLocalEvent<NanoChatFilterTitleEvent>(OnFilterTitle);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        _titlesRead = false;
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _holders.Clear();
        _listed.Clear();
        _sent.Clear();
        _collectedAt = TimeSpan.MinValue;
        _nextRefresh = TimeSpan.Zero;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextRefresh)
            return;

        _nextRefresh = now + RefreshInterval;
        RefreshOpenLists();
    }

    /// <summary>
    /// Sends the contact list again to everybody who has it open and whose list or call changed.
    /// </summary>
    public void RefreshOpenLists()
    {
        _open.Clear();
        var query = EntityQueryEnumerator<NanoChatCartridgeComponent, CartridgeComponent>();
        while (query.MoveNext(out var uid, out _, out var cartridge))
        {
            if (cartridge.LoaderUid is { } loader &&
                TryComp<CartridgeLoaderComponent>(loader, out var loaderComp) &&
                loaderComp.ActiveProgram == uid &&
                _ui.IsUiOpen(loader, PdaUiKey.Key))
            {
                _open.Add((uid, loader));
            }
        }

        if (_open.Count == 0)
        {
            _sent.Clear();
            return;
        }

        Collect();

        foreach (var (cartridge, loader) in _open)
        {
            var card = GetCard(loader);
            // The PDA shares its window state with its programs. If it sent its own since, that one may have taken
            // the place of ours before it left the server.
            if (_ui.TryGetUiState<NanoChatUiState>(loader, PdaUiKey.Key, out _) &&
                _sent.TryGetValue(cartridge, out var sent) &&
                sent.Call == GetCallState(loader, card) &&
                SameContacts(sent.Contacts, GetContacts(loader, card)))
            {
                continue;
            }

            // This comes back as the event below, which remembers what was sent.
            _program.RefreshUi(cartridge);
        }

        foreach (var cartridge in _sent.Keys.ToList())
        {
            if (!_open.Any(viewer => viewer.Cartridge == cartridge))
                _sent.Remove(cartridge);
        }
    }

    private void OnBuildUi(ref NanoChatBuildUiEvent args)
    {
        if (_timing.CurTime - RefreshInterval >= _collectedAt)
            Collect();

        args.Contacts = GetContacts(args.Loader, args.Card);
        args.Call = GetCallState(args.Loader, args.Card);
        _sent[args.Cartridge] = (args.Contacts, args.Call);
    }

    private void OnFilterTitle(ref NanoChatFilterTitleEvent args)
    {
        args.Title = TryComp<IdCardComponent>(args.Card, out var card) ? GetTitle(card, out _) : null;
    }

    private static bool SameContacts(List<NanoChatRecipient>? first, List<NanoChatRecipient>? second)
    {
        if (first == null || second == null)
            return first == second;

        if (first.Count != second.Count)
            return false;

        for (var i = 0; i < first.Count; i++)
        {
            if (first[i].Number != second[i].Number ||
                first[i].Name != second[i].Name ||
                first[i].JobTitle != second[i].JobTitle)
            {
                return false;
            }
        }

        return true;
    }

    private EntityUid? GetCard(EntityUid loader)
    {
        return CompOrNull<PdaComponent>(loader)?.ContainedId;
    }

    /// <summary>
    /// The contact list as the holder of one PDA sees it: without themselves, sorted by name.
    /// </summary>
    private List<NanoChatRecipient>? GetContacts(EntityUid loader, EntityUid? card)
    {
        if (GetStation(loader) is not { } station)
            return null;

        var viewer = GetCarrier(loader);
        var contacts = new List<NanoChatRecipient>();
        foreach (var holder in _listed)
        {
            if (holder.Station == station && holder.Person != viewer && holder.Card != card)
                contacts.Add(new NanoChatRecipient(holder.Number, holder.Name!, holder.Job));
        }

        return contacts;
    }

    private NanoChatCallUiState GetCallState(EntityUid loader, EntityUid? card)
    {
        var phase = _calls.GetPhase(loader, out var otherName, out var otherJob);
        var listing = GetListing(card, out var name, out var job);
        return new NanoChatCallUiState(phase, otherName, otherJob, _calls.GetBlock(loader), listing, name, job);
    }

    private NanoChatListing GetListing(EntityUid? card, out string? name, out string? job)
    {
        name = null;
        job = null;

        if (!TryComp<NanoChatCardComponent>(card, out var chatCard) ||
            chatCard.Number == null ||
            !TryComp<IdCardComponent>(card, out var idCard))
        {
            return NanoChatListing.NoCard;
        }

        if (string.IsNullOrWhiteSpace(idCard.FullName))
            return NanoChatListing.NoName;

        if (!chatCard.ListNumber)
            return NanoChatListing.Hidden;

        name = idCard.FullName;
        job = GetTitle(idCard, out var hidden);
        return hidden ? NanoChatListing.TitleHidden : NanoChatListing.Listed;
    }

    /// <summary>
    /// The person who has something on them, however deep in their bags.
    /// </summary>
    public EntityUid? GetCarrier(EntityUid item)
    {
        var parent = Transform(item).ParentUid;
        while (parent.IsValid())
        {
            if (HasComp<MobStateComponent>(parent))
                return parent;

            if (HasComp<MapGridComponent>(parent) || HasComp<MapComponent>(parent))
                return null;

            parent = Transform(parent).ParentUid;
        }

        return null;
    }

    /// <summary>
    /// The station whose list a PDA belongs to: the one it is on, or else the one it is near.
    /// </summary>
    private EntityUid? GetStation(EntityUid pda)
    {
        return _station.GetOwningStation(pda) ?? _station.GetStationInMap(Transform(pda).MapID);
    }

    /// <summary>
    /// Finds the PDA that answers to a number on a map, hidden people included.
    /// </summary>
    /// <param name="caller">Who is looking. They are never the answer.</param>
    /// <param name="name">Name of the chosen entry. An agent card can have the number of another card, and the name
    /// and job tell the two apart, as they do in the list.</param>
    /// <param name="job">Job title of the chosen entry.</param>
    public bool TryFind(
        MapId map,
        EntityUid caller,
        uint number,
        string? name,
        string? job,
        [NotNullWhen(true)] out NanoChatHolder? holder)
    {
        Collect();
        holder = _holders
            .Where(other => other.Map == map && other.Number == number && other.Person != caller)
            .OrderByDescending(other => other.Name == name)
            .ThenByDescending(other => other.Job == job)
            .ThenBy(other => other.CanCopy)
            .ThenByDescending(other => other.Worn)
            .ThenBy(other => other.Card)
            .FirstOrDefault();
        return holder != null;
    }

    /// <summary>
    /// Describes one PDA, if somebody carries it and it can be reached.
    /// </summary>
    public bool TryGetHolder(EntityUid pda, [NotNullWhen(true)] out NanoChatHolder? holder)
    {
        Collect();
        holder = _holders.FirstOrDefault(other => other.Pda == pda);
        return holder != null;
    }

    private void Collect()
    {
        _collectedAt = _timing.CurTime;
        _holders.Clear();
        _listed.Clear();

        var query = EntityQueryEnumerator<NanoChatCartridgeComponent, CartridgeComponent>();
        while (query.MoveNext(out var uid, out _, out var cartridge))
        {
            if (cartridge.LoaderUid is not { } pda ||
                TerminatingOrDeleted(pda) ||
                GetCard(pda) is not { } card ||
                !TryComp<NanoChatCardComponent>(card, out var chatCard) ||
                chatCard.Number is not { } number ||
                !TryComp<IdCardComponent>(card, out var idCard) ||
                GetCarrier(pda) is not { } person)
            {
                continue;
            }

            var map = Transform(pda).MapID;
            if (map == MapId.Nullspace)
                continue;

            var worn = _inventory.TryGetSlotEntity(person, "id", out var slotted) && slotted == pda;
            var hasName = !string.IsNullOrWhiteSpace(idCard.FullName);
            _holders.Add(new NanoChatHolder(
                person,
                pda,
                uid,
                card,
                map,
                GetStation(pda),
                number,
                hasName ? idCard.FullName : null,
                GetTitle(idCard, out _),
                chatCard.ListNumber && hasName,
                worn,
                HasComp<AgentIDCardComponent>(card)));
        }

        // One entry a person, for the PDA in their ID slot if that one can be listed. Two people can have the same
        // number, when an agent card copied it. Both stay, or the copying would make somebody vanish.
        _listed.AddRange(_holders
            .Where(holder => holder.Listed)
            .GroupBy(holder => holder.Person)
            .Select(group => group.OrderByDescending(holder => holder.Worn).ThenBy(holder => holder.Card).First())
            .OrderBy(holder => holder.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(holder => holder.Number)
            .ThenBy(holder => holder.Job, StringComparer.OrdinalIgnoreCase)
            .ThenBy(holder => holder.Person));
    }

    /// <summary>
    /// The job title of a card as others may read it.
    /// </summary>
    /// <param name="hidden">Whether there is one that belongs to an antagonist or to somebody from outside the
    /// station. It is then left out.</param>
    private string? GetTitle(IdCardComponent card, out bool hidden)
    {
        ReadTitles();

        hidden = false;
        var title = card.LocalizedJobTitle?.Trim();
        if (string.IsNullOrEmpty(title))
            return null;

        if (_stationTitles.Contains(title))
            return title;

        hidden = _hiddenTitles.Contains(title) || _hiddenPhrases.Any(phrase => ContainsPhrase(title, phrase));
        return hidden ? null : title;
    }

    private static bool ContainsPhrase(string text, string phrase)
    {
        var start = 0;
        while ((start = text.IndexOf(phrase, start, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            var end = start + phrase.Length;
            if ((start == 0 || !char.IsLetterOrDigit(text[start - 1])) &&
                (end == text.Length || !char.IsLetterOrDigit(text[end])))
            {
                return true;
            }

            start++;
        }

        return false;
    }

    private void ReadTitles()
    {
        if (_titlesRead)
            return;

        _titlesRead = true;
        _ordinaryTitles.Clear();
        _stationTitles.Clear();
        _hiddenTitles.Clear();
        _hiddenPhrases.Clear();

        foreach (var antagId in OrdinaryAntags)
        {
            if (_prototypes.TryIndex(antagId, out var antag))
                _ordinaryTitles.Add(Loc.GetString(antag.Name).Trim());
        }

        foreach (var jobId in OrdinaryJobs)
        {
            if (_prototypes.TryIndex(jobId, out var job))
                _ordinaryTitles.Add(job.LocalizedName.Trim());
        }

        var stationJobs = new HashSet<ProtoId<JobPrototype>>();
        foreach (var department in _prototypes.EnumeratePrototypes<DepartmentPrototype>())
        {
            if (!department.EditorHidden)
                stationJobs.UnionWith(department.Roles);
        }

        foreach (var job in _prototypes.EnumeratePrototypes<JobPrototype>())
        {
            if (stationJobs.Contains(job.ID))
                _stationTitles.Add(job.LocalizedName);
            else
                Hide(job.LocalizedName);
        }

        foreach (var antag in _prototypes.EnumeratePrototypes<AntagPrototype>())
        {
            Hide(Loc.GetString(antag.Name));
        }

        foreach (var groupId in HiddenIconGroups)
        {
            if (!_prototypes.TryIndex(groupId, out var group))
                continue;

            foreach (var iconId in group.Icons)
            {
                if (_prototypes.TryIndex(iconId, out var icon))
                    Hide(icon.LocalizedJobName);
            }
        }

        foreach (var iconId in HiddenWords)
        {
            if (_prototypes.TryIndex(iconId, out var icon) && !string.IsNullOrWhiteSpace(icon.LocalizedJobName))
                _hiddenPhrases.Add(icon.LocalizedJobName.Trim());
        }

        foreach (var title in HiddenTitles)
        {
            Hide(Loc.GetString(title));
        }
    }

    private void Hide(string name)
    {
        name = name.Trim();
        if (name.Length == 0 || _ordinaryTitles.Contains(name))
            return;

        _hiddenTitles.Add(name);
        if (name.Contains(' '))
            _hiddenPhrases.Add(name);
    }
}

/// <summary>
/// A PDA with NanoChat and a card in it, on somebody.
/// </summary>
/// <param name="Name">Name on the card, if it has one.</param>
/// <param name="Job">Job title, if it may be shown.</param>
/// <param name="Listed">Whether others see this card in the contact list.</param>
/// <param name="Worn">Whether the PDA is in the ID slot.</param>
/// <param name="CanCopy">Whether the card can take over another card's number. Never leaves the server.</param>
public sealed record NanoChatHolder(
    EntityUid Person,
    EntityUid Pda,
    EntityUid Cartridge,
    EntityUid Card,
    MapId Map,
    EntityUid? Station,
    uint Number,
    string? Name,
    string? Job,
    bool Listed,
    bool Worn,
    bool CanCopy);
