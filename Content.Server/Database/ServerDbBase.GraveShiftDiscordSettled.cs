// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

// GraveShift: what the method does is described in IServerDbManager.
public abstract partial class ServerDbBase
{
    public async Task<List<(string Department, int Amount, int? SetValue)>> GetSettledStandingChangesAsync(
        NetUserId player,
        int lastRound,
        CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);
        var context = db.DbContext;

        // One query, so that no undo can come between the look at the marks and the look at the points.
        var rows = await context.StandingChange
            .AsNoTracking()
            .Where(e => e.ReceiverUserId == player.UserId
                        && e.RoundId <= lastRound
                        && e.Status == StandingApplied
                        && !context.StandingChange.Any(owed => owed.RoundId == e.RoundId
                                                               && owed.Status == StandingApplied
                                                               && (owed.Antag || owed.AuthorAntag)))
            .OrderBy(e => e.Id)
            .Select(e => new { e.Department, e.Amount, e.SetValue })
            .ToListAsync(cancel);

        return rows.Select(row => (row.Department, row.Amount, row.SetValue)).ToList();
    }
}
