// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Discord;
using Content.Server.Database;
using Robust.Shared.Network;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.Discord.Standing;

// Compares roles with the database. One worker goes from person to person and waits for each change, so that at most one is under way
// when a round starts.
public sealed partial class ClerkStandingSystem
{
    private static readonly TimeSpan EverybodyInterval = TimeSpan.FromDays(1);

    /// <summary>
    /// The same while the bot can't hand out a role that somebody should have.
    /// </summary>
    private static readonly TimeSpan FaultInterval = TimeSpan.FromHours(1);

    // What is still to be done. It stays here until it worked.

    /// <summary>
    /// Accounts whose record has changed.
    /// </summary>
    private readonly HashSet<NetUserId> _accounts = new();

    /// <summary>
    /// People on Discord to compare.
    /// </summary>
    private readonly HashSet<ulong> _people = new();

    /// <summary>
    /// Whether everybody has to be compared, and who is left of them.
    /// </summary>
    private bool _everybody;
    private readonly Queue<ClerkMember> _left = new();

    /// <summary>
    /// Settled rounds that wait for the roles of those whose record they changed.
    /// </summary>
    private readonly Queue<(int Round, IReadOnlyDictionary<NetUserId, Dictionary<string, int>> Sums)> _rounds = new();

    private readonly SemaphoreSlim _onePerson = new(1, 1);
    private ClerkRetry _retry = default!;

    /// <summary>
    /// For <see cref="_cleaned"/> alone, so that a fault of Discord does not hold it up.
    /// </summary>
    private ClerkRetry _cleaning = default!;
    private DateTimeOffset _nextEverybody;
    private bool _running;

    /// <summary>
    /// The number of the round when points that an earlier round left to antagonists, after a crash or a fault, were taken back last.
    /// </summary>
    private int _cleaned;

    /// <summary>
    /// Whether a role could not be handed out since the last look at everybody, and whether staff know.
    /// </summary>
    private bool _fault;
    private bool _faultTold;

    /// <summary>
    /// For tests: whether a comparison is under way.
    /// </summary>
    public bool IsComparing => _running || _onePerson.CurrentCount == 0;

    /// <summary>
    /// The roles for standing on this Discord server.
    /// </summary>
    /// <param name="Numbers">By their key. Other roles are never touched.</param>
    /// <param name="Usable">The numbers of those that exist and that the bot may hand out.</param>
    private sealed record Roles(IReadOnlyDictionary<string, ulong> Numbers, IReadOnlySet<ulong> Usable);

    /// <summary>
    /// Works off what is to be done, unless somebody is at it already. That one also sees what was added since.
    /// </summary>
    private async Task Run()
    {
        if (_running)
            return;

        _running = true;
        try
        {
            await RunNow();
            _retry.Worked();
        }
        catch (OperationCanceledException)
        {
            // The connection is gone. Everybody is compared when it is back.
        }
        catch (Exception e)
        {
            _retry.Failed();
            LogFailure(e);
        }
        finally
        {
            // Whoever is left has to be read anew later.
            if (_left.Count > 0)
            {
                _left.Clear();
                _everybody = true;
            }

            _running = false;
            TellRounds();
        }
    }

    private void LogFailure(Exception e)
    {
        if (e is not ClerkException error)
        {
            Log.Error($"Error while comparing the roles for standing:\n{e}");
            return;
        }

        Log.Warning($"The roles for standing could not be compared ({error.Kind}): {error.Message}");
        if (error.Kind == ClerkErrorKind.Forbidden)
            ReportFault();
    }

    private async Task RunNow()
    {
        Roles? roles = null;
        while (MayCompare)
        {
            var round = _ticker.RoundId;
            if (round != _cleaned)
            {
                // Before anybody is looked at, and also if there are no roles. After a crash antagonists still have their points until then.
                if (await _merits.RoundStartHousekeeping(round) == null)
                {
                    _cleaning.Failed();
                    throw new InvalidOperationException("Points that an earlier round left to antagonists could not be taken back.");
                }

                _cleaning.Worked();
                _cleaned = round;
            }
            else if (roles == null)
            {
                roles = await ReadRoles();
                if (roles == null)
                {
                    Forget();
                    return;
                }
            }
            else if (_accounts.FirstOrNull() is { } account)
            {
                _accounts.Remove(account);
                await Try(async () =>
                {
                    if (await _db.GetDiscordLinkAsync(account) is { IsMain: true } link)
                        _people.Add(link.Discord);
                }, () => _accounts.Add(account));
            }
            else if (_people.FirstOrNull() is { } person)
            {
                // Taken out first, because they can be noted again in the meantime.
                _people.Remove(person);
                await Try(async () =>
                {
                    if (!await ComparePerson(person, null, roles))
                        _people.Add(person);
                }, () => _people.Add(person));
            }
            else if (_everybody)
            {
                TellRounds();
                _everybody = false;
                await Try(async () =>
                {
                    // Roles may have been made or deleted.
                    roles = await ReadRoles() ?? roles;
                    _left.Clear();
                    _fault = false;
                    await foreach (var member in _clerk.Discord.GetMembers())
                    {
                        _left.Enqueue(member);
                    }

                    _nextEverybody = _clerk.Clock.GetUtcNow() + EverybodyInterval;
                }, () => _everybody = true);

                if (_left.Count == 0)
                    FinishEverybody();
            }
            else if (_left.TryPeek(out var next))
            {
                TellRounds();
                if (!await ComparePerson(next.Id, next, roles))
                    continue;

                _left.Dequeue();
                if (_left.Count == 0)
                    FinishEverybody();
            }
            else
            {
                return;
            }
        }
    }

    private static async Task Try(Func<Task> work, Action undo)
    {
        try
        {
            await work();
        }
        catch
        {
            undo();
            throw;
        }
    }

    /// <summary>
    /// Once all roles are in order, staff hear about the next fault again.
    /// </summary>
    private void FinishEverybody()
    {
        if (!_fault)
            _faultTold = false;
    }

    /// <summary>
    /// Nobody has used "/clerk roles" yet, and that compares everybody.
    /// </summary>
    private void Forget()
    {
        _accounts.Clear();
        _people.Clear();
        _everybody = false;
        _nextEverybody = _clerk.Clock.GetUtcNow() + EverybodyInterval;
    }

    #region Roles on Discord

    private async Task<Dictionary<string, ulong>> ReadNumbers()
    {
        return (await _db.GetDiscordRolesAsync(_clerk.Discord.GuildId))
            .Where(role => StandingRoles.IsStanding(role.Key))
            .ToDictionary(role => role.Key, role => role.Value);
    }

    private async Task<bool> HasRoles() => (await ReadNumbers()).Count > 0;

    /// <returns>Null if the bot has not made any.</returns>
    private async Task<Roles?> ReadRoles()
    {
        var numbers = await ReadNumbers();
        if (numbers.Count == 0)
            return null;

        var self = await _clerk.Discord.GetSelf();
        var present = await _clerk.Discord.GetRoles();
        var usable = present
            .Where(role => role.Position < self.HighestRole && self.Rights.HasFlag(ClerkPermissions.ManageRoles))
            .Select(role => role.Id)
            .ToHashSet();
        return new Roles(numbers, usable);
    }

    /// <summary>
    /// Tells staff once that a role could not be handed out, and looks at everybody again soon.
    /// </summary>
    private void ReportFault()
    {
        _fault = true;
        var again = _clerk.Clock.GetUtcNow() + FaultInterval;
        if (again < _nextEverybody)
            _nextEverybody = again;

        if (_faultTold)
            return;

        _faultTold = true;
        _clerk.StaffLog.Notice(Loc.GetString("clerk-standing-role-fault"));
    }

    /// <returns>False if the person or the role is gone, which is no reason to stop.</returns>
    private async Task<bool> SetRole(ulong discord, ulong role, bool has)
    {
        try
        {
            await _clerk.Outbox.SetRole(discord, role, has, Loc.GetString(has ? "clerk-standing-role-given" : "clerk-standing-role-taken"));
            return true;
        }
        catch (ClerkException e) when (e.Kind is ClerkErrorKind.Gone or ClerkErrorKind.Rejected)
        {
            // The outbox has written it into the log.
            return false;
        }
    }

    #endregion

    /// <summary>
    /// Takes the roles of somebody who is not linked any more. That tells nothing about a round, so it does not wait for its end.
    /// </summary>
    private async Task TakeNow(ulong discord)
    {
        // Without a connection, everybody is compared when it is back.
        if (_clerk.State != ClerkState.Ready)
            return;

        try
        {
            // If there is a link after all, it is up to the worker.
            if (await _db.GetMainDiscordLinkAsync(discord) == null && await ReadRoles() is { } roles)
                await ComparePerson(discord, null, roles);
        }
        catch (OperationCanceledException)
        {
            // As above.
        }
        catch (Exception e)
        {
            LogFailure(e);
        }
    }

    /// <summary>
    /// Gives and takes the roles of one person, as the database says now, and posts what is new. An error leaves the rest as it is.
    /// </summary>
    /// <param name="member">The person, if they were read already.</param>
    /// <returns>False if a round has begun in the meantime, so that it has to be done again.</returns>
    private async Task<bool> ComparePerson(ulong discord, ClerkMember? member, Roles roles)
    {
        await _onePerson.WaitAsync();
        try
        {
            member ??= await _clerk.Discord.GetMember(discord);
            if (member == null || member.IsBot)
                return true;

            var link = await _db.GetMainDiscordLinkAsync(discord);
            var wanted = new HashSet<string>();
            var known = new HashSet<string>();
            if (link != null)
            {
                if (!MayGoOn())
                    return false;

                // Never from memory, which knows nothing about players who are not connected.
                var points = await _records.GetStandingOffline(link.Player);
                var exams = await _records.GetExamsOffline(link.Player);

                // Points of a round that has just begun must not count yet.
                if (!MayGoOn())
                    return false;

                // The rules are missing. Nobody loses a role because of that.
                if (points.Count == 0)
                    return true;

                var passed = exams.Where(exam => exam.Passed).Select(exam => exam.Exam).ToHashSet();
                var qualified = _gates.Gates.Where(gate => _gates.Qualifies(points, passed, gate)).Select(gate => gate.Job.Id).ToHashSet();
                wanted = StandingRoles.Wanted(points, qualified);

                known = await _db.GetDiscordRolePostsAsync(link.Player);
                if (!known.Contains(IServerDbManager.FirstDiscordRoles))
                {
                    // What somebody has when they come is no news.
                    var old = wanted.Where(StandingRoles.IsNews).Append(IServerDbManager.FirstDiscordRoles).ToList();
                    await _db.AddDiscordRolePostsAsync(link.Player, old, _clerk.Clock.GetUtcNow());
                    known.UnionWith(old);
                }
            }

            // The old rank goes first, so that nobody ever has two.
            var held = roles.Numbers.Where(role => member.Roles.Contains(role.Value)).Select(role => role.Key).ToHashSet();
            foreach (var key in held.Except(wanted).Concat(wanted.Except(held)).ToList())
            {
                if (link != null && !MayGoOn())
                    return false;

                if (!roles.Numbers.TryGetValue(key, out var number) || !roles.Usable.Contains(number))
                    ReportFault();
                else if (await SetRole(discord, number, wanted.Contains(key)) && wanted.Contains(key))
                    held.Add(key);
            }

            if (link != null)
                await Announce(link, held.Intersect(wanted).Where(StandingRoles.IsNews).Except(known).ToList(), roles);
            return true;
        }
        finally
        {
            _onePerson.Release();
        }

        bool MayGoOn() => MayCompare && PointsAreFinal;
    }

    /// <summary>
    /// Posts that somebody has earned roles. Without a channel they are only noted, so that they don't all come once there is one.
    /// </summary>
    private async Task Announce(DiscordLinkInfo link, IReadOnlyCollection<string> keys, Roles roles)
    {
        if (keys.Count == 0)
            return;

        var added = await _db.AddDiscordRolePostsAsync(link.Player, keys, _clerk.Clock.GetUtcNow());
        if (added.Count == 0 || !_clerk.ChannelWorks(ClerkCVars.StandingChannel) || _clerk.Number(ClerkCVars.StandingChannel) is not { } channel)
            return;

        // The game account is not named, since the link is nobody else's business. Mentions in a post never ping anybody.
        var lines = added.Order().Select(key => Loc.GetString(key.StartsWith("command.") ? "clerk-standing-post-command" : "clerk-standing-post-rank",
            ("person", ClerkText.Person(link.Discord)),
            ("role", $"<@&{roles.Numbers[key]}>")));

        // A failure is logged by the outbox, and is no reason to post it again.
        _ = _clerk.Outbox.Send(channel, new ClerkPost(ClerkText.Cut(string.Join('\n', lines))));
    }
}
