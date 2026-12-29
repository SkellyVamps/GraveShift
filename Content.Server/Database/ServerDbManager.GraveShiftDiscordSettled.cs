// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading;
using System.Threading.Tasks;
using Robust.Shared.Network;

namespace Content.Server.Database;

// GraveShift: the standing points that the Discord bot may show to others while a round is running.
public partial interface IServerDbManager
{
    /// <summary>
    /// The changes that count for this account, the oldest first, without those of rounds that are not settled.
    /// </summary>
    /// <remarks>
    /// A round is left out as a whole, for everybody, as long as one change in it still has to be taken back because of an antagonist.
    /// That only happens after a crash or a fault of the database.
    /// </remarks>
    /// <param name="lastRound">Changes of later rounds are left out too.</param>
    Task<List<(string Department, int Amount, int? SetValue)>> GetSettledStandingChangesAsync(
        NetUserId player,
        int lastRound,
        CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<List<(string Department, int Amount, int? SetValue)>> GetSettledStandingChangesAsync(
        NetUserId player,
        int lastRound,
        CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetSettledStandingChangesAsync(player, lastRound, cancel));
    }
}
