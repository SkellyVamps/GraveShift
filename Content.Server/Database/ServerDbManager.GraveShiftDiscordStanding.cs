// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading;
using System.Threading.Tasks;
using Robust.Shared.Network;

namespace Content.Server.Database;

/// <summary>
/// Which private messages somebody wants from the bot. Nobody gets any before they ask for them.
/// </summary>
/// <param name="Standing">After a round, what it did to their standing points.</param>
/// <param name="BanEnd">When a ban of theirs has ended.</param>
/// <param name="OfferedAt">When the bot offered them, which it does once. Null if it has not yet.</param>
public sealed record DiscordNotices(bool Standing, bool BanEnd, DateTimeOffset? OfferedAt)
{
    public static readonly DiscordNotices None = new(false, false, null);
}

/// <summary>
/// A server ban that is over, for somebody who wants to hear about it and can play again.
/// </summary>
/// <param name="Player">The account that was banned, one of those linked to this Discord account.</param>
/// <param name="Lifted">Whether staff lifted it. Otherwise its time was up.</param>
public sealed record EndedDiscordBan(ulong Discord, NetUserId Player, string PlayerName, int Ban, DateTimeOffset EndedAt, bool Lifted);

// GraveShift: what the Discord bot remembers for the roles for standing and for private messages.
public partial interface IServerDbManager
{
    /// <summary>
    /// In place of the key of a role: the roles that the account had when it was linked are noted.
    /// </summary>
    public const string FirstDiscordRoles = "first";

    /// <summary>
    /// The keys of roles that are no news any more for this account, with <see cref="FirstDiscordRoles"/> if that was noted.
    /// </summary>
    /// <remarks>
    /// The end of a link, and another main account, take <see cref="FirstDiscordRoles"/> away, so that what somebody earned while
    /// the bot did not look is not announced later. What was announced once stays noted.
    /// </remarks>
    Task<HashSet<string>> GetDiscordRolePostsAsync(NetUserId player, CancellationToken cancel = default);

    /// <summary>
    /// Notes roles as announced.
    /// </summary>
    /// <returns>Those that were not noted before. Empty if the account is not known.</returns>
    Task<List<string>> AddDiscordRolePostsAsync(NetUserId player, IReadOnlyCollection<string> keys, DateTimeOffset now);

    /// <summary>
    /// Which private messages a Discord account wants.
    /// </summary>
    Task<DiscordNotices> GetDiscordNoticesAsync(ulong discord, CancellationToken cancel = default);

    /// <summary>
    /// Switches private messages on or off. Null leaves one as it is. Bans that ended before it was switched on are never told.
    /// </summary>
    /// <returns>What counts now, or null if the Discord account has no link, since nothing is switched on then.</returns>
    Task<DiscordNotices?> SetDiscordNoticesAsync(ulong discord, bool? standing, bool? banEnd, DateTimeOffset now);

    /// <summary>
    /// Notes that the bot offers private messages now.
    /// </summary>
    /// <returns>True once for each Discord account with a link, so only then it may show the offer.</returns>
    Task<bool> OfferDiscordNoticesAsync(ulong discord, DateTimeOffset now);

    /// <summary>
    /// All linked accounts of everybody who wants to hear about their standing after a round, main accounts first.
    /// </summary>
    Task<List<DiscordLinkInfo>> GetDiscordStandingListenersAsync(CancellationToken cancel = default);

    /// <summary>
    /// The Discord accounts to call <see cref="TakeEndedDiscordBansAsync"/> for: those that want to hear about it, and for which a
    /// server ban ended since the last look. For all others this was the look.
    /// </summary>
    Task<List<ulong>> FindEndedDiscordBansAsync(DateTimeOffset now);

    /// <summary>
    /// The server bans of one Discord account that ended since the last look, if it wants to hear about it. Each comes only once, and
    /// at most one for each game account. Nothing for a person who still has another server ban, and never a hidden ban.
    /// </summary>
    Task<List<EndedDiscordBan>> TakeEndedDiscordBansAsync(ulong discord, DateTimeOffset now);
}

public sealed partial class ServerDbManager
{
    public Task<HashSet<string>> GetDiscordRolePostsAsync(NetUserId player, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetDiscordRolePostsAsync(player, cancel));
    }

    public Task<List<string>> AddDiscordRolePostsAsync(NetUserId player, IReadOnlyCollection<string> keys, DateTimeOffset now)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddDiscordRolePostsAsync(player, keys, now));
    }

    public Task<DiscordNotices> GetDiscordNoticesAsync(ulong discord, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetDiscordNoticesAsync(discord, cancel));
    }

    public Task<DiscordNotices?> SetDiscordNoticesAsync(ulong discord, bool? standing, bool? banEnd, DateTimeOffset now)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetDiscordNoticesAsync(discord, standing, banEnd, now));
    }

    public Task<bool> OfferDiscordNoticesAsync(ulong discord, DateTimeOffset now)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.OfferDiscordNoticesAsync(discord, now));
    }

    public Task<List<DiscordLinkInfo>> GetDiscordStandingListenersAsync(CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetDiscordStandingListenersAsync(cancel));
    }

    public Task<List<ulong>> FindEndedDiscordBansAsync(DateTimeOffset now)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.FindEndedDiscordBansAsync(now));
    }

    public Task<List<EndedDiscordBan>> TakeEndedDiscordBansAsync(ulong discord, DateTimeOffset now)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.TakeEndedDiscordBansAsync(discord, now));
    }
}
