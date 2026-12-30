// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading;
using System.Threading.Tasks;
using Robust.Shared.Network;

namespace Content.Server.Database;

/// <summary>
/// How it stands with a patron level that the bot gave.
/// </summary>
/// <param name="Tier">Number of the level in the database, see PatronTierPrototype.DatabaseId.</param>
/// <param name="RoleLostAt">Since when there is no role for this level any more, or only one for a lower level.</param>
/// <param name="EndedAt">When the perks ended. Null while they last.</param>
public sealed record DiscordPatronState(int Tier, DateTimeOffset? RoleLostAt = null, DateTimeOffset? EndedAt = null);

/// <param name="FromDiscord">False: given by hand. The bot must leave it alone.</param>
public sealed record DiscordPatronRow(NetUserId Player, bool FromDiscord, DiscordPatronState State);

// GraveShift: patron levels for roles on Discord. The other methods for patrons leave out levels that have ended.
public partial interface IServerDbManager
{
    /// <summary>
    /// Every patron, also those whose perks have ended and those whose level was given by hand.
    /// </summary>
    Task<List<DiscordPatronRow>> GetDiscordPatronsAsync(CancellationToken cancel = default);

    /// <inheritdoc cref="GetDiscordPatronsAsync"/>
    Task<DiscordPatronRow?> GetDiscordPatronAsync(NetUserId player, CancellationToken cancel = default);

    /// <summary>
    /// The main account of every linked Discord account, by the number on Discord.
    /// </summary>
    Task<Dictionary<ulong, NetUserId>> GetMainDiscordAccountsAsync(CancellationToken cancel = default);

    /// <summary>
    /// Stores a level that the bot gives, changes or ends. What the player chose for their perks stays.
    /// </summary>
    /// <param name="expected">What was read before. Null: the player had no row.</param>
    /// <returns>
    /// False if it is not like that any more, or was given by hand. Then nothing was changed: read it again and decide anew.
    /// </returns>
    Task<bool> SaveDiscordPatronAsync(NetUserId player, DiscordPatronState? expected, DiscordPatronState next);
}

public sealed partial class ServerDbManager
{
    public Task<List<DiscordPatronRow>> GetDiscordPatronsAsync(CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetDiscordPatronsAsync(cancel));
    }

    public Task<DiscordPatronRow?> GetDiscordPatronAsync(NetUserId player, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetDiscordPatronAsync(player, cancel));
    }

    public Task<Dictionary<ulong, NetUserId>> GetMainDiscordAccountsAsync(CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetMainDiscordAccountsAsync(cancel));
    }

    public Task<bool> SaveDiscordPatronAsync(NetUserId player, DiscordPatronState? expected, DiscordPatronState next)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SaveDiscordPatronAsync(player, expected, next));
    }
}
