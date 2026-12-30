// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading.Tasks;
using Robust.Shared.Network;

namespace Content.Server.Database;

/// <summary>
/// What came of <see cref="IServerDbManager.TakeDiscordActionAsync"/>.
/// </summary>
/// <param name="Id">Number of the action that was noted, or null if the limit is reached.</param>
/// <param name="NextAt">When the next one is possible, if the limit is reached.</param>
public readonly record struct DiscordActionTicket(int? Id, DateTimeOffset? NextAt);

// GraveShift: what staff do from Discord, for the limits per person and hour.
public partial interface IServerDbManager
{
    /// <summary>
    /// Counts what a staff account has done and notes one more, if the limit allows it. Both are one step, so two clicks at the same
    /// time never pass the limit together.
    /// </summary>
    /// <param name="together">All kinds that share the limit, <paramref name="kind"/> among them.</param>
    /// <param name="limit">So many are allowed in <paramref name="window"/>. 0 or less for no limit; it is noted all the same.</param>
    /// <exception cref="InvalidOperationException">The staff account has never been on this server.</exception>
    Task<DiscordActionTicket> TakeDiscordActionAsync(
        NetUserId staff,
        DiscordActionKind kind,
        NetUserId? target,
        IReadOnlyCollection<DiscordActionKind> together,
        int limit,
        TimeSpan window,
        DateTimeOffset now);

    /// <summary>
    /// When the next action of these kinds is possible, or null if it is possible now. Nothing is noted, so it can change until then.
    /// </summary>
    /// <inheritdoc cref="TakeDiscordActionAsync"/>
    Task<DateTimeOffset?> GetNextDiscordActionAsync(
        NetUserId staff,
        IReadOnlyCollection<DiscordActionKind> together,
        int limit,
        TimeSpan window,
        DateTimeOffset now);

    /// <summary>
    /// Takes an action back that did not happen after all.
    /// </summary>
    Task RemoveDiscordActionAsync(int id);

    /// <summary>
    /// Deletes everything older than this.
    /// </summary>
    /// <returns>How many there were.</returns>
    Task<int> RemoveOldDiscordActionsAsync(DateTimeOffset before);
}

public sealed partial class ServerDbManager
{
    public Task<DiscordActionTicket> TakeDiscordActionAsync(
        NetUserId staff,
        DiscordActionKind kind,
        NetUserId? target,
        IReadOnlyCollection<DiscordActionKind> together,
        int limit,
        TimeSpan window,
        DateTimeOffset now)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.TakeDiscordActionAsync(staff, kind, target, together, limit, window, now));
    }

    public Task<DateTimeOffset?> GetNextDiscordActionAsync(
        NetUserId staff,
        IReadOnlyCollection<DiscordActionKind> together,
        int limit,
        TimeSpan window,
        DateTimeOffset now)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetNextDiscordActionAsync(staff, together, limit, window, now));
    }

    public Task RemoveDiscordActionAsync(int id)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.RemoveDiscordActionAsync(id));
    }

    public Task<int> RemoveOldDiscordActionsAsync(DateTimeOffset before)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.RemoveOldDiscordActionsAsync(before));
    }
}
