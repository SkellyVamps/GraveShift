// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

// GraveShift: patron levels for roles on Discord. What each method does is described in IServerDbManager.
public abstract partial class ServerDbBase
{
    public async Task<List<DiscordPatronRow>> GetDiscordPatronsAsync(CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        var rows = await db.DbContext.RMCPatrons.AsNoTracking().ToListAsync(cancel);
        return rows.Select(ReadPatron).ToList();
    }

    public async Task<DiscordPatronRow?> GetDiscordPatronAsync(NetUserId player, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        var row = await db.DbContext.RMCPatrons.AsNoTracking().SingleOrDefaultAsync(p => p.PlayerId == player.UserId, cancel);
        return row == null ? null : ReadPatron(row);
    }

    private DiscordPatronRow ReadPatron(RMCPatron row)
    {
        return new DiscordPatronRow(new NetUserId(row.PlayerId),
            row.FromDiscord,
            new DiscordPatronState(row.TierId, ReadTime(row.RoleLostAt), ReadTime(row.EndedAt)));
    }

    public async Task<Dictionary<ulong, NetUserId>> GetMainDiscordAccountsAsync(CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        return await db.DbContext.RMCLinkedAccounts
            .Where(l => l.IsMain)
            .Select(l => new { l.DiscordId, l.PlayerId })
            .ToDictionaryAsync(l => l.DiscordId, l => new NetUserId(l.PlayerId), cancel);
    }

    public async Task<bool> SaveDiscordPatronAsync(NetUserId player, DiscordPatronState? expected, DiscordPatronState next)
    {
        await using var db = await GetDb();
        var patrons = db.DbContext.RMCPatrons;
        var lost = next.RoleLostAt?.UtcDateTime;
        var ended = next.EndedAt?.UtcDateTime;
        if (expected != null)
        {
            var oldLost = expected.RoleLostAt?.UtcDateTime;
            var oldEnded = expected.EndedAt?.UtcDateTime;

            // One statement, so that "patron:set" can't come in between.
            return await patrons
                .Where(p => p.PlayerId == player.UserId
                            && p.FromDiscord
                            && p.TierId == expected.Tier
                            && p.RoleLostAt == oldLost
                            && p.EndedAt == oldEnded)
                .ExecuteUpdateAsync(set => set
                    .SetProperty(p => p.TierId, next.Tier)
                    .SetProperty(p => p.RoleLostAt, lost)
                    .SetProperty(p => p.EndedAt, ended)) > 0;
        }

        if (await patrons.AnyAsync(p => p.PlayerId == player.UserId))
            return false;

        patrons.Add(new RMCPatron
        {
            PlayerId = player.UserId,
            TierId = next.Tier,
            FromDiscord = true,
            RoleLostAt = lost,
            EndedAt = ended,
        });
        try
        {
            await db.DbContext.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            // Somebody else was faster. Anything else is an error.
            if (await patrons.AsNoTracking().AnyAsync(p => p.PlayerId == player.UserId))
                return false;

            throw;
        }
    }
}
