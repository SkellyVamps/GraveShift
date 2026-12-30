// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

// GraveShift: admin help between the game and the Discord bot. What each method does is described in IServerDbManager.
public abstract partial class ServerDbBase
{
    public async Task<bool> AddLateAhelpAnswerAsync(NetUserId player, LateAhelpAnswer answer, bool adminOnly)
    {
        if (adminOnly || answer.Sender == player)
            return false;

        await using var db = await GetDb();
        if (!await db.DbContext.Player.AnyAsync(p => p.UserId == player.UserId))
            return false;

        db.DbContext.AhelpPending.Add(new AhelpPending
        {
            PlayerUserId = player.UserId,
            SenderUserId = answer.Sender.UserId,
            SenderName = answer.Name,
            SenderTitle = answer.Title,
            SenderColor = answer.Color,
            FromDiscord = answer.FromDiscord,
            Message = answer.Text.Replace("\0", string.Empty), // PostgreSQL refuses it.
            SentAt = answer.SentAt.UtcDateTime,
            RoundId = answer.Round,
        });
        await db.DbContext.SaveChangesAsync();
        return true;
    }

    public async Task<List<LateAhelpAnswer>> GetLateAhelpAnswersAsync(NetUserId player, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        var rows = await db.DbContext.AhelpPending
            .AsNoTracking()
            .Where(a => a.PlayerUserId == player.UserId)
            .OrderBy(a => a.Id)
            .ToListAsync(cancel);

        return rows.Select(a => new LateAhelpAnswer(
                new NetUserId(a.SenderUserId),
                a.SenderName,
                a.SenderTitle,
                a.SenderColor,
                a.FromDiscord,
                a.Message,
                ReadTime(a.SentAt),
                a.RoundId) { Id = a.Id })
            .ToList();
    }

    public async Task DeleteLateAhelpAnswersAsync(IReadOnlyCollection<int> ids)
    {
        await using var db = await GetDb();
        await db.DbContext.AhelpPending.Where(a => ids.Contains(a.Id)).ExecuteDeleteAsync();
    }

    public async Task<int> AddAhelpOutboxAsync(AhelpOutboxLine line)
    {
        await using var db = await GetDb();
        var row = new AhelpOutbox
        {
            PlayerUserId = line.Player.UserId,
            ThreadKind = line.ThreadKind,
            Text = line.Text.Replace("\0", string.Empty),
            Unanswered = line.Unanswered,
            RoundId = line.Round,
            CreatedAt = line.CreatedAt.UtcDateTime,
        };
        db.DbContext.AhelpOutbox.Add(row);
        await db.DbContext.SaveChangesAsync();
        return row.Id;
    }

    public async Task<List<AhelpOutboxLine>> GetAhelpOutboxAsync(CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        var rows = await db.DbContext.AhelpOutbox
            .AsNoTracking()
            .OrderBy(l => l.Id)
            .ToListAsync(cancel);

        return rows.Select(l => new AhelpOutboxLine(
                new NetUserId(l.PlayerUserId),
                l.ThreadKind,
                l.Text,
                l.Unanswered,
                l.RoundId,
                ReadTime(l.CreatedAt)) { Id = l.Id })
            .ToList();
    }

    public async Task DeleteAhelpOutboxAsync(IReadOnlyCollection<int> ids)
    {
        await using var db = await GetDb();
        await db.DbContext.AhelpOutbox.Where(l => ids.Contains(l.Id)).ExecuteDeleteAsync();
    }

    public async Task<int> DeleteOldAhelpOutboxAsync(DateTimeOffset before)
    {
        var time = before.UtcDateTime;
        await using var db = await GetDb();
        return await db.DbContext.AhelpOutbox.Where(l => l.CreatedAt < time).ExecuteDeleteAsync();
    }
}
