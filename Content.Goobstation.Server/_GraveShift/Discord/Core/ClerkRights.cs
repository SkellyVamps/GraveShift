// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared.Administration;
using Robust.Server.Player;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.Discord.Core;

/// <summary>
/// A linked person: who they are in the game, and what they may do there.
/// </summary>
/// <param name="Discord">Discord number.</param>
/// <param name="Account">The main account. Other accounts never give anything.</param>
/// <param name="Name">Name of the main account.</param>
/// <param name="Admin">
/// Rights and title. Null for players, for suspended or banned staff, and for staff who have not confirmed their link in the game.
/// Staff who stepped down in the game keep their rights on Discord, so do not look at <see cref="AdminData.Active"/>.
/// </param>
/// <param name="Unconfirmed">Whether the account has rights that don't count, because its owner has not typed "clerkconfirm" yet.</param>
/// <param name="Banned">Whether the account has rights that don't count, because of a server ban. See <see cref="ClerkRights.IsBanned"/>.</param>
public sealed record ClerkActor(ulong Discord, NetUserId Account, string Name, AdminData? Admin, bool Unconfirmed, bool Banned = false)
{
    /// <summary>
    /// Whether the person has all of these rights.
    /// </summary>
    public bool Has(AdminFlags flags) => flags == AdminFlags.None || Admin?.HasFlag(flags, includeDeAdmin: true) == true;
}

/// <summary>
/// Reads who somebody on Discord is and what they may do. Main thread only.
/// </summary>
/// <remarks>
/// If the database does not answer, the exception goes on to the caller. The core then tells the person that it did not work, so
/// nothing happens. Never catch it and go on.
/// </remarks>
public sealed partial class ClerkRights(ClerkSystem clerk)
{
    private static readonly TimeSpan RecentTime = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan RefreshAfter = TimeSpan.FromSeconds(30);

    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IPlayerManager _players = default!;

    private readonly ClerkSystem _clerk = clerk;
    private readonly Dictionary<ulong, (ClerkActor? Actor, DateTimeOffset Time)> _recent = new();
    private readonly HashSet<ulong> _reading = new();
    private readonly Dictionary<NetUserId, SemaphoreSlim> _locks = new();

    /// <summary>
    /// Reads a person from the database, every time anew. Null if they are not linked. For somebody who is connected, the rights of
    /// their session count, because only it knows hosts that have no entry in the database.
    /// </summary>
    public async Task<ClerkActor?> Get(ulong discord)
    {
        var actor = await Read(discord);
        Remember(discord, actor);
        return actor;
    }

    private async Task<ClerkActor?> Read(ulong discord)
    {
        if (await _db.GetMainDiscordLinkAsync(discord) is not { } link)
            return null;

        // Staff who stepped down keep their rights on Discord.
        var admin = Connected(link.Player) ?? (await _admins.GetAdminDataOffline(link.Player))?.Data;
        var unconfirmed = admin != null && link.RightsConfirmedAt == null;
        // Whoever may not enter the game does not act there through Discord either. Players are not looked at, they have no rights to lose.
        var banned = admin != null && !unconfirmed && await IsBanned(discord);
        return new ClerkActor(discord, link.Player, link.PlayerName, unconfirmed || banned ? null : admin, unconfirmed, banned);
    }

    /// <summary>
    /// Whether any account that is or was linked to this person has an active server ban. Unlinking does not help.
    /// </summary>
    public async Task<bool> IsBanned(ulong discord)
    {
        var links = await _db.GetDiscordLinksAsync(discord);
        var history = await _db.GetDiscordLinkHistoryAsync(discord);
        foreach (var account in links.Select(link => link.Player).Concat(history.Select(link => link.Player)).Distinct())
        {
            if ((await _db.GetBansAsync(null, account, null, null, includeUnbanned: false)).Count > 0)
                return true;
        }

        return false;
    }

    private AdminData? Connected(NetUserId account)
    {
        return _players.TryGetSessionById(account, out var session)
            ? _admins.GetAdminData(session, includeDeAdmin: true)
            : null;
    }

    private void Remember(ulong discord, ClerkActor? actor)
    {
        var now = _clerk.Clock.GetUtcNow();
        foreach (var old in _recent.Where(r => now - r.Value.Time > RecentTime).Select(r => r.Key).ToList())
        {
            _recent.Remove(old);
        }

        _recent[discord] = (actor, now);
    }

    /// <summary>
    /// The same from memory, up to 60 seconds old. Null also if nothing is known yet; then it is read for the next time.
    /// Only for suggestions, never to allow something.
    /// </summary>
    public ClerkActor? GetRecent(ulong discord)
    {
        var age = _recent.TryGetValue(discord, out var recent) ? _clerk.Clock.GetUtcNow() - recent.Time : TimeSpan.MaxValue;
        if (age > RefreshAfter && _reading.Add(discord))
            _clerk.Hand(() => Refresh(discord));

        return age <= RecentTime ? recent.Actor : null;
    }

    private async Task Refresh(ulong discord)
    {
        try
        {
            await Get(discord);
        }
        finally
        {
            _reading.Remove(discord);
        }
    }

    /// <summary>
    /// Whether an account belongs to staff: it has an admin entry, also a suspended one, or has rights in the game now.
    /// </summary>
    public async Task<bool> IsStaff(NetUserId account)
    {
        return Connected(account) != null || await _admins.GetAdminDataOffline(account) != null;
    }

    /// <summary>
    /// Whether somebody may change the links of these accounts: they need every right in the admin entries of all of them, suspended
    /// ones too. Accounts without an entry are free for all. Name every account that is involved, also the others of the same person.
    /// </summary>
    public async Task<bool> MayTouch(ClerkActor actor, IReadOnlyCollection<NetUserId> accounts)
    {
        var needed = AdminFlags.None;
        foreach (var account in accounts)
        {
            if (await _admins.GetAdminDataOffline(account) is { } entry)
                needed |= entry.EntryFlags;

            // A host who is in the game now without an entry counts too.
            if (Connected(account) is { } admin)
                needed |= admin.Flags;
        }

        return actor.Has(needed);
    }

    /// <summary>
    /// Waits until nobody else counts or writes the actions of this staff account. Dispose the result to let the next one in.
    /// </summary>
    /// <example><code>using var _ = await _clerk.Rights.Lock(actor.Account);</code></example>
    public async Task<IDisposable> Lock(NetUserId staff)
    {
        if (!_locks.TryGetValue(staff, out var gate))
            _locks[staff] = gate = new SemaphoreSlim(1, 1);

        await gate.WaitAsync();
        return new Release(gate);
    }

    private sealed class Release(SemaphoreSlim gate) : IDisposable
    {
        private SemaphoreSlim? _gate = gate;

        public void Dispose()
        {
            _gate?.Release();
            _gate = null;
        }
    }
}
