// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading;
using System.Threading.Tasks;
using Robust.Shared.Network;

namespace Content.Server.Database;

// GraveShift: the service record ledger (merits and demerits).
public partial interface IServerDbManager
{
    Task<List<MeritEntry>> GetMeritEntriesAsync(NetUserId receiver, CancellationToken cancel = default);

    Task<List<MeritEntry>> GetMeritEntriesGivenAsync(NetUserId giver, DateTime since, CancellationToken cancel = default);

    Task<MeritEntry?> GetMeritEntryAsync(int id);

    Task<int?> AddMeritEntryAsync(MeritEntry entry);

    Task SettleMeritEntriesAsync(int roundId, IReadOnlyCollection<int> struckIds);

    Task<List<(int Id, int Status)>> FileStaleMeritEntriesAsync(int serverId, int currentRoundId);

    Task<bool> SetMeritEntryStatusAsync(int id, int status);

    Task<List<(Guid User, string Department, int Sum)>> GetMeritStandingSumsAsync(
        DateTime? demeritCutoff,
        CancellationToken cancel = default);

    Task<List<Guid>> GetMeritExamPassersAsync(CancellationToken cancel = default);

    Task<List<(Guid Giver, Guid Receiver, int Sum)>> GetMeritPairSumsAsync(
        DateTime since,
        int min,
        int take,
        CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<List<MeritEntry>> GetMeritEntriesAsync(NetUserId receiver, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetMeritEntriesAsync(receiver, cancel));
    }

    public Task<List<MeritEntry>> GetMeritEntriesGivenAsync(NetUserId giver, DateTime since, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetMeritEntriesGivenAsync(giver, since, cancel));
    }

    public Task<MeritEntry?> GetMeritEntryAsync(int id)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetMeritEntryAsync(id));
    }

    public Task<int?> AddMeritEntryAsync(MeritEntry entry)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddMeritEntryAsync(entry));
    }

    public Task SettleMeritEntriesAsync(int roundId, IReadOnlyCollection<int> struckIds)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SettleMeritEntriesAsync(roundId, struckIds));
    }

    public Task<List<(int Id, int Status)>> FileStaleMeritEntriesAsync(int serverId, int currentRoundId)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.FileStaleMeritEntriesAsync(serverId, currentRoundId));
    }

    public Task<bool> SetMeritEntryStatusAsync(int id, int status)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetMeritEntryStatusAsync(id, status));
    }

    public Task<List<(Guid User, string Department, int Sum)>> GetMeritStandingSumsAsync(
        DateTime? demeritCutoff,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetMeritStandingSumsAsync(demeritCutoff, cancel));
    }

    public Task<List<Guid>> GetMeritExamPassersAsync(CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetMeritExamPassersAsync(cancel));
    }

    public Task<List<(Guid Giver, Guid Receiver, int Sum)>> GetMeritPairSumsAsync(
        DateTime since,
        int min,
        int take,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetMeritPairSumsAsync(since, min, take, cancel));
    }
}
