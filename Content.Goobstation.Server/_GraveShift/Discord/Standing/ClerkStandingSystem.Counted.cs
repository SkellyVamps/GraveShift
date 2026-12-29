// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Shared.GameTicking;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.Discord.Standing;

// The points that may be shown to others at any time, also while a round is running.
public sealed partial class ClerkStandingSystem
{
    /// <summary>
    /// Rounds that have begun and whose points can still change.
    /// </summary>
    private readonly HashSet<int> _uncounted = new();

    /// <summary>
    /// The points of an account in each tracked department, from rounds that are over and settled only.
    /// </summary>
    /// <remarks>
    /// The counters in the database move during a round, so this adds up the history without the rounds that are not settled. The result is
    /// the same whether a round is running or not, and nobody is refused, so neither says anything about the round. Corrections that staff
    /// make are part of the round in which, or before which, they make them.
    /// </remarks>
    public async Task<Dictionary<string, int>> GetCountedStanding(NetUserId account)
    {
        // The rounds are fixed before the database is asked. A round that begins meanwhile is a later one, and so left out.
        var changes = await _db.GetSettledStandingChangesAsync(account, LastCountedRound());
        var points = changes
            .GroupBy(change => change.Department)
            .ToDictionary(department => department.Key,
                department => StandingMath.Replay(
                    department.Select(change => new StandingRow(change.Amount, change.SetValue, StandingChangeStatus.Applied)).ToList(),
                    _records.Max));
        return _records.Tracked(points);
    }

    /// <summary>
    /// All rounds up to this one are over, and what antagonists got in them is taken back. If that failed, the database still knows it.
    /// </summary>
    private int LastCountedRound()
    {
        var round = _ticker.RoundId;
        if (round == 0)
            return int.MaxValue; // This server has not had a lobby yet.

        // With the number of a new lobby, the service record has begun to settle all earlier rounds, also after a restart in the middle.
        // The word that it is done does not come after a fault.
        if (!_merits.IsSettling)
            _uncounted.RemoveWhere(uncounted => uncounted < round);

        var last = _ticker.RunLevel == GameRunLevel.PostRound ? round : round - 1;
        return _uncounted.Count == 0 ? last : Math.Min(last, _uncounted.Min() - 1);
    }
}
