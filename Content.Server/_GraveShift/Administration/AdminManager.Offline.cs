// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server.Administration.Managers;

/// <summary>
/// The admin entry of an account as it is in the database, whether the account is connected or not.
/// </summary>
/// <param name="Data">
/// Rights and title, worked out exactly as at a login. Null for suspended staff, who have no rights.
/// <see cref="AdminData.Active"/> is false for somebody who stepped down in the game. By the owner's decision they keep their rights on Discord.
/// </param>
/// <param name="RankId">The rank in the database, if there is one.</param>
/// <param name="EntryFlags">
/// The rights of the rank and the entry's own ones together, without what the entry takes away, also for suspended staff.
/// Somebody who lacks any of these may not change this account. The permissions panel compares the same.
/// </param>
/// <param name="Suspended">Whether the entry is suspended.</param>
public sealed record OfflineAdminData(AdminData? Data, int? RankId, AdminFlags EntryFlags, bool Suspended);

public partial interface IAdminManager
{
    /// <summary>
    /// Reads the admin entry of an account from the database, every time anew. Null if there is none.
    /// </summary>
    /// <remarks>
    /// Hosts by "console.loginlocal", "console.login_host_user" or "promotehost" have no entry. For somebody who is connected, ask
    /// <see cref="Content.Shared.Administration.Managers.ISharedAdminManager.GetAdminData(Robust.Shared.Player.ICommonSession, bool)"/> first.
    /// </remarks>
    Task<OfflineAdminData?> GetAdminDataOffline(NetUserId user);

    /// <summary>
    /// Whether the game makes somebody a host at their login without looking at their admin entry, also while they are away.
    /// </summary>
    /// <remarks>
    /// A host by "console.loginlocal" is only known from their first login after a start of the server until it stops.
    /// </remarks>
    Task<bool> IsHostWithoutEntry(NetUserId user);
}

public sealed partial class AdminManager
{
    /// <summary>
    /// Who came in from the computer of the server.
    /// </summary>
    private readonly HashSet<NetUserId> _localPlayers = new();

    public async Task<bool> IsHostWithoutEntry(NetUserId user)
    {
        if (_promotedPlayers.Contains(user) || _localPlayers.Contains(user) && _cfg.GetCVar(CCVars.ConsoleLoginLocal))
            return true;

        var name = _cfg.GetCVar(CCVars.ConsoleLoginHostUser);
        return name != string.Empty && (await _dbManager.GetPlayerRecordByUserId(user))?.LastSeenUserName == name;
    }

    private void RememberHost(ICommonSession session)
    {
        if (IsLocal(session))
            _localPlayers.Add(session.UserId);
    }

    public async Task<OfflineAdminData?> GetAdminDataOffline(NetUserId user)
    {
        if (await _dbManager.GetAdminDataForAsync(user) is not { } entry)
            return null;

        var flags = AdminFlagsHelper.NamesToFlags(entry.Flags.Where(f => !f.Negative).Select(f => f.Flag));
        if (entry.AdminRank != null)
            flags |= AdminFlagsHelper.NamesToFlags(entry.AdminRank.Flags.Select(f => f.Flag));

        return new OfflineAdminData(entry.Suspended ? null : MakeAdminData(entry), entry.AdminRankId, flags, entry.Suspended);
    }

    /// <summary>
    /// Works out rights and title from an entry in the database. It is the only place for this, so that a login and
    /// <see cref="GetAdminDataOffline"/> never differ. The code is official and was moved here unchanged.
    /// </summary>
    private AdminData MakeAdminData(Admin dbData)
    {
        var flags = AdminFlags.None;

        if (dbData.AdminRank != null)
        {
            flags = AdminFlagsHelper.NamesToFlags(dbData.AdminRank.Flags.Select(p => p.Flag));
        }

        foreach (var dbFlag in dbData.Flags)
        {
            var flag = AdminFlagsHelper.NameToFlag(dbFlag.Flag);
            if (dbFlag.Negative)
            {
                flags &= ~flag;
            }
            else
            {
                flags |= flag;
            }
        }

        var data = new AdminData
        {
            Flags = flags,
            Active = !dbData.Deadminned,
        };

        if (dbData.Title != null && _cfg.GetCVar(CCVars.AdminUseCustomNamesAdminRank))
        {
            data.Title = dbData.Title;
        }
        else if (dbData.AdminRank != null)
        {
            data.Title = dbData.AdminRank.Name;
        }

        return data;
    }
}
