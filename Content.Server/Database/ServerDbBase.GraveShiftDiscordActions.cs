// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

// GraveShift: what staff do from Discord. What each method does is described in IServerDbManager.
public abstract partial class ServerDbBase
{
    public async Task<DiscordActionTicket> TakeDiscordActionAsync(
        NetUserId staff,
        DiscordActionKind kind,
        NetUserId? target,
        IReadOnlyCollection<DiscordActionKind> together,
        int limit,
        TimeSpan window,
        DateTimeOffset now)
    {
        if (!together.Contains(kind))
            throw new ArgumentException($"{kind} must be among the kinds that are counted.", nameof(together));

        await using var db = await GetDb();
        var context = db.DbContext;
        await using var transaction = await context.Database.BeginTransactionAsync();

        // Whoever comes second waits here, and then counts the first one too.
        if (!await LockPlayer(context, staff.UserId))
            throw new InvalidOperationException($"There is no player {staff}.");

        if (await FindNextAction(context, staff, together, limit, window, now) is { } next)
            return new DiscordActionTicket(null, next);

        var action = new DiscordAction
        {
            StaffUserId = staff.UserId,
            Kind = kind,
            TargetUserId = target?.UserId,
            At = now.UtcDateTime,
        };
        context.DiscordAction.Add(action);
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        return new DiscordActionTicket(action.Id, null);
    }

    public async Task<DateTimeOffset?> GetNextDiscordActionAsync(
        NetUserId staff,
        IReadOnlyCollection<DiscordActionKind> together,
        int limit,
        TimeSpan window,
        DateTimeOffset now)
    {
        await using var db = await GetDb();
        return await FindNextAction(db.DbContext, staff, together, limit, window, now);
    }

    private async Task<DateTimeOffset?> FindNextAction(
        ServerDbContext context,
        NetUserId staff,
        IReadOnlyCollection<DiscordActionKind> together,
        int limit,
        TimeSpan window,
        DateTimeOffset now)
    {
        if (limit <= 0)
            return null;

        // The oldest of the last ones that fill the limit. The next one is possible when it no longer counts.
        var since = (now - window).UtcDateTime;
        var oldest = await context.DiscordAction
            .Where(a => a.StaffUserId == staff.UserId && a.At > since && together.Contains(a.Kind))
            .OrderByDescending(a => a.At)
            .Skip(limit - 1)
            .Select(a => (DateTime?) a.At)
            .FirstOrDefaultAsync();
        return ReadTime(oldest) + window;
    }

    public async Task RemoveDiscordActionAsync(int id)
    {
        await using var db = await GetDb();
        await db.DbContext.DiscordAction.Where(a => a.Id == id).ExecuteDeleteAsync();
    }

    public async Task<int> RemoveOldDiscordActionsAsync(DateTimeOffset before)
    {
        await using var db = await GetDb();
        var time = before.UtcDateTime;
        return await db.DbContext.DiscordAction.Where(a => a.At < time).ExecuteDeleteAsync();
    }
}
