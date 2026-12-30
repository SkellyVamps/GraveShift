// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared.Database;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

// GraveShift: roles for standing and private messages of the Discord bot. What each method does is described in IServerDbManager.
// Changes lock the row of the Discord account first, as in ServerDbBase.GraveShiftDiscordLinks.cs.
public abstract partial class ServerDbBase
{
    #region Roles

    public async Task<HashSet<string>> GetDiscordRolePostsAsync(NetUserId player, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.DiscordRolePost
            .Where(p => p.PlayerId == player.UserId)
            .Select(p => p.RoleKey)
            .ToHashSetAsync(cancel);
    }

    public async Task<List<string>> AddDiscordRolePostsAsync(NetUserId player, IReadOnlyCollection<string> keys, DateTimeOffset now)
    {
        await using var db = await GetDb();
        var context = db.DbContext;
        await using var transaction = await context.Database.BeginTransactionAsync();
        if (!await LockPlayer(context, player.UserId))
            return [];

        var known = await context.DiscordRolePost
            .Where(p => p.PlayerId == player.UserId)
            .Select(p => p.RoleKey)
            .ToListAsync();
        var added = keys.Distinct().Except(known).ToList();
        context.DiscordRolePost.AddRange(added.Select(key => new DiscordRolePost
        {
            PlayerId = player.UserId,
            RoleKey = key,
            PostedAt = now.UtcDateTime,
        }));
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        return added;
    }

    /// <summary>
    /// The roles that linked accounts have by the next look are old news again.
    /// </summary>
    /// <param name="player">Only this account, or null for all accounts of the Discord account.</param>
    private static async Task ForgetFirstRoles(ServerDbContext context, ulong discord, Guid? player)
    {
        await context.DiscordRolePost
            .Where(p => p.RoleKey == IServerDbManager.FirstDiscordRoles
                        && context.RMCLinkedAccounts.Any(l => l.DiscordId == discord
                                                              && l.PlayerId == p.PlayerId
                                                              && (player == null || l.PlayerId == player)))
            .ExecuteDeleteAsync();
    }

    #endregion

    #region Private messages

    public async Task<DiscordNotices> GetDiscordNoticesAsync(ulong discord, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        var row = await db.DbContext.DiscordSettings.AsNoTracking().SingleOrDefaultAsync(s => s.DiscordId == discord, cancel);
        return row == null ? DiscordNotices.None : MakeDiscordNotices(row);
    }

    private DiscordNotices MakeDiscordNotices(DiscordSettings row) => new(row.NotifyStanding, row.NotifyBanEnd, ReadTime(row.OfferedAt));

    public async Task<DiscordNotices?> SetDiscordNoticesAsync(ulong discord, bool? standing, bool? banEnd, DateTimeOffset now)
    {
        await using var db = await GetDb();
        var context = db.DbContext;
        await using var transaction = await context.Database.BeginTransactionAsync();
        if (await LockSettings(context, discord) is not { } row)
            return null;

        row.NotifyStanding = standing ?? row.NotifyStanding;
        if (banEnd is { } wanted && wanted != row.NotifyBanEnd)
        {
            row.NotifyBanEnd = wanted;
            row.BanEndCheckedAt = wanted ? now.UtcDateTime : null;
        }

        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        return MakeDiscordNotices(row);
    }

    public async Task<bool> OfferDiscordNoticesAsync(ulong discord, DateTimeOffset now)
    {
        await using var db = await GetDb();
        var context = db.DbContext;
        await using var transaction = await context.Database.BeginTransactionAsync();
        if (await LockSettings(context, discord) is not { OfferedAt: null } row)
            return false;

        row.OfferedAt = now.UtcDateTime;
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        return true;
    }

    /// <summary>
    /// Locks a Discord account until the transaction ends, and reads or makes its settings. Null if it has no link.
    /// </summary>
    private static async Task<DiscordSettings?> LockSettings(ServerDbContext context, ulong discord)
    {
        if (!await LockDiscord(context, discord) || !await context.RMCLinkedAccounts.AnyAsync(l => l.DiscordId == discord))
            return null;

        if (await context.DiscordSettings.SingleOrDefaultAsync(s => s.DiscordId == discord) is { } row)
            return row;

        row = new DiscordSettings { DiscordId = discord };
        context.DiscordSettings.Add(row);
        return row;
    }

    /// <summary>
    /// Whoever has no link any more gets no private messages. That they were offered once stays noted.
    /// </summary>
    private static async Task StopNoticesWithoutLink(ServerDbContext context, ulong discord)
    {
        await context.DiscordSettings
            .Where(s => s.DiscordId == discord && !context.RMCLinkedAccounts.Any(l => l.DiscordId == discord))
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.NotifyStanding, false)
                .SetProperty(s => s.NotifyBanEnd, false)
                .SetProperty(s => s.BanEndCheckedAt, (DateTime?) null));
    }

    public async Task<List<DiscordLinkInfo>> GetDiscordStandingListenersAsync(CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        var context = db.DbContext;
        return await ReadDiscordLinks(context, l => context.DiscordSettings.Any(s => s.DiscordId == l.DiscordId && s.NotifyStanding), cancel);
    }

    public async Task<List<ulong>> FindEndedDiscordBansAsync(DateTimeOffset now)
    {
        await using var db = await GetDb();
        var context = db.DbContext;
        var time = now.UtcDateTime;

        // Most of the time there is nobody. This only reads, so that the search does not hold up what else is written.
        var found = await context.DiscordSettings
            .Where(s => s.NotifyBanEnd
                        && context.RMCLinkedAccounts.Any(l => l.DiscordId == s.DiscordId
                            && context.Ban.Any(b => b.Type == BanType.Server
                                && !b.Hidden
                                && b.Players!.Any(p => p.UserId == l.PlayerId)
                                && (b.ExpirationTime > s.BanEndCheckedAt && b.ExpirationTime <= time
                                    || b.Unban!.UnbanTime > s.BanEndCheckedAt && b.Unban.UnbanTime <= time))))
            .Select(s => s.DiscordId)
            .ToListAsync();

        await context.DiscordSettings
            .Where(s => s.NotifyBanEnd && s.BanEndCheckedAt < time && !found.Contains(s.DiscordId))
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.BanEndCheckedAt, time));
        return found;
    }

    public async Task<List<EndedDiscordBan>> TakeEndedDiscordBansAsync(ulong discord, DateTimeOffset now)
    {
        await using var db = await GetDb();
        var context = db.DbContext;
        await using var transaction = await context.Database.BeginTransactionAsync();

        // Another server with this database, or the person themselves, can have been faster.
        await LockDiscord(context, discord);
        var time = now.UtcDateTime;
        if (await context.DiscordSettings.SingleOrDefaultAsync(s => s.DiscordId == discord) is not { NotifyBanEnd: true, BanEndCheckedAt: { } since } row
            || since >= time)
            return [];

        row.BanEndCheckedAt = time;
        var ended = await ReadEndedBans(context, discord, since, time);
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        return ended;
    }

    private async Task<List<EndedDiscordBan>> ReadEndedBans(ServerDbContext context, ulong discord, DateTime since, DateTime now)
    {
        var links = await ReadDiscordLinks(context, l => l.DiscordId == discord);
        var accounts = links.Select(l => l.Player.UserId).ToList();
        var bans = context.Ban.Where(b => b.Type == BanType.Server && b.Players!.Any(p => accounts.Contains(p.UserId)));

        if (await bans.AnyAsync(b => b.Unban == null && (b.ExpirationTime == null || b.ExpirationTime > now)))
            return [];

        var over = await bans
            .Where(b => !b.Hidden
                        && (b.ExpirationTime > since && b.ExpirationTime <= now
                            || b.Unban!.UnbanTime > since && b.Unban.UnbanTime <= now))
            .Select(b => new
            {
                b.Id,
                b.ExpirationTime,
                Lifted = b.Unban == null ? null : (DateTime?) b.Unban.UnbanTime,
                Players = b.Players!.Select(p => p.UserId).ToList(),
            })
            .ToListAsync();

        var ended = new List<EndedDiscordBan>();
        foreach (var link in links)
        {
            var last = over
                .Where(b => b.Players.Contains(link.Player.UserId))
                .Select(b =>
                {
                    // One that is lifted after its time was up had ended before.
                    var lifted = b.Lifted != null && (b.ExpirationTime == null || b.Lifted < b.ExpirationTime);
                    return (b.Id, Lifted: lifted, At: lifted ? b.Lifted!.Value : b.ExpirationTime!.Value);
                })
                .Where(b => b.At > since && b.At <= now)
                .OrderBy(b => b.At)
                .LastOrDefault();

            if (last != default)
                ended.Add(new EndedDiscordBan(discord, link.Player, link.PlayerName, last.Id, ReadTime(last.At), last.Lifted));
        }

        return ended;
    }

    #endregion
}
