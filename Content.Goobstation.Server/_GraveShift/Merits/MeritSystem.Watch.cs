// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Shared.Database;
using Content.Shared.Roles;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.Merits;

/// <summary>
/// What one giver has recorded in the running round, for <c>merits_stats</c>.
/// </summary>
public readonly record struct MeritGiverStats(string Player, string Job, int Merits, int Demerits, int People);

/// <summary>
/// The running round in numbers, for <c>merits_stats</c>. From memory only.
/// </summary>
public sealed record MeritRoundStats(
    int Entries,
    int Merits,
    int Demerits,
    int Givers,
    int Moves,
    int Views,
    int Viewers,
    List<MeritGiverStats> TopGivers);

// What admins get instead of the removed limits: alerts, the admin log, and the numbers of the running round.
// Nothing in this file refuses anything.
public sealed partial class MeritSystem
{
    private const int RecentLogLength = 200;
    private const int TopGiversShown = 5;

    // Round state, cleared on round restart.
    private readonly HashSet<(string Alert, NetUserId A, NetUserId B)> _alerted = new();
    private readonly List<string> _alerts = new();

    private readonly List<(LogImpact Impact, string Text)> _recentLog = new();

    /// <summary>
    /// The admin alerts raised this round, oldest first.
    /// </summary>
    public IReadOnlyList<string> AlertsThisRound => _alerts;

    /// <summary>
    /// The newest admin log lines this system wrote, oldest first. The admin log itself is the record; this
    /// copy exists because tests run with the admin log switched off.
    /// </summary>
    public IReadOnlyList<(LogImpact Impact, string Text)> RecentLog => _recentLog;

    private void ClearWatch()
    {
        _alerted.Clear();
        _alerts.Clear();
    }

    /// <summary>
    /// Writes one line to the admin log.
    /// </summary>
    private void AdminLog(LogImpact impact, string text)
    {
        _adminLog.Add(LogType.GraveShiftMerits, impact, $"{text}");

        _recentLog.Add((impact, text));
        if (_recentLog.Count > RecentLogLength)
            _recentLog.RemoveAt(0);
    }

    /// <summary>
    /// Tells the admins something once per round and key: a line in the admin log and an admin alert in chat.
    /// </summary>
    private void Alert(string key, NetUserId a, NetUserId b, string text)
    {
        if (!_alerted.Add((key, a, b)))
            return;

        text = "Service record: " + text;
        _alerts.Add(text);
        AdminLog(LogImpact.Medium, text);
        _chat.SendAdminAlert(text);
    }

    /// <summary>
    /// The points of one kind a connected giver has recorded for one account inside the watch window, this
    /// round included: ordinary awards that are not voided. Audit verdicts never count.
    /// </summary>
    private int PairWindowPoints(NetUserId giver, NetUserId receiver, bool demerit, int windowDays)
    {
        var since = DateTime.UtcNow - TimeSpan.FromDays(windowDays);
        var points = 0;
        foreach (var row in _manager.GetGivenRecent(giver))
        {
            if (row.ReceiverUserId != receiver.UserId
                || row.Kind != (int) MeritEntryKind.Award
                || row.Status == (int) MeritEntryStatus.Voided
                || row.IssuedAt < since
                || (demerit ? row.Amount >= 0 : row.Amount <= 0))
                continue;

            points += Math.Abs(row.Amount);
        }

        return points;
    }

    /// <summary>
    /// The alerts an entry can raise, checked once it is stored.
    /// </summary>
    private void CheckIssueAlerts(NetUserId giver, NetUserId receiver, bool demerit, int windowDays)
    {
        if (!demerit)
        {
            var pairWatch = _cfg.GetCVar(MeritCVars.WatchPairMerits);
            var pairPoints = PairWindowPoints(giver, receiver, false, windowDays);
            if (pairWatch > 0 && pairPoints >= pairWatch)
            {
                Alert("pair", giver, receiver,
                    $"{PlayerName(giver)} has given {PlayerName(receiver)} {pairPoints} merit points in {windowDays} days.");
            }

            var receiverWatch = _cfg.GetCVar(MeritCVars.WatchReceiverMerits);
            var received = _receivedThisRound.GetValueOrDefault(receiver).Merits;
            if (receiverWatch > 0 && received >= receiverWatch)
            {
                Alert("received", receiver, default,
                    $"{PlayerName(receiver)} has received {received} merit points this round.");
            }

            return;
        }

        var demeritWatch = _cfg.GetCVar(MeritCVars.WatchRoundDemerits);
        var demerits = _givenThisRound.TryGetValue(giver, out var by) ? by.Demerits : 0;
        if (demeritWatch > 0 && demerits >= demeritWatch)
        {
            Alert("demerits", giver, default,
                $"{PlayerName(giver)} has recorded {demerits} demerit points this round.");
        }
    }

    /// <summary>
    /// The running round in numbers.
    /// </summary>
    public MeritRoundStats GetRoundStats()
    {
        var top = _givenThisRound
            .Where(pair => pair.Value.Merits > 0 || pair.Value.Demerits > 0)
            .OrderByDescending(pair => pair.Value.Merits + pair.Value.Demerits)
            .Take(TopGiversShown)
            .Select(pair => new MeritGiverStats(
                PlayerName(pair.Key),
                pair.Value.Job != null && ProtoMan.TryIndex<JobPrototype>(pair.Value.Job, out var job)
                    ? job.LocalizedName
                    : pair.Value.Job ?? string.Empty,
                pair.Value.Merits,
                pair.Value.Demerits,
                pair.Value.Receivers.Count))
            .ToList();

        return new MeritRoundStats(
            _roundEntries.Count(row => row.Kind == (int) MeritEntryKind.Award),
            _givenThisRound.Values.Sum(by => by.Merits),
            _givenThisRound.Values.Sum(by => by.Demerits),
            _givenThisRound.Values.Count(by => by.Merits > 0 || by.Demerits > 0),
            _movesThisRound,
            _viewsThisRound.Values.Sum(),
            _viewsThisRound.Count,
            top);
    }
}
