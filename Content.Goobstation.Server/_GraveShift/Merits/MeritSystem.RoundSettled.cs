// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading.Tasks;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.Merits;

// The signal that the points of a round are final. A round is undone at its end and again at the restart, and
// "restart now" has no end at all, so the first of the two calls gives the signal and the second one does not.
public sealed partial class MeritSystem
{
    /// <summary>
    /// The last round that was settled or is being settled, 0 when none.
    /// </summary>
    private int _settledRound;

    private int _settling;

    /// <summary>
    /// Rounds in which the points of an antagonist could not be taken back in the database.
    /// </summary>
    private readonly HashSet<int> _failedUndos = new();

    /// <summary>
    /// Raised once for each round, after what antagonists got has been taken back in the database: the number of the
    /// round, and what it moved for each account and department. It does not come if the database failed.
    /// </summary>
    public event Action<int, IReadOnlyDictionary<NetUserId, Dictionary<string, int>>>? RoundSettled;

    /// <summary>
    /// Whether the points of a round that is over may still change, because the antagonist undo is under way.
    /// </summary>
    public bool IsSettling => _settling > 0;

    private void SettleRound()
    {
        var roundId = _ticker.RoundId;
        _ = SettleRound(roundId, UndoForAntagonists());
    }

    private async Task SettleRound(int roundId, Task undo)
    {
        var first = roundId != 0 && roundId != _settledRound;
        if (first)
            _settledRound = roundId;

        _settling++;
        Dictionary<NetUserId, Dictionary<string, int>>? sums = null;
        try
        {
            await undo;

            // Also what was given or audited at the last moment and is still on its way, and its undo.
            await _manager.WaitForWrites();

            if (first)
                sums = await _manager.GetRoundSums(roundId);

            // The undo itself never throws. The sums and all counters still have those points in them.
            if (sums != null && _failedUndos.Contains(roundId))
            {
                sums = null;
                Log.Info($"Round {roundId} is not settled, because points of antagonists could not be taken back. That is tried again before the next round.");
            }
        }
        catch (Exception e)
        {
            Log.Error($"Could not settle the standing points of round {roundId}: {e}");
        }
        finally
        {
            _settling--;
        }

        if (sums == null)
            return;

        try
        {
            RoundSettled?.Invoke(roundId, sums);
        }
        catch (Exception e)
        {
            Log.Error($"Could not pass on that round {roundId} is settled: {e}");
        }
    }
}
