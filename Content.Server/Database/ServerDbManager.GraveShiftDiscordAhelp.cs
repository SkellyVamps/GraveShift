// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading;
using System.Threading.Tasks;
using Robust.Shared.Network;

namespace Content.Server.Database;

/// <summary>
/// An answer from staff to a player who had left.
/// </summary>
/// <param name="Sender">The game account of the staff member.</param>
/// <param name="Name">Its name at that time, not escaped.</param>
/// <param name="Title">Shown in front of the name, or null for none. By the owner's decision only answers from Discord show one.</param>
/// <param name="Color">The colour of the name, as it is written in markup.</param>
/// <param name="FromDiscord">Whether it was written on Discord, and not in the game.</param>
/// <param name="Text">As it was written, not escaped.</param>
public sealed record LateAhelpAnswer(
    NetUserId Sender,
    string Name,
    string? Title,
    string Color,
    bool FromDiscord,
    string Text,
    DateTimeOffset SentAt,
    int? Round)
{
    /// <summary>
    /// Set by the database.
    /// </summary>
    public int Id { get; init; }
}

/// <summary>
/// A line of admin help that Discord has not confirmed yet.
/// </summary>
/// <param name="Player">Whose conversation it is.</param>
/// <param name="ThreadKind">The kind of thread it goes to, as in <see cref="DiscordMessageInfo"/>.</param>
/// <param name="Text">Finished for Discord.</param>
/// <param name="Unanswered">Whether nobody in the game could answer it.</param>
public sealed record AhelpOutboxLine(
    NetUserId Player,
    string ThreadKind,
    string Text,
    bool Unanswered,
    int Round,
    DateTimeOffset CreatedAt)
{
    /// <summary>
    /// Set by the database.
    /// </summary>
    public int Id { get; init; }
}

// GraveShift: admin help between the game and the Discord bot.
public partial interface IServerDbManager
{
    /// <summary>
    /// Keeps an answer for a player who is not in the game.
    /// </summary>
    /// <param name="adminOnly">
    /// Whether only staff may see it. Such a line is refused: it would come in behind the check that keeps it from the player.
    /// </param>
    /// <returns>False if it was refused: it is admin-only, the player wrote it themselves, or there is no such player.</returns>
    Task<bool> AddLateAhelpAnswerAsync(NetUserId player, LateAhelpAnswer answer, bool adminOnly);

    /// <summary>
    /// The answers that wait for a player, in the order in which they were written.
    /// </summary>
    Task<List<LateAhelpAnswer>> GetLateAhelpAnswersAsync(NetUserId player, CancellationToken cancel = default);

    /// <summary>
    /// Deletes answers that the player got.
    /// </summary>
    Task DeleteLateAhelpAnswersAsync(IReadOnlyCollection<int> ids);

    /// <summary>
    /// Keeps a line until Discord or a webhook has it.
    /// </summary>
    /// <returns>Its number, for <see cref="DeleteAhelpOutboxAsync"/>.</returns>
    Task<int> AddAhelpOutboxAsync(AhelpOutboxLine line);

    /// <summary>
    /// All lines that wait, of all players, in the order in which they were written.
    /// </summary>
    Task<List<AhelpOutboxLine>> GetAhelpOutboxAsync(CancellationToken cancel = default);

    Task DeleteAhelpOutboxAsync(IReadOnlyCollection<int> ids);

    /// <summary>
    /// Gives up on lines that are older than this.
    /// </summary>
    /// <returns>How many there were.</returns>
    Task<int> DeleteOldAhelpOutboxAsync(DateTimeOffset before);
}

public sealed partial class ServerDbManager
{
    public Task<bool> AddLateAhelpAnswerAsync(NetUserId player, LateAhelpAnswer answer, bool adminOnly)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddLateAhelpAnswerAsync(player, answer, adminOnly));
    }

    public Task<List<LateAhelpAnswer>> GetLateAhelpAnswersAsync(NetUserId player, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetLateAhelpAnswersAsync(player, cancel));
    }

    public Task DeleteLateAhelpAnswersAsync(IReadOnlyCollection<int> ids)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.DeleteLateAhelpAnswersAsync(ids));
    }

    public Task<int> AddAhelpOutboxAsync(AhelpOutboxLine line)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddAhelpOutboxAsync(line));
    }

    public Task<List<AhelpOutboxLine>> GetAhelpOutboxAsync(CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetAhelpOutboxAsync(cancel));
    }

    public Task DeleteAhelpOutboxAsync(IReadOnlyCollection<int> ids)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.DeleteAhelpOutboxAsync(ids));
    }

    public Task<int> DeleteOldAhelpOutboxAsync(DateTimeOffset before)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.DeleteOldAhelpOutboxAsync(before));
    }
}
