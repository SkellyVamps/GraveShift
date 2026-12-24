// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Shared.Database;
using Content.Shared.Roles;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.Merits;

/// <summary>
/// What one author has given and taken in the running round, for <c>merits_stats</c>.
/// </summary>
public readonly record struct MeritGiverStats(string Player, string Job, int Given, int Taken, int People);

/// <summary>
/// The running round in numbers, for <c>merits_stats</c>. From memory only.
/// </summary>
public sealed record MeritRoundStats(
    int Entries,
    int Given,
    int Taken,
    int Givers,
    int Overturns,
    int Moves,
    int Views,
    int Viewers,
    List<MeritGiverStats> TopGivers);

// What admins are told: alerts, the admin log, and the numbers of the running round. Nothing in this file
// refuses anything.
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

    /// <summary>
    /// Test hook: empties <see cref="RecentLog"/>, which is not cleared with the round.
    /// </summary>
    public void ForgetLogForTest()
    {
        _recentLog.Clear();
    }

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

        AlertAlways(text);
    }

    /// <summary>
    /// Tells the admins something every time: a line in the admin log and an admin alert in chat.
    /// </summary>
    private void AlertAlways(string text)
    {
        text = "Service record: " + text;
        _alerts.Add(text);
        AdminLog(LogImpact.Medium, text);
        _chat.SendAdminAlert(text);
    }

    /// <summary>
    /// The alerts a change can raise, checked once it is stored.
    /// </summary>
    private void CheckChangeAlerts(MeritRank rank, NetUserId author, NetUserId receiver)
    {
        // A seat that has used most of a pool.
        var percent = _cfg.GetCVar(MeritCVars.WatchPoolPercent);
        if (percent > 0)
        {
            var limit = PoolLimit(rank);
            var used = _poolUsed.GetValueOrDefault(rank.Seat);

            if (limit.Plus > 0 && used.Plus * 100 >= limit.Plus * percent)
            {
                Alert("pool-plus", author, default,
                    $"{PlayerName(author)} ({rank.Seat}) has given {used.Plus} of the {limit.Plus} points of this round's pool.");
            }

            if (limit.Minus > 0 && used.Minus * 100 >= limit.Minus * percent)
            {
                Alert("pool-minus", author, default,
                    $"{PlayerName(author)} ({rank.Seat}) has taken {used.Minus} of the {limit.Minus} points of this round's pool.");
            }
        }

        // A pair that has reached the limit on one author and one player.
        var pairLimit = PairLimit();
        var pair = PairUsed(author, receiver);
        var hours = _cfg.GetCVar(MeritCVars.PairHours);

        if (pairLimit.Plus > 0 && pair.Plus >= pairLimit.Plus)
        {
            Alert("pair-plus", author, receiver,
                $"{PlayerName(author)} has reached the limit of points given to {PlayerName(receiver)}: {pair.Plus} asked for in {hours} hours.");
        }

        if (pairLimit.Minus > 0 && pair.Minus >= pairLimit.Minus)
        {
            Alert("pair-minus", author, receiver,
                $"{PlayerName(author)} has reached the limit of points taken from {PlayerName(receiver)}: {pair.Minus} asked for in {hours} hours.");
        }

        CheckGainAlert(receiver);
    }

    /// <summary>
    /// An account that has gained a lot in one round, from officers and audits together. Nothing is refused.
    /// </summary>
    private void CheckGainAlert(NetUserId receiver)
    {
        var watch = _cfg.GetCVar(MeritCVars.WatchReceiverRound);
        var gained = _gainedThisRound.GetValueOrDefault(receiver);
        if (watch > 0 && gained >= watch)
        {
            Alert("gained", receiver, default,
                $"{PlayerName(receiver)} has gained {gained} standing points this round.");
        }
    }

    /// <summary>
    /// The running round in numbers.
    /// </summary>
    public MeritRoundStats GetRoundStats()
    {
        var top = _givenThisRound
            .Where(pair => pair.Value.Used.Plus > 0 || pair.Value.Used.Minus > 0)
            .OrderByDescending(pair => pair.Value.Used.Plus + pair.Value.Used.Minus)
            .Take(TopGiversShown)
            .Select(pair => new MeritGiverStats(
                PlayerName(pair.Key),
                pair.Value.Job != null && ProtoMan.TryIndex<JobPrototype>(pair.Value.Job, out var job)
                    ? job.LocalizedName
                    : pair.Value.Job ?? string.Empty,
                pair.Value.Used.Plus,
                pair.Value.Used.Minus,
                pair.Value.Receivers.Count))
            .ToList();

        return new MeritRoundStats(
            _roundRows.Count,
            _givenThisRound.Values.Sum(by => by.Used.Plus),
            _givenThisRound.Values.Sum(by => by.Used.Minus),
            _givenThisRound.Values.Count(by => by.Used.Plus > 0 || by.Used.Minus > 0),
            _overturnsUsed.Values.Sum(),
            _movesThisRound,
            _viewsThisRound.Values.Sum(),
            _viewsThisRound.Count,
            top);
    }
}
