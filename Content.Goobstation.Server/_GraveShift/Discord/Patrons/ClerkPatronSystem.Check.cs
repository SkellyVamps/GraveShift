// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Discord;
using Content.Server.Database;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.Discord.Patrons;

// Compares the roles on Discord with the levels in the database. One worker does one thing after another.
public sealed partial class ClerkPatronSystem
{
    /// <summary>
    /// How often a level is decided anew because somebody else has changed it in the meantime.
    /// </summary>
    private const int MaxTries = 3;

    // What is still to be done.

    private bool _everybody;

    /// <summary>
    /// People on Discord with the roles they have now, or null if Discord has to be asked.
    /// </summary>
    private readonly Dictionary<ulong, IReadOnlySet<ulong>?> _people = new();

    /// <summary>
    /// Accounts whose link has ended.
    /// </summary>
    private readonly HashSet<NetUserId> _accounts = new();

    /// <summary>
    /// Accounts with a new level, or none any more, that the game has not been told about.
    /// </summary>
    private readonly HashSet<NetUserId> _untold = new();

    /// <summary>
    /// The level that each role brings, as of the last look at everybody.
    /// </summary>
    private Dictionary<ulong, int> _levels = new();

    /// <summary>
    /// The roles on Discord that are known not to be the one for boosters, as long as that one is missing. Discord only makes it with the
    /// first boost. Null if it is there or not needed.
    /// </summary>
    private HashSet<ulong>? _notForBoosters;

    /// <summary>
    /// Whether no role is set and nobody has a level from the bot, as of the last look at everybody.
    /// </summary>
    private bool _unused = true;

    private ClerkRetry _retry = default!;
    private DateTimeOffset _nextEverybody;
    private bool _running;

    /// <summary>
    /// Whether the last try has failed.
    /// </summary>
    private bool _failed;

    /// <summary>
    /// For tests: whether a check is under way.
    /// </summary>
    public bool IsChecking => _running;

    private async Task Run()
    {
        // After a failure the heartbeat goes on, so that not every change of a member tries again.
        if (_running || _retry.IsPause)
            return;

        _running = true;
        try
        {
            while (_clerk.State == ClerkState.Ready)
            {
                if (_everybody)
                {
                    _everybody = false;
                    await CheckEverybody();
                    _retry.Worked();
                    _failed = false;
                }
                else if (_accounts.FirstOrNull() is { } account)
                {
                    _accounts.Remove(account);
                    await CheckAccount(account);
                }
                else if (_people.FirstOrNull() is { } person)
                {
                    _people.Remove(person.Key);
                    await CheckPerson(person.Key, person.Value);
                }
                else if (_untold.Count > 0)
                {
                    await TellGame();
                }
                else
                {
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The connection has changed.
            _everybody = true;
        }
        catch (Exception e)
        {
            // A look at everybody also finds what was missed here.
            _everybody = true;
            _failed = true;
            _retry.Failed();
            if (e is ClerkException error)
                Log.Warning($"The patron roles could not be compared, so no patron level has ended ({error.Kind}): {error.Message}");
            else
                Log.Error($"Error while comparing the patron roles:\n{e}");
        }
        finally
        {
            _running = false;
        }
    }

    private async Task CheckEverybody()
    {
        var discord = _clerk.Discord;
        await TellGame();

        // The list that comes now is newer than what was heard before.
        _people.Clear();
        _accounts.Clear();
        _levels = await ReadLevels(discord);
        if (_levels.Count == 0 && !(await _db.GetDiscordPatronsAsync()).Any(Lasts))
        {
            _unused = true;
            _nextEverybody = _clerk.Clock.GetUtcNow() + EverybodyInterval;
            return;
        }

        // From here on, news about members must not get lost.
        _unused = false;
        var members = await ReadMembers(discord);
        if (discord != _clerk.Discord)
            throw new OperationCanceledException();

        var wanted = new Dictionary<NetUserId, int>();
        foreach (var (person, player) in await _db.GetMainDiscordAccountsAsync())
        {
            if (members.TryGetValue(person, out var level))
                wanted[player] = level;
        }

        var rows = (await _db.GetDiscordPatronsAsync()).ToDictionary(row => row.Player);
        var errors = new List<Exception>();
        foreach (var player in rows.Values.Where(Lasts).Select(row => row.Player).Union(wanted.Keys).ToList())
        {
            try
            {
                await ChangeLevel(player, rows.GetValueOrDefault(player), wanted.TryGetValue(player, out var level) ? level : null);
            }
            catch (Exception e)
            {
                // The others still get theirs.
                errors.Add(e);
            }
        }

        await TellGame();
        if (errors.Count > 0)
            throw new AggregateException(errors);

        _nextEverybody = _clerk.Clock.GetUtcNow() + EverybodyInterval;
    }

    private static bool Lasts(DiscordPatronRow row) => row is { FromDiscord: true, State.EndedAt: null };

    /// <summary>
    /// The level that each role brings now. Without a role in the settings there are none, for boosters neither.
    /// </summary>
    private async Task<Dictionary<ulong, int>> ReadLevels(IClerkDiscord discord)
    {
        _notForBoosters = null;
        var levels = new Dictionary<ulong, int>();
        foreach (var (setting, tier) in Settings)
        {
            // The best level comes first and counts, if two have the same role.
            if (_clerk.Number(setting) is { } role)
                levels.TryAdd(role, tier);
        }

        if (levels.Count == 0 || !_cfg.GetCVar(ClerkCVars.BoosterPerks))
            return levels;

        var roles = await discord.GetRoles();
        if (roles.FirstOrDefault(role => role.IsBooster) is { } booster)
            levels.TryAdd(booster.Id, BoosterTier);
        else
            _notForBoosters = roles.Select(role => role.Id).ToHashSet();

        return levels;
    }

    /// <summary>
    /// The level of everybody on Discord who has one of the roles. It fails if the list is not complete.
    /// </summary>
    private async Task<Dictionary<ulong, int>> ReadMembers(IClerkDiscord discord)
    {
        var members = new Dictionary<ulong, int>();
        if (_levels.Count == 0)
            return members;

        var any = false;
        await foreach (var member in discord.GetMembers())
        {
            any = true;
            if (BestLevel(member.Roles) is { } level)
                members[member.Id] = level;
        }

        // At least the bot itself is there.
        if (!any)
            throw new ClerkException(ClerkErrorKind.Unreachable, "The list of members is empty.");

        return members;
    }

    private int? BestLevel(IEnumerable<ulong> roles)
    {
        int? best = null;
        foreach (var role in roles)
        {
            if (_levels.TryGetValue(role, out var level) && (best == null || level < best))
                best = level;
        }

        return best;
    }

    /// <summary>
    /// Looks at all accounts of one person. Only the main one can have a level.
    /// </summary>
    /// <param name="roles">The roles they have, or null to ask Discord.</param>
    private async Task CheckPerson(ulong person, IReadOnlySet<ulong>? roles)
    {
        // Most members are not linked, and they must not cost a question to Discord.
        var links = await _db.GetDiscordLinksAsync(person);
        if (links.Count == 0)
            return;

        // Roles of another Discord server would mean nothing here. That one gets a look at everybody.
        roles ??= (await _clerk.Discord.GetMember(person))?.Roles ?? new HashSet<ulong>();
        if (_notForBoosters is { } known && !roles.IsSubsetOf(known))
        {
            // A role that is new here. It can be the one for boosters, and the person shall not have to wait for the next look at everybody.
            _levels = await ReadLevels(_clerk.Discord);
            _notForBoosters?.UnionWith(roles);
        }

        var level = BestLevel(roles);
        foreach (var link in links)
        {
            await ChangeLevel(link.Player, await _db.GetDiscordPatronAsync(link.Player), link.IsMain ? level : null);
        }

        await TellGame();
    }

    private async Task CheckAccount(NetUserId account)
    {
        // It may be linked again already.
        if (await _db.GetDiscordLinkAsync(account) is { } link)
        {
            _people.TryAdd(link.Discord, null);
            return;
        }

        await ChangeLevel(account, await _db.GetDiscordPatronAsync(account), null);
        await TellGame();
    }

    /// <summary>
    /// Changes the level of an account to what it should be now.
    /// </summary>
    /// <param name="row">What the database says, just read.</param>
    /// <param name="wanted">The level that their roles bring.</param>
    private async Task ChangeLevel(NetUserId account, DiscordPatronRow? row, int? wanted)
    {
        for (var i = 0; i < MaxTries; i++)
        {
            if (row is { FromDiscord: false })
                return;

            var next = PatronGrace.Next(row?.State, wanted, _clerk.Clock.GetUtcNow(), TimeSpan.FromDays(GraceDays));
            if (next == null || next == row?.State)
                return;

            // It was looked up some time ago. After their data was removed, nothing may begin anew.
            if (row == null && await _db.GetDiscordLinkAsync(account) is not { IsMain: true })
                return;

            if (await _db.SaveDiscordPatronAsync(account, row?.State, next))
            {
                if (next.Tier == row?.State.Tier && next.EndedAt == row.State.EndedAt)
                    return;

                _untold.Add(account);
                Log.Info(next.EndedAt == null
                    ? $"The account {account} has the patron level {NameOf(next.Tier)} because of a role on Discord."
                    : $"The patron level of the account {account} has ended, because the role on Discord is gone.");
                return;
            }

            // Somebody has used "patron:set" in the meantime.
            row = await _db.GetDiscordPatronAsync(account);
        }

        throw new InvalidOperationException($"The patron level of the account {account} changes all the time.");
    }

    /// <summary>
    /// The game has levels in its memory, so it has to read those that have changed again.
    /// </summary>
    private async Task TellGame()
    {
        if (_untold.Count == 0)
            return;

        // Others can be added while this waits.
        var accounts = _untold.ToList();
        _untold.Clear();
        try
        {
            await TellGame(accounts);
        }
        catch
        {
            _untold.UnionWith(accounts);
            throw;
        }
    }

    private async Task TellGame(List<NetUserId> accounts)
    {
        foreach (var account in accounts)
        {
            if (!_players.TryGetSessionById(account, out var session) || session.Status is not (SessionStatus.Connected or SessionStatus.InGame))
                continue;

            try
            {
                // Otherwise what they load at this moment could still be the old level, and come last.
                await _userData.WaitLoadComplete(session);
            }
            catch (OperationCanceledException)
            {
                // They have left.
                continue;
            }

            if (session.Status is SessionStatus.Connected or SessionStatus.InGame)
                await _patrons.ReloadPatron(session);
        }

        await _patrons.RefreshAllPatrons();
        _patrons.SendPatronsToAll();
    }
}
