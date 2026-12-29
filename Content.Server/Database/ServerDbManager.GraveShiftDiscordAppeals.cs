// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading;
using System.Threading.Tasks;
using Robust.Shared.Network;

namespace Content.Server.Database;

#region Records

/// <summary>
/// An appeal that somebody wants to send in.
/// </summary>
/// <param name="Player">The account that the link or the code proves.</param>
/// <param name="Guild">The Discord server on which it was written.</param>
/// <param name="OtherAccounts">Only for staff.</param>
/// <param name="WaitForRound">The public post waits until this round is over. Null if it need not wait.</param>
public sealed record NewBanAppeal(
    int Ban,
    NetUserId Player,
    string PlayerName,
    ulong Discord,
    ulong Guild,
    string WhatHappened,
    string WhyLift,
    string WhatChanges,
    string OtherAccounts,
    int? WaitForRound);

/// <summary>
/// An appeal as it stands in the database. <see cref="BanAppeal"/> says what each value is.
/// </summary>
public sealed record BanAppealInfo(int Id, int Ban, bool ByConnection, NetUserId Player, string PlayerName, ulong? Discord, ulong Guild)
{
    public required string WhatHappened { get; init; }
    public required string WhyLift { get; init; }
    public required string WhatChanges { get; init; }

    /// <summary>
    /// Only for staff.
    /// </summary>
    public required string OtherAccounts { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
    public int? WaitForRound { get; init; }

    public ulong? ForumThread { get; init; }
    public ulong? StaffMessage { get; init; }
    public ulong? StaffThread { get; init; }
    public string? PublicReason { get; init; }
    public bool PostRemoved { get; init; }

    public BanAppealStatus Status { get; init; }
    public DateTimeOffset? DecidedAt { get; init; }

    /// <summary>
    /// Never show it to players.
    /// </summary>
    public NetUserId? DecidedBy { get; init; }

    public string? DecisionReason { get; init; }
    public DateTimeOffset? OldExpiration { get; init; }
    public DateTimeOffset? NewExpiration { get; init; }

    /// <summary>
    /// Null while the appeal is open, and also when it is decided but the ban was not lifted or shortened yet.
    /// </summary>
    public DateTimeOffset? AppliedAt { get; init; }

    public DateTimeOffset? RetryAt { get; init; }
    public bool NeverAgain { get; init; }
    public DateTimeOffset? AllowedAt { get; init; }
    public NetUserId? AllowedBy { get; init; }
    public string? AllowedReason { get; init; }
    public DateTimeOffset? FinishedAt { get; init; }

    public bool IsOpen => Status == BanAppealStatus.Open;

    /// <summary>
    /// Whether it may ever have a public post.
    /// </summary>
    public bool IsPublic => !ByConnection && !PostRemoved;

    /// <summary>
    /// Whether no other appeal against this ban is possible after this one, as long as it is the newest.
    /// </summary>
    public bool IsLast => NeverAgain && AllowedAt == null;

    /// <summary>
    /// When the next appeal is possible, as long as this one is the newest. Null for at once; look at <see cref="IsLast"/> first.
    /// </summary>
    public DateTimeOffset? NextAt => AllowedAt == null ? RetryAt : null;
}

public enum AddBanAppealStatus : byte
{
    Added,

    /// <summary>The ban is gone, was lifted or has ended.</summary>
    BanOver,

    /// <summary>There is an open appeal against this ban already, maybe of somebody else.</summary>
    AlreadyOpen,

    /// <summary>The next one is possible later, see <see cref="AddBanAppealResult.NextAt"/>.</summary>
    TooSoon,

    /// <summary>The last one was the only one that this ban allows.</summary>
    NeverAgain,

    /// <summary>This person has sent in too many in the last 24 hours, also see <see cref="AddBanAppealResult.NextAt"/>.</summary>
    TooMany,
}

/// <param name="Appeal">The new one, only for <see cref="AddBanAppealStatus.Added"/>.</param>
public sealed record AddBanAppealResult(AddBanAppealStatus Status, BanAppealInfo? Appeal = null, DateTimeOffset? NextAt = null);

/// <summary>
/// What becomes of an open appeal.
/// </summary>
/// <param name="By">The staff account. Null for <see cref="BanAppealStatus.Ended"/>.</param>
/// <param name="Reason">What the player gets to read.</param>
public sealed record BanAppealDecision(BanAppealStatus Status, NetUserId? By, string? Reason)
{
    public DateTimeOffset? OldExpiration { get; init; }

    /// <summary>
    /// Only and always for <see cref="BanAppealStatus.Shortened"/>.
    /// </summary>
    public DateTimeOffset? NewExpiration { get; init; }

    public DateTimeOffset? RetryAt { get; init; }
    public bool NeverAgain { get; init; }
}

/// <summary>
/// The numbers from Discord that belong to an appeal.
/// </summary>
public enum BanAppealPlace : byte
{
    ForumThread,
    StaffMessage,
    StaffThread,
}

#endregion

// GraveShift: appeals against bans. Every change is one step that checks the row itself, so two clicks at once never both count.
public partial interface IServerDbManager
{
    #region Reading

    Task<BanAppealInfo?> GetBanAppealAsync(int id, CancellationToken cancel = default);

    /// <summary>
    /// The appeal to which a public post or a staff thread belongs.
    /// </summary>
    Task<BanAppealInfo?> GetBanAppealByThreadAsync(ulong guild, ulong thread, CancellationToken cancel = default);

    /// <summary>
    /// All appeals against these bans, newest first. For each ban, those with <see cref="BanAppealInfo.ByConnection"/> count apart from the
    /// others.
    /// </summary>
    Task<List<BanAppealInfo>> GetBanAppealsAsync(IReadOnlyCollection<int> bans, CancellationToken cancel = default);

    /// <summary>
    /// All appeals that a person on Discord wrote, newest first.
    /// </summary>
    Task<List<BanAppealInfo>> GetBanAppealsOfAsync(ulong discord, CancellationToken cancel = default);

    /// <summary>
    /// Everything on a Discord server for which the bot may still have something to do, oldest first: all open appeals, and closed ones
    /// until <see cref="FinishBanAppealAsync"/>.
    /// </summary>
    Task<List<BanAppealInfo>> GetUnfinishedBanAppealsAsync(ulong guild, CancellationToken cancel = default);

    #endregion

    /// <summary>
    /// Writes down an appeal if the ban still counts, nobody has an open one against it, no waiting time runs and the person has not sent
    /// in too many. Whether the ban names the account is found out here.
    /// </summary>
    /// <param name="perDay">So many are allowed for one person in 24 hours.</param>
    Task<AddBanAppealResult> AddBanAppealAsync(NewBanAppeal appeal, int perDay, DateTimeOffset now);

    #region Posts

    /// <summary>
    /// Remembers a number from Discord, or forgets it with null.
    /// </summary>
    /// <returns>False if there is no such appeal any more.</returns>
    Task<bool> SetBanAppealPlaceAsync(int id, BanAppealPlace place, ulong? number);

    /// <summary>
    /// Sets what the public post says about the reason of the ban. A later text replaces it.
    /// </summary>
    /// <returns>False if the appeal is gone or can have no public post.</returns>
    Task<bool> SetBanAppealPublicReasonAsync(int id, string reason);

    /// <summary>
    /// Has the public posts of a person's appeals deleted, and in the end their answers. The Discord number stays. For somebody who wants their
    /// data removed while a ban is still in the way of the rest, see <see cref="EraseDiscordDataAsync"/>. Later appeals are not affected.
    /// </summary>
    /// <returns>Whether there were any.</returns>
    Task<bool> RemoveBanAppealPostsAsync(ulong discord);

    /// <summary>
    /// Moves all appeals that are open, or whose decision was not carried out yet, from other Discord servers to this one, where their posts are made
    /// anew. Otherwise nobody could decide them any more, and they would stand in the way of the next appeal for good.
    /// </summary>
    /// <returns>How many there were.</returns>
    Task<int> TakeOverBanAppealsAsync(ulong guild);

    /// <summary>
    /// Nothing is left to do for this appeal. If the person had their data removed, their answers go now.
    /// </summary>
    /// <returns>
    /// False if something is left after all: it is open, its decision was not carried out yet, or a public post is known that has to go.
    /// </returns>
    Task<bool> FinishBanAppealAsync(int id, DateTimeOffset now);

    #endregion

    #region Decisions

    /// <summary>
    /// Decides an appeal if it is still open. Only the first of several clicks gets true.
    /// </summary>
    /// <remarks>
    /// After <see cref="BanAppealStatus.Accepted"/> and <see cref="BanAppealStatus.Shortened"/> the ban still has to be changed, and then
    /// <see cref="SetBanAppealAppliedAsync"/> called. The others are carried out with this.
    /// </remarks>
    Task<bool> DecideBanAppealAsync(int id, BanAppealDecision decision, DateTimeOffset now);

    /// <summary>
    /// The ban was lifted or shortened as decided.
    /// </summary>
    Task SetBanAppealAppliedAsync(int id, DateTimeOffset now);

    /// <summary>
    /// Staff allow another appeal against the ban at once, although the last one was denied or a waiting time runs.
    /// </summary>
    /// <returns>False if there is a newer appeal, if this one does not stand in the way, or if somebody else allowed it already.</returns>
    Task<bool> AllowBanAppealAsync(int id, NetUserId by, string reason, DateTimeOffset now);

    #endregion
}

public sealed partial class ServerDbManager
{
    public Task<BanAppealInfo?> GetBanAppealAsync(int id, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetBanAppealAsync(id, cancel));
    }

    public Task<BanAppealInfo?> GetBanAppealByThreadAsync(ulong guild, ulong thread, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetBanAppealByThreadAsync(guild, thread, cancel));
    }

    public Task<List<BanAppealInfo>> GetBanAppealsAsync(IReadOnlyCollection<int> bans, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetBanAppealsAsync(bans, cancel));
    }

    public Task<List<BanAppealInfo>> GetBanAppealsOfAsync(ulong discord, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetBanAppealsOfAsync(discord, cancel));
    }

    public Task<List<BanAppealInfo>> GetUnfinishedBanAppealsAsync(ulong guild, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetUnfinishedBanAppealsAsync(guild, cancel));
    }

    public Task<AddBanAppealResult> AddBanAppealAsync(NewBanAppeal appeal, int perDay, DateTimeOffset now)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AddBanAppealAsync(appeal, perDay, now));
    }

    public Task<bool> SetBanAppealPlaceAsync(int id, BanAppealPlace place, ulong? number)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetBanAppealPlaceAsync(id, place, number));
    }

    public Task<bool> SetBanAppealPublicReasonAsync(int id, string reason)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetBanAppealPublicReasonAsync(id, reason));
    }

    public Task<bool> RemoveBanAppealPostsAsync(ulong discord)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.RemoveBanAppealPostsAsync(discord));
    }

    public Task<int> TakeOverBanAppealsAsync(ulong guild)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.TakeOverBanAppealsAsync(guild));
    }

    public Task<bool> FinishBanAppealAsync(int id, DateTimeOffset now)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.FinishBanAppealAsync(id, now));
    }

    public Task<bool> DecideBanAppealAsync(int id, BanAppealDecision decision, DateTimeOffset now)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.DecideBanAppealAsync(id, decision, now));
    }

    public Task SetBanAppealAppliedAsync(int id, DateTimeOffset now)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.SetBanAppealAppliedAsync(id, now));
    }

    public Task<bool> AllowBanAppealAsync(int id, NetUserId by, string reason, DateTimeOffset now)
    {
        DbWriteOpsMetric.Inc();
        return RunDbCommand(() => _db.AllowBanAppealAsync(id, by, reason, now));
    }
}
