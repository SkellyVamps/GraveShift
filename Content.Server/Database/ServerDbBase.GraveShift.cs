// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Goobstation.Shared._GraveShift.Merits;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

// GraveShift: queries of the service record ledger (merits and demerits).
public abstract partial class ServerDbBase
{
    private const int MeritPending = (int) MeritEntryStatus.Pending;
    private const int MeritFiled = (int) MeritEntryStatus.Filed;
    private const int MeritStruck = (int) MeritEntryStatus.Struck;
    private const int MeritFlagged = (int) MeritEntryStatus.Flagged;

    /// <summary>
    /// All rows a user received, newest first.
    /// </summary>
    public async Task<List<MeritEntry>> GetMeritEntriesAsync(NetUserId receiver, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);

        var list = await db.DbContext.MeritEntry
            .AsNoTracking()
            .Where(e => e.ReceiverUserId == receiver.UserId)
            .OrderByDescending(e => e.Id)
            .ToListAsync(cancel);

        NormalizeMeritEntries(list);
        return list;
    }

    /// <summary>
    /// The rows a user recorded for others since a time, newest first.
    /// </summary>
    public async Task<List<MeritEntry>> GetMeritEntriesGivenAsync(NetUserId giver, DateTime since, CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);

        var list = await db.DbContext.MeritEntry
            .AsNoTracking()
            .Where(e => e.GiverUserId == giver.UserId && e.IssuedAt >= since)
            .OrderByDescending(e => e.Id)
            .ToListAsync(cancel);

        NormalizeMeritEntries(list);
        return list;
    }

    public async Task<MeritEntry?> GetMeritEntryAsync(int id)
    {
        await using var db = await GetDb();

        var entry = await db.DbContext.MeritEntry
            .AsNoTracking()
            .SingleOrDefaultAsync(e => e.Id == id);

        if (entry != null)
            entry.IssuedAt = NormalizeDatabaseTime(entry.IssuedAt);

        return entry;
    }

    /// <summary>
    /// Stores a row and returns its id, or null when the receiver has no player row.
    /// </summary>
    public async Task<int?> AddMeritEntryAsync(MeritEntry entry)
    {
        await using var db = await GetDb();

        // Checked first on purpose: a failed insert is logged at Error level by Entity Framework itself.
        if (!await db.DbContext.Player.AnyAsync(p => p.UserId == entry.ReceiverUserId))
            return null;

        // The caller keeps its own object for its cache. A copy is stored, so the context never tracks the
        // caller's object.
        var row = new MeritEntry
        {
            ReceiverUserId = entry.ReceiverUserId,
            GiverUserId = entry.GiverUserId,
            Department = entry.Department,
            Amount = entry.Amount,
            Kind = entry.Kind,
            Status = entry.Status,
            ReasonId = entry.ReasonId,
            Note = entry.Note,
            GiverName = entry.GiverName,
            GiverJob = entry.GiverJob,
            ReceiverName = entry.ReceiverName,
            RoundId = entry.RoundId,
            IssuedAt = entry.IssuedAt,
        };

        db.DbContext.MeritEntry.Add(row);

        try
        {
            await db.DbContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Last resort only (the player row vanished in between).
            return null;
        }

        return row.Id;
    }

    /// <summary>
    /// Ends a round's open rows: the listed ids become struck, every other open row of the round filed.
    /// </summary>
    public async Task SettleMeritEntriesAsync(int roundId, IReadOnlyCollection<int> struckIds)
    {
        await using var db = await GetDb();

        if (struckIds.Count > 0)
        {
            var ids = struckIds.ToList();
            await db.DbContext.MeritEntry
                .Where(e => e.RoundId == roundId
                            && (e.Status == MeritPending || e.Status == MeritFlagged)
                            && ids.Contains(e.Id))
                .ExecuteUpdateAsync(set => set.SetProperty(e => e.Status, MeritStruck));
        }

        await db.DbContext.MeritEntry
            .Where(e => e.RoundId == roundId && (e.Status == MeritPending || e.Status == MeritFlagged))
            .ExecuteUpdateAsync(set => set.SetProperty(e => e.Status, MeritFiled));
    }

    /// <summary>
    /// Resolves what a crashed round of this server left open: pending rows become filed, flagged rows struck.
    /// Rows of other servers, of the current or a later round, and rows without a round row are left alone.
    /// </summary>
    /// <returns>The changed ids with their new status.</returns>
    public async Task<List<(int Id, int Status)>> FileStaleMeritEntriesAsync(int serverId, int currentRoundId)
    {
        await using var db = await GetDb();

        var stale = await db.DbContext.MeritEntry
            .AsNoTracking()
            .Where(e => (e.Status == MeritPending || e.Status == MeritFlagged)
                        && e.RoundId < currentRoundId
                        && db.DbContext.Round.Any(r => r.Id == e.RoundId && r.ServerId == serverId))
            .Select(e => new { e.Id, e.Status })
            .ToListAsync();

        var result = new List<(int Id, int Status)>(stale.Count);
        if (stale.Count == 0)
            return result;

        var struck = stale.Where(e => e.Status == MeritFlagged).Select(e => e.Id).ToList();
        var filed = stale.Where(e => e.Status == MeritPending).Select(e => e.Id).ToList();

        if (struck.Count > 0)
        {
            await db.DbContext.MeritEntry
                .Where(e => struck.Contains(e.Id) && e.Status == MeritFlagged)
                .ExecuteUpdateAsync(set => set.SetProperty(e => e.Status, MeritStruck));
        }

        if (filed.Count > 0)
        {
            await db.DbContext.MeritEntry
                .Where(e => filed.Contains(e.Id) && e.Status == MeritPending)
                .ExecuteUpdateAsync(set => set.SetProperty(e => e.Status, MeritFiled));
        }

        result.AddRange(struck.Select(id => (id, MeritStruck)));
        result.AddRange(filed.Select(id => (id, MeritFiled)));
        return result;
    }

    /// <summary>
    /// Sets the status of one row. False when there is no such row.
    /// </summary>
    public async Task<bool> SetMeritEntryStatusAsync(int id, int status)
    {
        await using var db = await GetDb();

        var updated = await db.DbContext.MeritEntry
            .Where(e => e.Id == id)
            .ExecuteUpdateAsync(set => set.SetProperty(e => e.Status, status));

        return updated > 0;
    }

    /// <summary>
    /// Filed standing per user and department, without the floor. Demerits issued before the cutoff are left
    /// out; with no cutoff every demerit counts.
    /// </summary>
    public async Task<List<(Guid User, string Department, int Sum)>> GetMeritStandingSumsAsync(
        DateTime? demeritCutoff,
        CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);

        const int award = (int) MeritEntryKind.Award;
        const int adminGrant = (int) MeritEntryKind.AdminGrant;
        const int audit = (int) MeritEntryKind.Audit;

        var query = db.DbContext.MeritEntry
            .AsNoTracking()
            .Where(e => e.Status == MeritFiled && (e.Kind == award || e.Kind == adminGrant || e.Kind == audit));

        if (demeritCutoff is { } cutoff)
            query = query.Where(e => e.Amount >= 0 || e.IssuedAt >= cutoff);

        var sums = await query
            .GroupBy(e => new { e.ReceiverUserId, e.Department })
            .Select(g => new { g.Key.ReceiverUserId, g.Key.Department, Sum = g.Sum(e => e.Amount) })
            .ToListAsync(cancel);

        return sums.Select(s => (s.ReceiverUserId, s.Department, s.Sum)).ToList();
    }

    /// <summary>
    /// The accounts that have passed the command exam: a filed exam row with the pass reason.
    /// </summary>
    public async Task<List<Guid>> GetMeritExamPassersAsync(CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);

        const int exam = (int) MeritEntryKind.Exam;

        return await db.DbContext.MeritEntry
            .AsNoTracking()
            .Where(e => e.Kind == exam && e.Status == MeritFiled && e.ReasonId == MeritMath.ExamPassedReason)
            .Select(e => e.ReceiverUserId)
            .Distinct()
            .ToListAsync(cancel);
    }

    /// <summary>
    /// Giver and receiver pairs with at least <paramref name="min"/> merit points since a time, largest first.
    /// Only ordinary awards that still count (not voided, not struck). There is no index for this: it reads
    /// every row since that time.
    /// </summary>
    public async Task<List<(Guid Giver, Guid Receiver, int Sum)>> GetMeritPairSumsAsync(
        DateTime since,
        int min,
        int take,
        CancellationToken cancel)
    {
        await using var db = await GetDb(cancel);

        const int award = (int) MeritEntryKind.Award;
        const int voided = (int) MeritEntryStatus.Voided;

        var sums = await db.DbContext.MeritEntry
            .AsNoTracking()
            .Where(e => e.Kind == award
                        && e.Amount > 0
                        && e.GiverUserId != null
                        && e.Status != voided
                        && e.Status != MeritStruck
                        && e.IssuedAt >= since)
            .GroupBy(e => new { e.GiverUserId, e.ReceiverUserId })
            .Select(g => new { g.Key.GiverUserId, g.Key.ReceiverUserId, Sum = g.Sum(e => e.Amount) })
            .Where(g => g.Sum >= min)
            .OrderByDescending(g => g.Sum)
            .Take(take)
            .ToListAsync(cancel);

        return sums.Select(s => (s.GiverUserId!.Value, s.ReceiverUserId, s.Sum)).ToList();
    }

    private void NormalizeMeritEntries(List<MeritEntry> entries)
    {
        foreach (var entry in entries)
        {
            entry.IssuedAt = NormalizeDatabaseTime(entry.IssuedAt);
        }
    }
}
