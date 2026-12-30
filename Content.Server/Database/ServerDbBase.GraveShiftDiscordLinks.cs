// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared.Database;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

// GraveShift: links between Discord and game accounts. What each method does is described in IServerDbManager.
//
// Every change happens in one transaction that first locks the row of the Discord account, so that two changes for the same person
// always come one after the other and each sees what the other did. Then, if needed, it locks the row of the player. Keep that order:
// the other way round two changes could wait for each other. Leaving a method before the commit undoes everything.
public abstract partial class ServerDbBase
{
    /// <summary>
    /// How often a row of the bot is stored again after another writer made it first.
    /// </summary>
    private const int DiscordRetries = 1;

    #region Reading links

    public async Task<DiscordLinkInfo?> GetDiscordLinkAsync(NetUserId player, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        return (await ReadDiscordLinks(db.DbContext, l => l.PlayerId == player.UserId, cancel)).SingleOrDefault();
    }

    public async Task<DiscordLinkInfo?> GetMainDiscordLinkAsync(ulong discord, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        return (await ReadDiscordLinks(db.DbContext, l => l.DiscordId == discord && l.IsMain, cancel)).SingleOrDefault();
    }

    public async Task<List<DiscordLinkInfo>> GetDiscordLinksAsync(ulong discord, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        return await ReadDiscordLinks(db.DbContext, l => l.DiscordId == discord, cancel);
    }

    public async Task<List<ulong>> GetLinkedDiscordsAsync(CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.RMCLinkedAccounts
            .Where(l => l.IsMain)
            .Select(l => l.DiscordId)
            .ToListAsync(cancel);
    }

    public async Task<List<DiscordLinkHistory>> GetDiscordLinkHistoryAsync(ulong discord, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        return await ReadDiscordLinkHistory(db.DbContext, l => l.DiscordId == discord, cancel);
    }

    public async Task<List<DiscordLinkHistory>> GetDiscordLinkHistoryAsync(NetUserId player, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        return await ReadDiscordLinkHistory(db.DbContext, l => l.PlayerId == player.UserId, cancel);
    }

    private async Task<List<DiscordLinkInfo>> ReadDiscordLinks(
        ServerDbContext context,
        Expression<Func<RMCLinkedAccount, bool>> which,
        CancellationToken cancel = default)
    {
        var rows = await context.RMCLinkedAccounts
            .AsNoTracking()
            .Where(which)
            .OrderByDescending(l => l.IsMain)
            .ThenBy(l => l.LinkedAt)
            .ThenBy(l => l.PlayerId)
            .Select(l => new { Link = l, Name = l.Player.LastSeenUserName })
            .ToListAsync(cancel);

        return rows.Select(row => new DiscordLinkInfo(
                new NetUserId(row.Link.PlayerId),
                row.Name,
                row.Link.DiscordId,
                row.Link.IsMain,
                ReadTime(row.Link.LinkedAt),
                ReadUser(row.Link.LinkedBy),
                row.Link.Reason,
                ReadTime(row.Link.RightsConfirmedAt)) { OwnerTold = row.Link.OwnerTold })
            .ToList();
    }

    private async Task<List<DiscordLinkHistory>> ReadDiscordLinkHistory(
        ServerDbContext context,
        Expression<Func<RMCLinkedAccountLogs, bool>> which,
        CancellationToken cancel)
    {
        var rows = await context.RMCLinkedAccountLogs
            .AsNoTracking()
            .Where(which)
            .OrderByDescending(l => l.At)
            .ThenByDescending(l => l.Id)
            .Select(l => new { Link = l, Name = l.Player.LastSeenUserName })
            .ToListAsync(cancel);

        return rows.Select(row => new DiscordLinkHistory(
                new NetUserId(row.Link.PlayerId),
                row.Name,
                row.Link.DiscordId,
                ReadTime(row.Link.At),
                ReadUser(row.Link.AddedBy),
                row.Link.Reason,
                ReadTime(row.Link.UnlinkedAt),
                ReadUser(row.Link.UnlinkedBy),
                row.Link.WasMain) { UnlinkReason = row.Link.UnlinkReason })
            .ToList();
    }

    private DateTimeOffset ReadTime(DateTime time) => new(NormalizeDatabaseTime(time));

    private DateTimeOffset? ReadTime(DateTime? time) => time is { } value ? ReadTime(value) : null;

    private static NetUserId? ReadUser(Guid? user) => user is { } value ? new NetUserId(value) : null;

    #endregion

    #region Locks and steps of the changes below

    /// <summary>
    /// Locks the row of a Discord account until the transaction ends.
    /// </summary>
    /// <returns>False if there is no such row.</returns>
    private static async Task<bool> LockDiscord(ServerDbContext context, ulong discord)
    {
        // Writing the old value back changes nothing, but locks the row in both kinds of database.
        return await context.RMCDiscordAccounts
            .Where(d => d.Id == discord)
            .ExecuteUpdateAsync(set => set.SetProperty(d => d.EraseRequestedAt, d => d.EraseRequestedAt)) > 0;
    }

    /// <summary>
    /// The same, but makes the row if it is missing.
    /// </summary>
    private static async Task MakeAndLockDiscord(ServerDbContext context, ulong discord)
    {
        await context.Database.ExecuteSqlAsync($"""
            INSERT INTO rmc_discord_accounts (rmc_discord_accounts_id)
            VALUES ({discord})
            ON CONFLICT (rmc_discord_accounts_id) DO UPDATE
            SET rmc_discord_accounts_id = excluded.rmc_discord_accounts_id;
            """);
    }

    /// <summary>
    /// Locks the row of a player until the transaction ends.
    /// </summary>
    /// <returns>False if there is no such row.</returns>
    private static async Task<bool> LockPlayer(ServerDbContext context, Guid player)
    {
        return await context.Player
            .Where(p => p.UserId == player)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.ServerCurrency, p => p.ServerCurrency)) > 0;
    }

    /// <summary>
    /// Finds the link of a game account and locks its Discord account.
    /// </summary>
    private static async Task<RMCLinkedAccount?> LockLinkOf(ServerDbContext context, Guid player)
    {
        while (true)
        {
            var links = context.RMCLinkedAccounts.AsNoTracking().Where(l => l.PlayerId == player);
            if (await links.SingleOrDefaultAsync() is not { } found)
                return null;

            // While this waited for the lock, the account can have got another link or none.
            await LockDiscord(context, found.DiscordId);
            if (await links.SingleOrDefaultAsync(l => l.DiscordId == found.DiscordId) is { } link)
                return link;
        }
    }

    /// <summary>
    /// Stores a new link and its history.
    /// </summary>
    private static async Task StoreLink(ServerDbContext context, ulong discord, Guid player, bool main, Guid? staff, string? reason, DateTime now)
    {
        context.RMCLinkedAccounts.Add(new RMCLinkedAccount
        {
            PlayerId = player,
            DiscordId = discord,
            IsMain = main,
            LinkedAt = now,
            LinkedBy = staff,
            Reason = reason,
        });
        context.RMCLinkedAccountLogs.Add(new RMCLinkedAccountLogs
        {
            PlayerId = player,
            DiscordId = discord,
            At = now,
            AddedBy = staff,
            Reason = reason,
            WasMain = main,
        });
        await context.SaveChangesAsync();
    }

    /// <summary>
    /// Ends links and writes it into their history. Without a link left, the person also gets no private messages any more.
    /// </summary>
    /// <param name="player">Only the link of this account, or null for all links of the Discord account.</param>
    private static async Task EndLinks(ServerDbContext context, ulong discord, Guid? player, Guid? staff, string? reason, DateTime now)
    {
        await ForgetFirstRoles(context, discord, player);
        await context.RMCLinkedAccounts
            .Where(l => l.DiscordId == discord && (player == null || l.PlayerId == player))
            .ExecuteDeleteAsync();
        await context.RMCLinkedAccountLogs
            .Where(l => l.DiscordId == discord && (player == null || l.PlayerId == player) && l.UnlinkedAt == null)
            .ExecuteUpdateAsync(set => set
                .SetProperty(l => l.UnlinkedAt, now)
                .SetProperty(l => l.UnlinkedBy, staff)
                .SetProperty(l => l.UnlinkReason, reason));
        await StopNoticesWithoutLink(context, discord);
    }

    #endregion

    #region Changing links

    public async Task<RedeemLinkCodeResult> RedeemLinkCodeAsync(ulong discord, Guid code, TimeSpan maxAge, DateTimeOffset now)
    {
        await using var db = await GetDb();
        var context = db.DbContext;

        var found = await context.RMCLinkingCodes.AsNoTracking().FirstOrDefaultAsync(c => c.Code == code);
        if (found == null || ReadTime(found.CreationTime) + maxAge < now)
            return new RedeemLinkCodeResult(RedeemLinkCodeStatus.BadCode, null, null);

        var player = found.PlayerId;
        await using var transaction = await context.Database.BeginTransactionAsync();
        await MakeAndLockDiscord(context, discord);
        await LockPlayer(context, player);

        // Used up. If somebody else was faster, or the player has a newer code by now, there is nothing to delete.
        if (await context.RMCLinkingCodes.Where(c => c.PlayerId == player && c.Code == code).ExecuteDeleteAsync() == 0)
            return new RedeemLinkCodeResult(RedeemLinkCodeStatus.BadCode, null, null);

        var name = await context.Player.Where(p => p.UserId == player).Select(p => p.LastSeenUserName).SingleAsync();
        var status = RedeemLinkCodeStatus.Linked;
        if (await context.RMCLinkedAccounts.AsNoTracking().SingleOrDefaultAsync(l => l.PlayerId == player) is { } old)
            status = old.DiscordId == discord ? RedeemLinkCodeStatus.AlreadyYours : RedeemLinkCodeStatus.AlreadyTaken;
        else if (await context.RMCLinkedAccounts.AnyAsync(l => l.DiscordId == discord && l.IsMain))
            status = RedeemLinkCodeStatus.HasMainAccount;

        if (status == RedeemLinkCodeStatus.Linked)
        {
            await StoreLink(context, discord, player, true, null, null, now.UtcDateTime);
            await transaction.CommitAsync();
        }

        return new RedeemLinkCodeResult(status, new NetUserId(player), name);
    }

    public async Task<DiscordLinkRewardStatus> GetDiscordLinkRewardAsync(NetUserId player, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        var link = await db.DbContext.RMCLinkedAccounts.AsNoTracking().SingleOrDefaultAsync(l => l.PlayerId == player.UserId, cancel);
        return await FindRewardStatus(db.DbContext, link, cancel);
    }

    private static async Task<DiscordLinkRewardStatus> FindRewardStatus(ServerDbContext context, RMCLinkedAccount? link, CancellationToken cancel = default)
    {
        if (link is not { IsMain: true })
            return DiscordLinkRewardStatus.NotMain;

        var had = await context.LinkReward.AnyAsync(r => r.PlayerId == link.PlayerId || r.DiscordId == link.DiscordId, cancel);
        return had ? DiscordLinkRewardStatus.AlreadyHad : DiscordLinkRewardStatus.Open;
    }

    public async Task<DiscordLinkRewardStatus> GiveDiscordLinkRewardAsync(NetUserId player, int coins, DateTimeOffset now)
    {
        await using var db = await GetDb();
        var context = db.DbContext;
        await using var transaction = await context.Database.BeginTransactionAsync();

        var link = await LockLinkOf(context, player.UserId);
        var status = await FindRewardStatus(context, link);
        if (link == null || status != DiscordLinkRewardStatus.Open)
            return status;

        context.LinkReward.Add(new LinkReward
        {
            PlayerId = link.PlayerId,
            DiscordId = link.DiscordId,
            GivenAt = now.UtcDateTime,
        });
        await context.SaveChangesAsync();
        await context.Player
            .Where(p => p.UserId == link.PlayerId)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.ServerCurrency, p => p.ServerCurrency + coins));
        await transaction.CommitAsync();
        return DiscordLinkRewardStatus.Given;
    }

    public async Task<UnlinkDiscordResult> UnlinkDiscordAsync(ulong discord, TimeSpan wait, DateTimeOffset now)
    {
        await using var db = await GetDb();
        var context = db.DbContext;
        await using var transaction = await context.Database.BeginTransactionAsync();
        await LockDiscord(context, discord);

        var links = await ReadDiscordLinks(context, l => l.DiscordId == discord);
        if (links.Count == 0)
            return new UnlinkDiscordResult(UnlinkDiscordStatus.NotLinked, [], null);

        var last = await context.RMCLinkedAccountLogs
            .Where(l => l.DiscordId == discord && l.UnlinkedAt != null && l.UnlinkedBy == null)
            .MaxAsync(l => l.UnlinkedAt);
        if (ReadTime(last) + wait is { } allowed && allowed > now)
            return new UnlinkDiscordResult(UnlinkDiscordStatus.TooSoon, [], allowed);

        await EndLinks(context, discord, null, null, null, now.UtcDateTime);
        await transaction.CommitAsync();
        return new UnlinkDiscordResult(UnlinkDiscordStatus.Unlinked, links, null);
    }

    public async Task<ChangeDiscordLinkStatus> AddDiscordLinkAsync(ulong discord, NetUserId player, NetUserId staff, string reason, DateTimeOffset now)
    {
        await using var db = await GetDb();
        var context = db.DbContext;
        await using var transaction = await context.Database.BeginTransactionAsync();
        await MakeAndLockDiscord(context, discord);
        if (!await LockPlayer(context, player.UserId))
            return ChangeDiscordLinkStatus.UnknownPlayer;

        if (await context.RMCLinkedAccounts.AsNoTracking().SingleOrDefaultAsync(l => l.PlayerId == player.UserId) is { } old)
            return old.DiscordId == discord ? ChangeDiscordLinkStatus.NoChange : ChangeDiscordLinkStatus.AlreadyTaken;

        var main = !await context.RMCLinkedAccounts.AnyAsync(l => l.DiscordId == discord && l.IsMain);
        await StoreLink(context, discord, player.UserId, main, staff.UserId, reason, now.UtcDateTime);
        await transaction.CommitAsync();
        return main ? ChangeDiscordLinkStatus.DoneAsMain : ChangeDiscordLinkStatus.Done;
    }

    public async Task<ChangeDiscordLinkStatus> SetMainDiscordLinkAsync(ulong discord, NetUserId player)
    {
        await using var db = await GetDb();
        var context = db.DbContext;
        await using var transaction = await context.Database.BeginTransactionAsync();

        var link = await LockLinkOf(context, player.UserId);
        if (link == null || link.DiscordId != discord)
            return ChangeDiscordLinkStatus.NotLinked;
        if (link.IsMain)
            return ChangeDiscordLinkStatus.NoChange;

        // The old mark goes first: the database refuses two at any moment. Rights have to be confirmed for the new main account.
        await context.RMCLinkedAccounts
            .Where(l => l.DiscordId == discord)
            .ExecuteUpdateAsync(set => set
                .SetProperty(l => l.IsMain, false)
                .SetProperty(l => l.RightsConfirmedAt, (DateTime?) null));
        await context.RMCLinkedAccounts
            .Where(l => l.PlayerId == player.UserId)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.IsMain, true));
        await context.RMCLinkedAccountLogs
            .Where(l => l.DiscordId == discord && l.UnlinkedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.WasMain, l => l.PlayerId == player.UserId));
        await ForgetFirstRoles(context, discord, null);
        await transaction.CommitAsync();
        return ChangeDiscordLinkStatus.Done;
    }

    public async Task<ChangeDiscordLinkStatus> RemoveDiscordLinkAsync(NetUserId player, NetUserId staff, string reason, DateTimeOffset now)
    {
        await using var db = await GetDb();
        var context = db.DbContext;
        await using var transaction = await context.Database.BeginTransactionAsync();

        var link = await LockLinkOf(context, player.UserId);
        if (link == null)
            return ChangeDiscordLinkStatus.NotLinked;
        if (link.IsMain && await context.RMCLinkedAccounts.AnyAsync(l => l.DiscordId == link.DiscordId && l.PlayerId != link.PlayerId))
            return ChangeDiscordLinkStatus.OtherLinksLeft;

        await EndLinks(context, link.DiscordId, link.PlayerId, staff.UserId, reason, now.UtcDateTime);
        await transaction.CommitAsync();
        return ChangeDiscordLinkStatus.Done;
    }

    public async Task<bool> ConfirmDiscordRightsAsync(NetUserId player, ulong discord, DateTimeOffset now)
    {
        await using var db = await GetDb();
        var time = now.UtcDateTime;
        return await db.DbContext.RMCLinkedAccounts
            .Where(l => l.PlayerId == player.UserId && l.DiscordId == discord)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.RightsConfirmedAt, time)) > 0;
    }

    public async Task<List<DiscordLinkInfo>> EndDiscordLinksByOwnerAsync(NetUserId player, string reason, DateTimeOffset now)
    {
        await using var db = await GetDb();
        var context = db.DbContext;
        await using var transaction = await context.Database.BeginTransactionAsync();

        var link = await LockLinkOf(context, player.UserId);
        if (link is not { IsMain: true })
            return [];

        // With the name of the owner, since whoever has the Discord account did not do it and shall not have to wait because of it.
        var links = await ReadDiscordLinks(context, l => l.DiscordId == link.DiscordId);
        await EndLinks(context, link.DiscordId, null, player.UserId, reason, now.UtcDateTime);
        await transaction.CommitAsync();
        return links;
    }

    public async Task SetDiscordLinkToldAsync(NetUserId player, ulong discord)
    {
        await using var db = await GetDb();
        await db.DbContext.RMCLinkedAccounts
            .Where(l => l.PlayerId == player.UserId && l.DiscordId == discord)
            .ExecuteUpdateAsync(set => set.SetProperty(l => l.OwnerTold, true));
    }

    public async Task<EraseDiscordStatus> EraseDiscordDataAsync(ulong discord, DateTimeOffset now)
    {
        await using var db = await GetDb();
        var context = db.DbContext;
        await using var transaction = await context.Database.BeginTransactionAsync();
        if (!await LockDiscord(context, discord))
        {
            // Whoever appealed with a code from the ban screen was never linked.
            if (!await EraseBanAppeals(context, discord))
                return EraseDiscordStatus.NothingStored;

            await transaction.CommitAsync();
            return EraseDiscordStatus.Erased;
        }

        var time = now.UtcDateTime;
        var accounts = await context.RMCLinkedAccounts
            .Where(l => l.DiscordId == discord)
            .Select(l => l.PlayerId)
            .Union(context.RMCLinkedAccountLogs.Where(l => l.DiscordId == discord).Select(l => l.PlayerId))
            .ToListAsync();
        var banned = await context.Ban.AnyAsync(b => b.Type == BanType.Server
                                                     && b.Unban == null
                                                     && (b.ExpirationTime == null || b.ExpirationTime > time)
                                                     && b.Players!.Any(p => accounts.Contains(p.UserId)));
        if (banned)
        {
            // The date of the first request stays.
            await context.RMCDiscordAccounts
                .Where(d => d.Id == discord && d.EraseRequestedAt == null)
                .ExecuteUpdateAsync(set => set.SetProperty(d => d.EraseRequestedAt, time));
            await transaction.CommitAsync();
            return EraseDiscordStatus.AfterBan;
        }

        // The reward stays noted for the game account. Links, history and settings go together with the Discord account.
        // What staff did from Discord (gs_discord_action) stays too: it holds only game accounts, and is deleted after 30 days.
        await EraseBanAppeals(context, discord);
        await context.LinkReward
            .Where(r => r.DiscordId == discord)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.DiscordId, (ulong?) null));
        await context.DiscordRolePost
            .Where(p => accounts.Contains(p.PlayerId))
            .ExecuteDeleteAsync();

        // Patron levels that the bot gave, with all that was chosen for them. An account can belong to somebody else on Discord by now.
        await context.RMCPatrons
            .Where(p => p.FromDiscord
                        && accounts.Contains(p.PlayerId)
                        && !context.RMCLinkedAccounts.Any(l => l.PlayerId == p.PlayerId && l.DiscordId != discord))
            .ExecuteDeleteAsync();
        await context.RMCDiscordAccounts
            .Where(d => d.Id == discord)
            .ExecuteDeleteAsync();
        await transaction.CommitAsync();
        return EraseDiscordStatus.Erased;
    }

    public async Task<List<ulong>> GetWaitingDiscordErasuresAsync(CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.RMCDiscordAccounts
            .Where(d => d.EraseRequestedAt != null)
            .OrderBy(d => d.EraseRequestedAt)
            .Select(d => d.Id)
            .ToListAsync(cancel);
    }

    #endregion

    #region Roles and messages of the bot

    public async Task<Dictionary<string, ulong>> GetDiscordRolesAsync(ulong guild, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.DiscordRole
            .Where(r => r.GuildId == guild)
            .ToDictionaryAsync(r => r.Key, r => r.RoleId, cancel);
    }

    public async Task SetDiscordRoleAsync(ulong guild, string key, ulong? role)
    {
        await using var db = await GetDb();
        var context = db.DbContext;
        if (role is not { } id)
        {
            await context.DiscordRole.Where(r => r.GuildId == guild && r.Key == key).ExecuteDeleteAsync();
            return;
        }

        await StoreAgainIfOthersWereFirst(context, async () =>
        {
            var row = await context.DiscordRole.SingleOrDefaultAsync(r => r.GuildId == guild && r.Key == key);
            if (row == null)
            {
                row = new DiscordRole { GuildId = guild, Key = key };
                context.DiscordRole.Add(row);
            }

            row.RoleId = id;
        });
    }

    public async Task<DiscordMessageInfo?> GetDiscordMessageAsync(ulong guild, string kind, string key, CancellationToken cancel)
    {
        return (await ReadDiscordMessages(m => m.GuildId == guild && m.Kind == kind && m.Key == key, cancel)).SingleOrDefault();
    }

    public async Task<DiscordMessageInfo?> GetDiscordMessageByThreadAsync(ulong guild, ulong thread, CancellationToken cancel)
    {
        // The newest, if several rows name the same thread.
        return (await ReadDiscordMessages(m => m.GuildId == guild && m.ThreadId == thread, cancel)).LastOrDefault();
    }

    public async Task<List<DiscordMessageInfo>> GetOpenDiscordMessagesAsync(ulong guild, string kind, CancellationToken cancel)
    {
        const int open = (int) DiscordMessageState.Open;
        return await ReadDiscordMessages(m => m.GuildId == guild && m.Kind == kind && m.State == open, cancel);
    }

    public async Task<DiscordMessageInfo?> GetLatestDiscordMessageAsync(ulong guild, string kind, string keyStart, bool pinged, string? except, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        var row = await db.DbContext.DiscordBotMessage
            .AsNoTracking()
            .Where(m => m.GuildId == guild && m.Kind == kind && m.Key.StartsWith(keyStart) && (!pinged || m.Pinged) && (except == null || m.Key != except))
            .OrderByDescending(m => m.Id)
            .FirstOrDefaultAsync(cancel);

        return row == null ? null : MakeDiscordMessage(row);
    }

    public async Task SaveDiscordMessageAsync(DiscordMessageInfo message, DateTimeOffset now)
    {
        await using var db = await GetDb();
        var context = db.DbContext;
        await StoreAgainIfOthersWereFirst(context, async () =>
        {
            var row = await context.DiscordBotMessage
                .SingleOrDefaultAsync(m => m.GuildId == message.Guild && m.Kind == message.Kind && m.Key == message.Key);
            if (row == null)
            {
                row = new DiscordBotMessage
                {
                    GuildId = message.Guild,
                    Kind = message.Kind,
                    Key = message.Key,
                    CreatedAt = now.UtcDateTime,
                };
                context.DiscordBotMessage.Add(row);
            }

            row.ChannelId = message.Channel;
            row.MessageId = message.Message;
            row.ThreadId = message.Thread;
            row.RoundId = message.Round;
            row.State = (int) message.State;
            row.Pinged = message.Pinged;
            row.LastHandledId = message.LastHandled;
            row.UpdatedAt = now.UtcDateTime;
        });
    }

    /// <summary>
    /// The messages that fit, oldest first.
    /// </summary>
    private async Task<List<DiscordMessageInfo>> ReadDiscordMessages(Expression<Func<DiscordBotMessage, bool>> which, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        var rows = await db.DbContext.DiscordBotMessage
            .AsNoTracking()
            .Where(which)
            .OrderBy(m => m.Id)
            .ToListAsync(cancel);

        return rows.Select(MakeDiscordMessage).ToList();
    }

    private DiscordMessageInfo MakeDiscordMessage(DiscordBotMessage row)
    {
        return new DiscordMessageInfo(row.GuildId, row.Kind, row.Key)
        {
            Channel = row.ChannelId,
            Message = row.MessageId,
            Thread = row.ThreadId,
            Round = row.RoundId,
            State = (DiscordMessageState) row.State,
            Pinged = row.Pinged,
            LastHandled = row.LastHandledId,
            CreatedAt = ReadTime(row.CreatedAt),
            UpdatedAt = ReadTime(row.UpdatedAt),
        };
    }

    /// <summary>
    /// Reads and changes rows, and stores them. If another writer added the same row in between, it does so once more.
    /// </summary>
    private static async Task StoreAgainIfOthersWereFirst(ServerDbContext context, Func<Task> change)
    {
        for (var attempt = 0; ; attempt++)
        {
            await change();
            try
            {
                await context.SaveChangesAsync();
                return;
            }
            catch (DbUpdateException) when (attempt < DiscordRetries)
            {
                context.ChangeTracker.Clear();
            }
        }
    }

    #endregion
}
