// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Updates;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Updates;
using Content.Server._GraveShift.Discord;
using Content.Server.ServerUpdates;
using Content.Shared.Administration;

namespace Content.Goobstation.Server._GraveShift.Discord.Updates;

/// <summary>
/// Shows new releases of the server to staff on Discord, with buttons to install them. It decides nothing: everything about updates is in
/// ServerUpdateSystem, and the command "serverupdate" does the same without the bot.
/// </summary>
/// <remarks>
/// <para>It compares what the cards should say with what they say, and changes those that differ. Events only call it early. A file beside
/// the marks of the updates remembers where each card is, see <see cref="IUpdateHost.ReadCards"/>, so a restart, which every update brings,
/// makes no second one. The database can't do that: after going back it can be a copy from before the card.</para>
/// <para>A new card is only made for <see cref="ServerUpdateSystem.Found"/>. <see cref="ServerUpdateSystem.Changed"/> also comes for
/// releases that are not accepted, and somebody without our key could fill the channel with them.</para>
/// </remarks>
public sealed partial class ClerkUpdateSystem : EntitySystem
{
    /// <summary>
    /// The key of the goodbye of the cards, see <see cref="ClerkSystem.SetGoodbye"/>.
    /// </summary>
    public const string Goodbye = "update";

    public const string InstallButton = "update-install";
    public const string CancelButton = "update-cancel";

    /// <summary>
    /// The shortest time between two changes of a card.
    /// </summary>
    private static readonly TimeSpan EditInterval = TimeSpan.FromSeconds(20);

    [Dependency] private ClerkSystem _clerk = default!;
    [Dependency] private ServerUpdateManager _manager = default!;
    [Dependency] private ServerUpdateSystem _updates = default!;

    /// <summary>
    /// Where a card is.
    /// </summary>
    /// <param name="Guild">The Discord server. Numbers of one server mean nothing on another.</param>
    /// <param name="Message">Null if somebody has deleted it. Then it stays away.</param>
    /// <param name="Closed">Nothing about it changes any more.</param>
    public sealed record Place(ulong Guild, string Version, ulong Channel, ulong? Message, bool Closed);

    private sealed class Card(ClerkSystem clerk)
    {
        /// <summary>
        /// It was announced as new since the start, so it may be posted.
        /// </summary>
        public bool Wanted;

        /// <summary>
        /// What it says now, or null if that is not known.
        /// </summary>
        public string? Shown;

        public DateTimeOffset ShownAt;
        public readonly ClerkRetry Retry = new(clerk);
    }

    private readonly SortedDictionary<UpdateVersion, Card> _cards = new();

    /// <summary>
    /// What stands in the file, closed ones and those of other Discord servers too. Null as long as it was not read.
    /// </summary>
    private List<Place>? _places;

    /// <summary>
    /// Whether the cards from the file were taken up since the last login.
    /// </summary>
    private bool _loaded;

    private int _logins;
    private bool _updating;
    private bool _again;

    public override void Initialize()
    {
        base.Initialize();

        _clerk.AddChannel(UpdateCVars.Channel,
            ClerkPermissions.ViewChannel | ClerkPermissions.SendMessages | ClerkPermissions.EmbedLinks,
            Loc.GetString("clerk-feature-updates"));
        _clerk.AddCheck(Check);
        _clerk.AddButton(InstallButton,
            AskInstall,
            new ClerkRoute { Need = AdminFlags.Server, StaffAction = true, OnlyIn = UpdateCVars.Channel });
        // No staff action on purpose. It only takes something back, so neither the stop switch nor a broken staff log may stand in its way.
        _clerk.AddButton(CancelButton,
            Cancel,
            new ClerkRoute { Need = AdminFlags.Server, WhileStopped = true, OnlyIn = UpdateCVars.Channel });

        _clerk.BecameReady += OnReady;
        _clerk.Heartbeat += Update;
        _updates.Found += OnFound;
        _updates.Changed += OnChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _clerk.BecameReady -= OnReady;
        _clerk.Heartbeat -= Update;
        _updates.Found -= OnFound;
        _updates.Changed -= OnChanged;
    }

    private Task OnReady()
    {
        // It can be another Discord server, and somebody can have deleted a card while the bot was away.
        _logins++;
        _loaded = false;
        foreach (var card in _cards.Values)
        {
            card.Shown = null;
            card.Retry.Worked();
        }

        PrepareGoodbye();
        return Update();
    }

    private void OnFound(UpdateReport report)
    {
        GetCard(report.Version).Wanted = true;
        UpdateSoon();
    }

    private void OnChanged(UpdateVersion version)
    {
        // A closed card can come back to life, for example when the server went back to an older version.
        if (_updates.GetReport(version)?.Approval != null)
            GetCard(version);

        // At once: the server can end before the card is changed.
        PrepareGoodbye();
        UpdateSoon();
    }

    private void UpdateSoon()
    {
        if (_clerk.State == ClerkState.Ready && _cards.Count > 0)
            _clerk.Hand(Update);
    }

    private Card GetCard(UpdateVersion version)
    {
        if (!_cards.TryGetValue(version, out var card))
            _cards[version] = card = new Card(_clerk);
        return card;
    }

    /// <summary>
    /// Brings all cards up to date. If it is under way already, it runs once more afterwards.
    /// </summary>
    private async Task Update()
    {
        if (_updating)
        {
            _again = true;
            return;
        }

        _updating = true;
        try
        {
            do
            {
                _again = false;
                await UpdateAll();
            } while (_again);
        }
        finally
        {
            _updating = false;
        }
    }

    private bool IsPossible => _manager.Started && _updates.Host != null && _clerk.ChannelWorks(UpdateCVars.Channel);

    private async Task UpdateAll()
    {
        if (!IsPossible)
            return;

        var login = _logins;
        if (!_loaded)
        {
            var guild = _clerk.Discord.GuildId;
            var running = _updates.GetOverview().Running;
            foreach (var place in ReadPlaces())
            {
                // The server may have gone back since it was closed.
                if (place.Guild == guild
                    && UpdateVersion.TryParse(place.Version, out var version)
                    && (!place.Closed || running is { } now && version > now))
                    GetCard(version);
            }

            _loaded = true;
        }

        // Oldest first, so that new ones hang in the right order.
        foreach (var version in _cards.Keys.ToList())
        {
            var card = _cards[version];
            if (login != _logins || !IsPossible)
                return;
            if (card.Retry.IsPause)
                continue;

            try
            {
                await UpdateCard(version, card);
                if (!card.Retry.IsPause)
                    card.Retry.Worked();
            }
            catch (OperationCanceledException)
            {
                // The outbox has dropped it, because the bot is gone. The next login begins anew.
            }
            catch (ClerkException)
            {
                // The outbox has written it into the log.
                card.Retry.Failed();
            }
            catch (Exception e)
            {
                // One card must not hold up the others.
                Log.Error($"Error at the card for {version} on Discord:\n{e}");
                card.Retry.Failed();
            }
        }

        PrepareGoodbye();
    }

    private async Task UpdateCard(UpdateVersion version, Card card)
    {
        var login = _logins;
        var guild = _clerk.Discord.GuildId;
        if (_clerk.Number(UpdateCVars.Channel) is not { } channel)
            return;

        var foreign = false;
        if (FindPlace(guild, version) is { } old)
        {
            if (old.Channel == channel)
            {
                if (old.Message is not { } message || await Show(version, card, old, message))
                    return;

                foreign = true;
            }
            else if (old.Message is { } left)
            {
                await TakeButtonsAway(old.Channel, left, version, channel);
                if (login != _logins)
                    return;

                // In no channel, so that it can come back into any of them.
                Save(old with { Channel = 0, Message = null, Closed = true });
            }
        }

        if (login != _logins)
            return;

        var overview = _updates.GetOverview();
        if (!card.Wanted || _updates.GetReport(version) is not { Release: not null, Problem: null } report || !IsNewer(version, overview))
        {
            if (foreign)
                card.Retry.Failed();
            return;
        }

        // It must arrive once and not twice, so the outbox tries the same post until it works.
        var post = Build(version, overview, report);
        var sent = await _clerk.Outbox.Send(channel, post, ClerkPatience.UntilItWorks);
        if (login == _logins)
        {
            card.Shown = Print(post);
            card.ShownAt = _clerk.Clock.GetUtcNow();
        }

        try
        {
            // Also after another login: what Discord has taken in the meantime must not be lost.
            Save(new Place(guild, version.ToString(), channel, sent, false));
        }
        catch
        {
            // Nobody would find it again, and the next try would make a second one.
            card.Shown = null;
            _ = _clerk.Outbox.Delete(channel, sent);
            throw;
        }
    }

    /// <summary>
    /// Changes a card if it should say something else.
    /// </summary>
    /// <returns>False if it can't be changed, because it belongs to a bot that had this place before.</returns>
    private async Task<bool> Show(UpdateVersion version, Card card, Place place, ulong message)
    {
        var overview = _updates.GetOverview();
        var report = _updates.GetReport(version);
        if (!CanTell(version, overview, report))
            return true;

        var post = Build(version, overview, report);
        var print = Print(post);
        if (card.Shown != print)
        {
            // The heartbeat comes back to it.
            if (_clerk.Clock.GetUtcNow() - card.ShownAt < EditInterval)
                return true;

            var login = _logins;
            try
            {
                await _clerk.Outbox.Edit(place.Channel, message, post);
            }
            catch (ClerkException e) when (e.Kind == ClerkErrorKind.Gone)
            {
                if (login == _logins)
                    Save(place with { Message = null, Closed = true });
                return true;
            }
            catch (ClerkException e) when (e.Kind == ClerkErrorKind.Forbidden)
            {
                return false;
            }

            if (login != _logins)
                return true;

            card.Shown = print;
            card.ShownAt = _clerk.Clock.GetUtcNow();
        }

        // Nothing changes any more once the version runs and has proved itself, or a newer one runs.
        var over = overview.Running is { } running && (version < running || version == running && !overview.OnTrial);
        if (place.Closed != over)
            Save(place with { Closed = over });
        return true;
    }

    /// <summary>
    /// The channel in the settings was changed. The buttons of the old card would be refused there.
    /// </summary>
    private async Task TakeButtonsAway(ulong channel, ulong message, UpdateVersion version, ulong now)
    {
        try
        {
            await _clerk.Outbox.Edit(channel, message, BuildMoved(version, now));
        }
        catch (ClerkException e) when (e.Kind is ClerkErrorKind.Gone or ClerkErrorKind.Forbidden)
        {
            // The old channel may be gone, too.
        }
    }

    private Place? FindPlace(ulong guild, UpdateVersion version)
    {
        return ReadPlaces().Find(place => place.Guild == guild && place.Version == version.ToString());
    }

    private List<Place> ReadPlaces()
    {
        if (_places != null)
            return _places;

        try
        {
            if (_updates.Host?.ReadCards() is { } text)
                _places = JsonSerializer.Deserialize<List<Place>>(text);
        }
        catch (JsonException)
        {
            Log.Error("The file with the places of the update cards on Discord can't be read. Cards that are there already are left alone, and new ones are posted.");
        }

        return _places ??= [];
    }

    /// <summary>
    /// Throws if the file can't be written. Then the old place still counts.
    /// </summary>
    private void Save(Place place)
    {
        var places = ReadPlaces().Where(old => old.Guild != place.Guild || old.Version != place.Version).Append(place).ToList();
        _updates.Host!.WriteCards(JsonSerializer.Serialize(places));
        _places = places;
    }

    /// <summary>
    /// Whether enough is known to change a card. After the start it takes a moment until GitHub has answered. Until then a card keeps what it
    /// says, because its details can't be read from Discord.
    /// </summary>
    private static bool CanTell(UpdateVersion version, UpdateOverview overview, UpdateReport? report)
    {
        return overview.Off != null
            || !IsNewer(version, overview)
            || report?.Release != null
            || overview.LastCheck != null
            || overview.LastError != null && report != null;
    }

    private static bool IsNewer(UpdateVersion version, UpdateOverview overview) => overview.Running is not { } running || version > running;

    /// <summary>
    /// Everything that can be seen of a post, to compare two of them.
    /// </summary>
    private static string Print(ClerkPost post) => JsonSerializer.Serialize(post);

    /// <summary>
    /// The bot is off while an update goes in. So the card of one that is ready says at the end of the server that it goes in now, whatever
    /// the server ends for.
    /// </summary>
    private void PrepareGoodbye()
    {
        foreach (var version in _cards.Keys)
        {
            if (FindPlace(_clerk.Discord.GuildId, version) is not { Message: { } message } place
                || place.Channel != _clerk.Number(UpdateCVars.Channel)
                || _updates.GetReport(version) is not { Step: UpdateStep.Ready or UpdateStep.Installing } report)
                continue;

            var post = Build(version, _updates.GetOverview(), report, Loc.GetString("clerk-update-goodbye"));
            _clerk.SetGoodbye(Goodbye, discord => discord.Edit(place.Channel, message, post));
            return;
        }

        _clerk.SetGoodbye(Goodbye, null);
    }
}
