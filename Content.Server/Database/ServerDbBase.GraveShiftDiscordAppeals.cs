// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

// GraveShift: appeals against bans. What each method does is described in IServerDbManager.
public abstract partial class ServerDbBase
{
    private static readonly TimeSpan BanAppealDay = TimeSpan.FromDays(1);

    /// <summary>
    /// Only this server writes appeals, so this is enough to count and write in one step. Take it before the database.
    /// </summary>
    private readonly SemaphoreSlim _addingBanAppeal = new(1, 1);

    #region Reading

    public async Task<BanAppealInfo?> GetBanAppealAsync(int id, CancellationToken cancel)
    {
        return (await ReadBanAppeals(a => a.Id == id, cancel)).SingleOrDefault();
    }

    public async Task<BanAppealInfo?> GetBanAppealByThreadAsync(ulong guild, ulong thread, CancellationToken cancel)
    {
        return (await ReadBanAppeals(a => a.GuildId == guild && (a.ForumThreadId == thread || a.StaffThreadId == thread), cancel)).FirstOrDefault();
    }

    public Task<List<BanAppealInfo>> GetBanAppealsAsync(IReadOnlyCollection<int> bans, CancellationToken cancel)
    {
        return ReadBanAppeals(a => bans.Contains(a.BanId), cancel);
    }

    public Task<List<BanAppealInfo>> GetBanAppealsOfAsync(ulong discord, CancellationToken cancel)
    {
        return ReadBanAppeals(a => a.DiscordId == discord, cancel);
    }

    public async Task<List<BanAppealInfo>> GetUnfinishedBanAppealsAsync(ulong guild, CancellationToken cancel)
    {
        var appeals = await ReadBanAppeals(a => a.GuildId == guild && a.FinishedAt == null, cancel);
        appeals.Reverse();
        return appeals;
    }

    private async Task<List<BanAppealInfo>> ReadBanAppeals(Expression<Func<BanAppeal, bool>> which, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        var rows = await db.DbContext.BanAppeal
            .AsNoTracking()
            .Where(which)
            .OrderByDescending(a => a.Id)
            .ToListAsync(cancel);
        return rows.Select(ReadBanAppeal).ToList();
    }

    private BanAppealInfo ReadBanAppeal(BanAppeal row)
    {
        return new BanAppealInfo(row.Id,
            row.BanId,
            row.ByConnection,
            new NetUserId(row.PlayerUserId),
            row.PlayerName,
            row.DiscordId,
            row.GuildId)
        {
            WhatHappened = row.WhatHappened,
            WhyLift = row.WhyLift,
            WhatChanges = row.WhatChanges,
            OtherAccounts = row.OtherAccounts,
            CreatedAt = ReadTime(row.CreatedAt),
            WaitForRound = row.WaitForRound,
            ForumThread = row.ForumThreadId,
            StaffMessage = row.StaffMessageId,
            StaffThread = row.StaffThreadId,
            PublicReason = row.PublicReason,
            PostRemoved = row.PostRemoved,
            Status = row.Status,
            DecidedAt = ReadTime(row.DecidedAt),
            DecidedBy = ReadUser(row.DecidedBy),
            DecisionReason = row.DecisionReason,
            OldExpiration = ReadTime(row.OldExpiration),
            NewExpiration = ReadTime(row.NewExpiration),
            AppliedAt = ReadTime(row.AppliedAt),
            RetryAt = ReadTime(row.RetryAt),
            NeverAgain = row.NeverAgain,
            AllowedAt = ReadTime(row.AllowedAt),
            AllowedBy = ReadUser(row.AllowedBy),
            AllowedReason = row.AllowedReason,
            FinishedAt = ReadTime(row.FinishedAt),
        };
    }

    #endregion

    public async Task<AddBanAppealResult> AddBanAppealAsync(NewBanAppeal appeal, int perDay, DateTimeOffset now)
    {
        await _addingBanAppeal.WaitAsync();
        try
        {
            await using var db = await GetDb();
            return await AddBanAppeal(db.DbContext, appeal, perDay, now);
        }
        finally
        {
            _addingBanAppeal.Release();
        }
    }

    private async Task<AddBanAppealResult> AddBanAppeal(ServerDbContext context, NewBanAppeal appeal, int perDay, DateTimeOffset now)
    {
        // Bans go by the real time, not by the clock of the bot, which tests can move.
        var real = DateTime.UtcNow;
        var player = appeal.Player.UserId;
        var ban = await context.Ban
            .Where(b => b.Id == appeal.Ban && b.Unban == null && (b.ExpirationTime == null || b.ExpirationTime > real))
            .Select(b => new { Named = b.Players!.Any(p => p.UserId == player) })
            .SingleOrDefaultAsync();
        if (ban == null)
            return new AddBanAppealResult(AddBanAppealStatus.BanOver);

        var newest = await context.BanAppeal
            .AsNoTracking()
            .Where(a => a.BanId == appeal.Ban && a.ByConnection == !ban.Named)
            .OrderByDescending(a => a.Id)
            .FirstOrDefaultAsync();
        if (newest != null)
        {
            var last = ReadBanAppeal(newest);
            if (last.IsOpen)
                return new AddBanAppealResult(AddBanAppealStatus.AlreadyOpen);
            if (last.IsLast)
                return new AddBanAppealResult(AddBanAppealStatus.NeverAgain);
            if (last.NextAt > now)
                return new AddBanAppealResult(AddBanAppealStatus.TooSoon, NextAt: last.NextAt);
        }

        // The oldest of the last ones that fill the limit.
        var since = (now - BanAppealDay).UtcDateTime;
        var oldest = await context.BanAppeal
            .Where(a => a.DiscordId == appeal.Discord && a.CreatedAt > since)
            .OrderByDescending(a => a.CreatedAt)
            .Skip(Math.Max(perDay, 1) - 1)
            .Select(a => (DateTime?) a.CreatedAt)
            .FirstOrDefaultAsync();
        if (ReadTime(oldest) is { } first)
            return new AddBanAppealResult(AddBanAppealStatus.TooMany, NextAt: first + BanAppealDay);

        var row = new BanAppeal
        {
            BanId = appeal.Ban,
            ByConnection = !ban.Named,
            PlayerUserId = player,
            PlayerName = appeal.PlayerName,
            DiscordId = appeal.Discord,
            GuildId = appeal.Guild,
            WhatHappened = appeal.WhatHappened,
            WhyLift = appeal.WhyLift,
            WhatChanges = appeal.WhatChanges,
            OtherAccounts = appeal.OtherAccounts,
            CreatedAt = now.UtcDateTime,
            WaitForRound = appeal.WaitForRound,
        };
        context.BanAppeal.Add(row);
        await context.SaveChangesAsync();
        return new AddBanAppealResult(AddBanAppealStatus.Added, ReadBanAppeal(row));
    }

    #region Posts

    public async Task<bool> SetBanAppealPlaceAsync(int id, BanAppealPlace place, ulong? number)
    {
        await using var db = await GetDb();
        var row = db.DbContext.BanAppeal.Where(a => a.Id == id);
        return await (place switch
        {
            BanAppealPlace.ForumThread => row.ExecuteUpdateAsync(set => set.SetProperty(a => a.ForumThreadId, number)),
            BanAppealPlace.StaffMessage => row.ExecuteUpdateAsync(set => set.SetProperty(a => a.StaffMessageId, number)),
            BanAppealPlace.StaffThread => row.ExecuteUpdateAsync(set => set.SetProperty(a => a.StaffThreadId, number)),
            _ => throw new ArgumentOutOfRangeException(nameof(place), place, null),
        }) > 0;
    }

    public async Task<bool> SetBanAppealPublicReasonAsync(int id, string reason)
    {
        await using var db = await GetDb();
        return await db.DbContext.BanAppeal
            .Where(a => a.Id == id && !a.ByConnection && !a.PostRemoved)
            .ExecuteUpdateAsync(set => set
                .SetProperty(a => a.PublicReason, reason)
                .SetProperty(a => a.FinishedAt, (DateTime?) null)) > 0;
    }

    public async Task<bool> RemoveBanAppealPostsAsync(ulong discord)
    {
        await using var db = await GetDb();
        return await db.DbContext.BanAppeal
            .Where(a => a.DiscordId == discord && !a.ByConnection && !a.PostRemoved)
            .ExecuteUpdateAsync(set => set
                .SetProperty(a => a.PostRemoved, true)
                .SetProperty(a => a.FinishedAt, (DateTime?) null)) > 0;
    }

    public async Task<int> TakeOverBanAppealsAsync(ulong guild)
    {
        await using var db = await GetDb();
        return await db.DbContext.BanAppeal
            .Where(a => a.GuildId != guild && (a.Status == BanAppealStatus.Open || a.AppliedAt == null))
            .ExecuteUpdateAsync(set => set
                .SetProperty(a => a.GuildId, guild)
                .SetProperty(a => a.ForumThreadId, (ulong?) null)
                .SetProperty(a => a.StaffMessageId, (ulong?) null)
                .SetProperty(a => a.StaffThreadId, (ulong?) null));
    }

    public async Task<bool> FinishBanAppealAsync(int id, DateTimeOffset now)
    {
        await using var db = await GetDb();
        var context = db.DbContext;
        await using var transaction = await context.Database.BeginTransactionAsync();
        var time = now.UtcDateTime;
        var finished = await context.BanAppeal
            .Where(a => a.Id == id
                        && a.Status != BanAppealStatus.Open
                        && a.AppliedAt != null
                        && (!a.PostRemoved || a.ForumThreadId == null))
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.FinishedAt, time)) > 0;
        if (!finished)
            return false;

        await context.BanAppeal
            .Where(a => a.Id == id && a.PostRemoved)
            .ExecuteUpdateAsync(set => set
                .SetProperty(a => a.WhatHappened, string.Empty)
                .SetProperty(a => a.WhyLift, string.Empty)
                .SetProperty(a => a.WhatChanges, string.Empty)
                .SetProperty(a => a.OtherAccounts, string.Empty));
        await transaction.CommitAsync();
        return true;
    }

    /// <summary>
    /// Takes a person's number out of all their appeals. The heartbeat of the bot then deletes the public posts, and in the end the
    /// answers go too. The appeals themselves stay, because the waiting time belongs to the ban.
    /// </summary>
    /// <returns>Whether there were any.</returns>
    private static async Task<bool> EraseBanAppeals(ServerDbContext context, ulong discord)
    {
        return await context.BanAppeal
            .Where(a => a.DiscordId == discord)
            .ExecuteUpdateAsync(set => set
                .SetProperty(a => a.DiscordId, (ulong?) null)
                .SetProperty(a => a.PostRemoved, true)
                .SetProperty(a => a.FinishedAt, (DateTime?) null)) > 0;
    }

    #endregion

    #region Decisions

    public async Task<bool> DecideBanAppealAsync(int id, BanAppealDecision decision, DateTimeOffset now)
    {
        if (decision.Status == BanAppealStatus.Open || decision.Status == BanAppealStatus.Shortened != (decision.NewExpiration != null))
            throw new ArgumentException("This is no decision.", nameof(decision));

        await using var db = await GetDb();
        var time = now.UtcDateTime;
        DateTime? applied = decision.Status is BanAppealStatus.Accepted or BanAppealStatus.Shortened ? null : time;
        var by = decision.By?.UserId;
        var oldEnd = decision.OldExpiration?.UtcDateTime;
        var newEnd = decision.NewExpiration?.UtcDateTime;
        var retry = decision.RetryAt?.UtcDateTime;
        return await db.DbContext.BanAppeal
            .Where(a => a.Id == id && a.Status == BanAppealStatus.Open)
            .ExecuteUpdateAsync(set => set
                .SetProperty(a => a.Status, decision.Status)
                .SetProperty(a => a.DecidedAt, time)
                .SetProperty(a => a.DecidedBy, by)
                .SetProperty(a => a.DecisionReason, decision.Reason)
                .SetProperty(a => a.OldExpiration, oldEnd)
                .SetProperty(a => a.NewExpiration, newEnd)
                .SetProperty(a => a.AppliedAt, applied)
                .SetProperty(a => a.RetryAt, retry)
                .SetProperty(a => a.NeverAgain, decision.NeverAgain)) > 0;
    }

    public async Task SetBanAppealAppliedAsync(int id, DateTimeOffset now)
    {
        await using var db = await GetDb();
        var time = now.UtcDateTime;
        await db.DbContext.BanAppeal
            .Where(a => a.Id == id && a.Status != BanAppealStatus.Open && a.AppliedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.AppliedAt, time));
    }

    public async Task<bool> AllowBanAppealAsync(int id, NetUserId by, string reason, DateTimeOffset now)
    {
        await using var db = await GetDb();
        var appeals = db.DbContext.BanAppeal;
        var time = now.UtcDateTime;
        return await appeals
            .Where(a => a.Id == id
                        && a.Status != BanAppealStatus.Open
                        && a.AllowedAt == null
                        && (a.NeverAgain || a.RetryAt > time)
                        && !appeals.Any(n => n.BanId == a.BanId && n.ByConnection == a.ByConnection && n.Id > a.Id))
            .ExecuteUpdateAsync(set => set
                .SetProperty(a => a.AllowedAt, time)
                .SetProperty(a => a.AllowedBy, by.UserId)
                .SetProperty(a => a.AllowedReason, reason)
                .SetProperty(a => a.FinishedAt, (DateTime?) null)) > 0;
    }

    #endregion
}
