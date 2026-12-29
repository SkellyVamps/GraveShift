// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared.Database;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Enums;
using Robust.Shared.Network;

namespace Content.Server.Administration.Managers;

/// <summary>
/// What came of <see cref="IBanManager.PardonBan"/> or <see cref="IBanManager.ShortenBan"/>.
/// </summary>
public enum ChangeBanStatus
{
    Done,

    /// <summary>
    /// There is no ban with this number.
    /// </summary>
    NotFound,

    /// <summary>
    /// Somebody has lifted it already.
    /// </summary>
    AlreadyLifted,

    /// <summary>
    /// Its time is up already.
    /// </summary>
    Over,

    /// <summary>
    /// The new end is not earlier than the old one, or not in the future.
    /// </summary>
    BadEnd,
}

// Bans for callers who need to know what came of it, such as the Discord bot.
public partial interface IBanManager
{
    /// <summary>
    /// Like <see cref="CreateServerBan(CreateServerBanInfo)"/>, but it can be awaited and returns the ban with its number.
    /// </summary>
    Task<BanDef> CreateServerBanAsync(CreateServerBanInfo banInfo);

    /// <summary>
    /// Like <see cref="CreateRoleBan"/>, but it can be awaited and returns the ban with its number.
    /// </summary>
    Task<BanDef> CreateRoleBanAsync(CreateRoleBanInfo banInfo);

    /// <summary>
    /// Lifts a server ban or a role ban. Lifted and ended bans stay as they are.
    /// </summary>
    Task<ChangeBanStatus> PardonBan(int banId, NetUserId? unbanningAdmin);

    /// <summary>
    /// Lets a server ban or a role ban end earlier. Everything else about it stays.
    /// </summary>
    /// <param name="end">It must be in the future and before the end that the ban has now.</param>
    Task<ChangeBanStatus> ShortenBan(int banId, DateTimeOffset end, NetUserId editedBy);
}

public sealed partial class BanManager
{
    public async Task<ChangeBanStatus> PardonBan(int banId, NetUserId? unbanningAdmin)
    {
        var (ban, status) = await FindActiveBan(banId);
        if (ban == null)
            return status;

        try
        {
            await _db.AddUnbanAsync(new UnbanDef(banId, unbanningAdmin, DateTimeOffset.Now));
        }
        catch (DbUpdateException)
        {
            // The database keeps one lift for each ban. If somebody else was faster, theirs counts.
            if ((await _db.GetBanAsync(banId))?.Unban == null)
                throw;

            return ChangeBanStatus.AlreadyLifted;
        }

        ReplaceRoleBan(ban, null);
        return ChangeBanStatus.Done;
    }

    public async Task<ChangeBanStatus> ShortenBan(int banId, DateTimeOffset end, NetUserId editedBy)
    {
        var (ban, status) = await FindActiveBan(banId);
        if (ban == null)
            return status;

        var now = DateTimeOffset.Now;
        if (end <= now || ban.ExpirationTime <= end)
            return ChangeBanStatus.BadEnd;

        // It writes all of these, so what stays must be handed in too.
        await _db.EditBan(banId, ban.Reason, ban.Severity, end, editedBy, now);
        ReplaceRoleBan(ban, await _db.GetBanAsync(banId));
        return ChangeBanStatus.Done;
    }

    private async Task<(BanDef? Ban, ChangeBanStatus Status)> FindActiveBan(int banId)
    {
        if (await _db.GetBanAsync(banId) is not { } ban)
            return (null, ChangeBanStatus.NotFound);

        if (ban.Unban != null)
            return (null, ChangeBanStatus.AlreadyLifted);

        return ban.ExpirationTime <= DateTimeOffset.Now
            ? (null, ChangeBanStatus.Over)
            : (ban, ChangeBanStatus.Done);
    }

    /// <summary>
    /// Role bans of connected players are also kept in memory, and their clients know them.
    /// </summary>
    private void ReplaceRoleBan(BanDef old, BanDef? changed)
    {
        if (old.Type != BanType.Role)
            return;

        // Not only those whom the ban names: it also counts for players who came in from the same address or computer.
        foreach (var (session, bans) in _cachedRoleBans)
        {
            if (bans.RemoveAll(ban => ban.Id == old.Id) == 0)
                continue;

            if (changed != null)
                bans.Add(changed);
            if (session.Status != SessionStatus.Disconnected)
                SendRoleBans(session);
        }
    }
}
