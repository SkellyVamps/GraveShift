// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server.Database;
using Content.Shared.Database;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.Merits;

// An overturn by an antagonist officer is taken back at round end, under the same setting as the changes an
// antagonist made (MeritCVars.AntagGiven): with "deductions" an overturned award counts again, with "all" an
// overturned deduction too. The overturn's own history line is then marked undone.
public sealed partial class MeritSystem
{
    // The overturns of this round made by antagonists, each with the decision it reversed. Round state.
    private readonly List<(StandingChange Overturn, StandingChange Decision)> _antagOverturns = new();

    /// <summary>
    /// Whether an overturn is to be taken back because an antagonist made it.
    /// </summary>
    private bool RestoresAtRoundEnd(StandingChange overturn, StandingChange decision)
    {
        if (!overturn.AuthorAntag || overturn.Status != (int) StandingChangeStatus.Applied)
            return false;

        return _cfg.GetCVar(MeritCVars.AntagGiven) switch
        {
            "all" => true,
            "deductions" => decision.Amount > 0,
            _ => false,
        };
    }

    private async Task RememberAntagOverturn(StandingChange overturn, StandingChange decision, int generation)
    {
        if (generation == _generation)
            _antagOverturns.Add((overturn, decision));

        // The round's undo has run already: an overturn that finished after it is judged at once.
        if (UndoneRound == overturn.RoundId && RestoresAtRoundEnd(overturn, decision))
            await Restore(overturn, decision);
    }

    /// <returns>The database work of every overturn that is taken back.</returns>
    private List<Task> RestoreOverturned()
    {
        var due = _antagOverturns.ToLookup(pair => RestoresAtRoundEnd(pair.Overturn, pair.Decision));

        // The calls run up to their first wait here, so every status is set in memory on return.
        var work = due[true].Select(Task (pair) => Restore(pair.Overturn, pair.Decision)).ToList();

        // An overturn that stands has been judged: its mark goes, so no later round start judges it again.
        // One whose restore is under way or has failed no longer reads as applied; its mark stays for a retry.
        var kept = due[false]
            .Where(pair => pair.Overturn.AuthorAntag && pair.Overturn.Status == (int) StandingChangeStatus.Applied)
            .Select(pair => pair.Overturn.Id)
            .ToArray();
        if (kept.Length > 0)
            work.Add(_manager.ClearMarks(kept));

        return work;
    }

    /// <summary>
    /// Takes one overturn back. The decision counts again, unless it is to be undone on its own account
    /// (its receiver is an antagonist, say). Statuses are set in memory before the first wait.
    /// </summary>
    /// <returns>False if the database failed.</returns>
    private async Task<bool> Restore(StandingChange overturn, StandingChange decision)
    {
        var status = ShouldUndo(decision) ? StandingChangeStatus.Undone : StandingChangeStatus.Applied;
        decision.Status = (int) status;
        overturn.Status = (int) StandingChangeStatus.Undone;

        try
        {
            var receiver = new NetUserId(decision.ReceiverUserId);
            var restored = await _manager.SetStatus(receiver, new[] { decision.Id }, status, StandingChangeStatus.Overturned);

            // The mark on the overturn stays when this failed, so a later round start tries again.
            if (restored == null)
            {
                _failedUndos.Add(overturn.RoundId);
                return false;
            }

            // A decision that counts again owes no undo: its marks go.
            if (status == StandingChangeStatus.Applied && (decision.Antag || decision.AuthorAntag))
                await _manager.ClearMarks(new[] { decision.Id });

            var closed = await _manager.SetStatus(receiver, new[] { overturn.Id }, StandingChangeStatus.Undone, StandingChangeStatus.Applied);

            AdminLog(LogImpact.Low,
                $"Antagonist undo: the overturn (entry {overturn.Id}) of the decision for {PlayerName(receiver)} (entry {decision.Id}) is taken back");

            if (_player.TryGetSessionById(receiver, out var session))
                SendState(session);

            // The points are right by now, only the line of the overturn may still be open.
            return closed != null;
        }
        catch (Exception e)
        {
            Log.Error($"Could not take back the overturn of an antagonist: {e}");
            _failedUndos.Add(overturn.RoundId);
            return false;
        }
    }

    /// <summary>
    /// Takes back what a crashed round left overturned by an antagonist.
    /// </summary>
    /// <returns>The ids of the overturn lines that were due, whose marks the caller leaves alone, and whether all of them worked.</returns>
    private async Task<(HashSet<int> Due, bool Worked)> RestoreStaleOverturns(IReadOnlyList<StandingChange> stale)
    {
        var due = new HashSet<int>();
        var worked = true;
        foreach (var overturn in stale.Where(row => row.Kind == (int) StandingChangeKind.Overturn))
        {
            if (overturn.RelatedId is not { } related
                || await _manager.GetEntry(related) is not { } decision
                || !RestoresAtRoundEnd(overturn, decision))
                continue;

            due.Add(overturn.Id);
            worked &= await Restore(overturn, decision);
        }

        return (due, worked);
    }
}
