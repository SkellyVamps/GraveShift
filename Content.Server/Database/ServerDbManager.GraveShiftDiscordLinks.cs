// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading;
using System.Threading.Tasks;
using Robust.Shared.Network;

namespace Content.Server.Database;

#region Records

/// <summary>
/// A game account that is linked to a Discord account now.
/// </summary>
/// <param name="PlayerName">The last name the account was seen with.</param>
/// <param name="IsMain">Whether this is the account that counts for that person. Everybody with a link has exactly one.</param>
/// <param name="LinkedAt">Null for old links whose date is not known.</param>
/// <param name="LinkedBy">The staff member who made the link, or null if the player did.</param>
/// <param name="Reason">Why staff made it.</param>
/// <param name="RightsConfirmedAt">
/// When the owner of the game account agreed inside the game that this Discord account may use their staff rights. Null means it gives none.
/// </param>
public sealed record DiscordLinkInfo(
    NetUserId Player,
    string PlayerName,
    ulong Discord,
    bool IsMain,
    DateTimeOffset? LinkedAt,
    NetUserId? LinkedBy,
    string? Reason,
    DateTimeOffset? RightsConfirmedAt)
{
    /// <summary>
    /// Whether the owner of the game account has read in the game who they are linked to.
    /// </summary>
    public bool OwnerTold { get; init; } = true;
}

/// <summary>
/// A link in the history: one that ended, or one that still lasts.
/// </summary>
/// <param name="AddedBy">The staff member who made the link, or null if the player did.</param>
/// <param name="UnlinkedAt">Null while it lasts.</param>
/// <param name="UnlinkedBy">
/// The account of whoever ended it in the game: staff, or the owner themselves. Null while it lasts and when the player did it from Discord.
/// See also <see cref="EndIsKnown"/>.
/// </param>
/// <param name="WasMain">Whether it was the main account, at the end or now.</param>
public sealed record DiscordLinkHistory(
    NetUserId Player,
    string PlayerName,
    ulong Discord,
    DateTimeOffset LinkedAt,
    NetUserId? AddedBy,
    string? Reason,
    DateTimeOffset? UnlinkedAt,
    NetUserId? UnlinkedBy,
    bool WasMain)
{
    /// <summary>
    /// Why it was ended in the game.
    /// </summary>
    public string? UnlinkReason { get; init; }

    /// <summary>
    /// False for links that ended before the bot was there: nobody wrote down when, or who it was.
    /// </summary>
    public bool EndIsKnown => UnlinkedBy?.UserId != Guid.Empty;
}

public enum RedeemLinkCodeStatus : byte
{
    Linked,

    /// <summary>Wrong, used or too old. Which of them it was is not told on purpose.</summary>
    BadCode,

    /// <summary>The game account is already linked to this very Discord account.</summary>
    AlreadyYours,

    /// <summary>The game account is linked to another Discord account.</summary>
    AlreadyTaken,

    /// <summary>This Discord account has a main account already. Only staff can add a second one.</summary>
    HasMainAccount,
}

/// <param name="Player">The account that the code belongs to. Null for a bad code.</param>
public sealed record RedeemLinkCodeResult(RedeemLinkCodeStatus Status, NetUserId? Player, string? PlayerName);

public enum DiscordLinkRewardStatus : byte
{
    /// <summary>The reward has not been given yet.</summary>
    Open,

    /// <summary>The coins are in the account now. Only as the answer to giving them.</summary>
    Given,

    /// <summary>The game account or the Discord account had it before.</summary>
    AlreadyHad,

    /// <summary>The game account is not the main account of anybody.</summary>
    NotMain,
}

public enum UnlinkDiscordStatus : byte
{
    Unlinked,
    NotLinked,

    /// <summary>The player unlinked themselves not long ago.</summary>
    TooSoon,
}

/// <param name="Ended">The links that ended with it.</param>
/// <param name="AllowedAt">When it is possible again, only for <see cref="UnlinkDiscordStatus.TooSoon"/>.</param>
public sealed record UnlinkDiscordResult(UnlinkDiscordStatus Status, IReadOnlyList<DiscordLinkInfo> Ended, DateTimeOffset? AllowedAt);

public enum ChangeDiscordLinkStatus : byte
{
    Done,

    /// <summary>Done, and the account became the main one, as the person had no other.</summary>
    DoneAsMain,

    /// <summary>It is already as asked.</summary>
    NoChange,

    /// <summary>The game account is linked to another Discord account.</summary>
    AlreadyTaken,

    /// <summary>There is no such link.</summary>
    NotLinked,

    /// <summary>The game account has never been on the server.</summary>
    UnknownPlayer,

    /// <summary>It is the main account and there are others, so another one has to become main first.</summary>
    OtherLinksLeft,
}

public enum EraseDiscordStatus : byte
{
    Erased,

    /// <summary>An active ban is in the way. It is written down that the data has to go when the ban is over.</summary>
    AfterBan,

    /// <summary>Nothing is stored about this Discord account.</summary>
    NothingStored,
}

public enum DiscordMessageState : byte
{
    Open,
    Closed,
}

/// <summary>
/// A message on Discord that the bot has to find again after a restart.
/// </summary>
/// <param name="Guild">The Discord server. Numbers of one server mean nothing on another.</param>
/// <param name="Kind">"panel", "round" or "ahelp".</param>
/// <param name="Key">Unique for each kind, for example the name of a panel, or the number of a round.</param>
public sealed record DiscordMessageInfo(ulong Guild, string Kind, string Key)
{
    public ulong Channel { get; init; }

    public ulong? Message { get; init; }

    public ulong? Thread { get; init; }

    public int? Round { get; init; }

    public DiscordMessageState State { get; init; }

    /// <summary>
    /// Whether staff were pinged for it.
    /// </summary>
    public bool Pinged { get; init; }

    /// <summary>
    /// The last message in the thread that the bot has dealt with.
    /// </summary>
    public ulong? LastHandled { get; init; }

    /// <summary>
    /// Set by the database when it is stored for the first time.
    /// </summary>
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// Set by the database whenever it is stored.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; init; }
}

#endregion

// GraveShift: links between Discord and game accounts, and what the Discord bot remembers.
// Every method that changes links does so in one transaction, and leaves a person with links with exactly one main account.
public partial interface IServerDbManager
{
    #region Reading links

    /// <summary>
    /// The link of a game account.
    /// </summary>
    Task<DiscordLinkInfo?> GetDiscordLinkAsync(NetUserId player, CancellationToken cancel = default);

    /// <summary>
    /// The main account of a Discord account.
    /// </summary>
    Task<DiscordLinkInfo?> GetMainDiscordLinkAsync(ulong discord, CancellationToken cancel = default);

    /// <summary>
    /// All accounts of a Discord account, the main one first.
    /// </summary>
    Task<List<DiscordLinkInfo>> GetDiscordLinksAsync(ulong discord, CancellationToken cancel = default);

    /// <summary>
    /// Every Discord account with a link.
    /// </summary>
    Task<List<ulong>> GetLinkedDiscordsAsync(CancellationToken cancel = default);

    /// <summary>
    /// Every account that is or was linked to a Discord account, newest first.
    /// </summary>
    Task<List<DiscordLinkHistory>> GetDiscordLinkHistoryAsync(ulong discord, CancellationToken cancel = default);

    /// <summary>
    /// Every Discord account that a game account is or was linked to, newest first.
    /// </summary>
    Task<List<DiscordLinkHistory>> GetDiscordLinkHistoryAsync(NetUserId player, CancellationToken cancel = default);

    #endregion

    #region Changing links

    /// <summary>
    /// Uses a code from the lobby. If it is good, the code is used up and the account becomes the main account of that person.
    /// </summary>
    /// <param name="maxAge">How old the code may be.</param>
    Task<RedeemLinkCodeResult> RedeemLinkCodeAsync(ulong discord, Guid code, TimeSpan maxAge, DateTimeOffset now);

    /// <summary>
    /// Whether the reward for linking is still open for a game account. Playtime is not looked at.
    /// </summary>
    Task<DiscordLinkRewardStatus> GetDiscordLinkRewardAsync(NetUserId player, CancellationToken cancel = default);

    /// <summary>
    /// Gives the reward for linking: remembers it for the game account and its Discord account, and adds the coins, both in one step.
    /// However often it is called, the coins come only once. The caller has checked the playtime, and tells a connected player.
    /// </summary>
    Task<DiscordLinkRewardStatus> GiveDiscordLinkRewardAsync(NetUserId player, int coins, DateTimeOffset now);

    /// <summary>
    /// A player unlinks themselves: all links of the Discord account end.
    /// </summary>
    /// <param name="wait">The shortest time between two unlinks by the player. What was ended in the game does not count.</param>
    Task<UnlinkDiscordResult> UnlinkDiscordAsync(ulong discord, TimeSpan wait, DateTimeOffset now);

    /// <summary>
    /// Staff link one more account to a Discord account. Like every new link, it gives no staff rights yet.
    /// </summary>
    Task<ChangeDiscordLinkStatus> AddDiscordLinkAsync(ulong discord, NetUserId player, NetUserId staff, string reason, DateTimeOffset now);

    /// <summary>
    /// Makes one of the linked accounts the main one. It has no staff rights until its owner confirms them again.
    /// </summary>
    Task<ChangeDiscordLinkStatus> SetMainDiscordLinkAsync(ulong discord, NetUserId player);

    /// <summary>
    /// Staff end one link.
    /// </summary>
    Task<ChangeDiscordLinkStatus> RemoveDiscordLinkAsync(NetUserId player, NetUserId staff, string reason, DateTimeOffset now);

    /// <summary>
    /// The owner of the game account agrees that the Discord account uses their staff rights.
    /// </summary>
    /// <param name="discord">The Discord account they were asked about. If the link has changed since then, nothing happens.</param>
    /// <returns>False if there is no such link.</returns>
    Task<bool> ConfirmDiscordRightsAsync(NetUserId player, ulong discord, DateTimeOffset now);

    /// <summary>
    /// The owner of a main account ends all links of its Discord account from inside the game, without any wait.
    /// </summary>
    /// <returns>The links that ended. Empty if it is not the main account of anybody.</returns>
    Task<List<DiscordLinkInfo>> EndDiscordLinksByOwnerAsync(NetUserId player, string reason, DateTimeOffset now);

    /// <summary>
    /// The owner of the game account has read in the game that it is linked to this Discord account.
    /// </summary>
    Task SetDiscordLinkToldAsync(NetUserId player, ulong discord);

    /// <summary>
    /// Removes a Discord account with its links, their history, its settings and the patron levels that its roles brought. With an active server ban on any account that is or was linked,
    /// it only writes down the request.
    /// </summary>
    Task<EraseDiscordStatus> EraseDiscordDataAsync(ulong discord, DateTimeOffset now);

    /// <summary>
    /// The Discord accounts whose data waits for the end of a ban.
    /// </summary>
    Task<List<ulong>> GetWaitingDiscordErasuresAsync(CancellationToken cancel = default);

    #endregion

    #region Roles and messages of the bot

    /// <summary>
    /// The roles that the bot has made on a Discord server, by their key, such as "linked".
    /// </summary>
    Task<Dictionary<string, ulong>> GetDiscordRolesAsync(ulong guild, CancellationToken cancel = default);

    /// <summary>
    /// Remembers a role, or forgets it if the number is null.
    /// </summary>
    Task SetDiscordRoleAsync(ulong guild, string key, ulong? role);

    Task<DiscordMessageInfo?> GetDiscordMessageAsync(ulong guild, string kind, string key, CancellationToken cancel = default);

    Task<DiscordMessageInfo?> GetDiscordMessageByThreadAsync(ulong guild, ulong thread, CancellationToken cancel = default);

    /// <summary>
    /// The messages of one kind that are not closed, oldest first.
    /// </summary>
    Task<List<DiscordMessageInfo>> GetOpenDiscordMessagesAsync(ulong guild, string kind, CancellationToken cancel = default);

    /// <summary>
    /// The newest message of one kind, open or closed.
    /// </summary>
    /// <param name="keyStart">Only messages whose key starts like this. Empty for all.</param>
    /// <param name="pinged">Only messages for which somebody was pinged.</param>
    /// <param name="except">A key that does not count.</param>
    Task<DiscordMessageInfo?> GetLatestDiscordMessageAsync(ulong guild, string kind, string keyStart = "", bool pinged = false, string? except = null, CancellationToken cancel = default);

    /// <summary>
    /// Stores a message. One with the same server, kind and key is replaced.
    /// </summary>
    Task SaveDiscordMessageAsync(DiscordMessageInfo message, DateTimeOffset now);

    #endregion
}

public sealed partial class ServerDbManager
{
    public Task<DiscordLinkInfo?> GetDiscordLinkAsync(NetUserId player, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetDiscordLinkAsync(player, cancel));
    }

    public Task<DiscordLinkInfo?> GetMainDiscordLinkAsync(ulong discord, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetMainDiscordLinkAsync(discord, cancel));
    }

    public Task<List<DiscordLinkInfo>> GetDiscordLinksAsync(ulong discord, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetDiscordLinksAsync(discord, cancel));
    }

    public Task<List<ulong>> GetLinkedDiscordsAsync(CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetLinkedDiscordsAsync(cancel));
    }

    public Task<List<DiscordLinkHistory>> GetDiscordLinkHistoryAsync(ulong discord, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetDiscordLinkHistoryAsync(discord, cancel));
    }

    public Task<List<DiscordLinkHistory>> GetDiscordLinkHistoryAsync(NetUserId player, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetDiscordLinkHistoryAsync(player, cancel));
    }

    public Task<RedeemLinkCodeResult> RedeemLinkCodeAsync(ulong discord, Guid code, TimeSpan maxAge, DateTimeOffset now)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.RedeemLinkCodeAsync(discord, code, maxAge, now));
    }

    public Task<DiscordLinkRewardStatus> GetDiscordLinkRewardAsync(NetUserId player, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetDiscordLinkRewardAsync(player, cancel));
    }

    public Task<DiscordLinkRewardStatus> GiveDiscordLinkRewardAsync(NetUserId player, int coins, DateTimeOffset now)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.GiveDiscordLinkRewardAsync(player, coins, now));
    }

    public Task<UnlinkDiscordResult> UnlinkDiscordAsync(ulong discord, TimeSpan wait, DateTimeOffset now)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.UnlinkDiscordAsync(discord, wait, now));
    }

    public Task<ChangeDiscordLinkStatus> AddDiscordLinkAsync(ulong discord, NetUserId player, NetUserId staff, string reason, DateTimeOffset now)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddDiscordLinkAsync(discord, player, staff, reason, now));
    }

    public Task<ChangeDiscordLinkStatus> SetMainDiscordLinkAsync(ulong discord, NetUserId player)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetMainDiscordLinkAsync(discord, player));
    }

    public Task<ChangeDiscordLinkStatus> RemoveDiscordLinkAsync(NetUserId player, NetUserId staff, string reason, DateTimeOffset now)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.RemoveDiscordLinkAsync(player, staff, reason, now));
    }

    public Task<bool> ConfirmDiscordRightsAsync(NetUserId player, ulong discord, DateTimeOffset now)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.ConfirmDiscordRightsAsync(player, discord, now));
    }

    public Task<List<DiscordLinkInfo>> EndDiscordLinksByOwnerAsync(NetUserId player, string reason, DateTimeOffset now)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.EndDiscordLinksByOwnerAsync(player, reason, now));
    }

    public Task SetDiscordLinkToldAsync(NetUserId player, ulong discord)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetDiscordLinkToldAsync(player, discord));
    }

    public Task<EraseDiscordStatus> EraseDiscordDataAsync(ulong discord, DateTimeOffset now)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.EraseDiscordDataAsync(discord, now));
    }

    public Task<List<ulong>> GetWaitingDiscordErasuresAsync(CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetWaitingDiscordErasuresAsync(cancel));
    }

    public Task<Dictionary<string, ulong>> GetDiscordRolesAsync(ulong guild, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetDiscordRolesAsync(guild, cancel));
    }

    public Task SetDiscordRoleAsync(ulong guild, string key, ulong? role)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetDiscordRoleAsync(guild, key, role));
    }

    public Task<DiscordMessageInfo?> GetDiscordMessageAsync(ulong guild, string kind, string key, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetDiscordMessageAsync(guild, kind, key, cancel));
    }

    public Task<DiscordMessageInfo?> GetDiscordMessageByThreadAsync(ulong guild, ulong thread, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetDiscordMessageByThreadAsync(guild, thread, cancel));
    }

    public Task<List<DiscordMessageInfo>> GetOpenDiscordMessagesAsync(ulong guild, string kind, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetOpenDiscordMessagesAsync(guild, kind, cancel));
    }

    public Task<DiscordMessageInfo?> GetLatestDiscordMessageAsync(ulong guild, string kind, string keyStart = "", bool pinged = false, string? except = null, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetLatestDiscordMessageAsync(guild, kind, keyStart, pinged, except, cancel));
    }

    public Task SaveDiscordMessageAsync(DiscordMessageInfo message, DateTimeOffset now)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SaveDiscordMessageAsync(message, now));
    }
}
