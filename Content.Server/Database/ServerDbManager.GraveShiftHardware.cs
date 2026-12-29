// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Shared.Database;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

// GraveShift: who else a ban of a computer would hit.
public partial interface IServerDbManager
{
    /// <summary>
    /// Every account that came in last from the computer with this hardware number.
    /// </summary>
    Task<List<NetUserId>> GetAccountsByHardwareAsync(ImmutableTypedHwid hardware);
}

public sealed partial class ServerDbManager
{
    public Task<List<NetUserId>> GetAccountsByHardwareAsync(ImmutableTypedHwid hardware)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetAccountsByHardwareAsync(hardware));
    }
}

public abstract partial class ServerDbBase
{
    public async Task<List<NetUserId>> GetAccountsByHardwareAsync(ImmutableTypedHwid hardware)
    {
        await using var db = await GetDb();
        var number = hardware.Hwid.ToArray();
        var accounts = await db.DbContext.Player
            .Where(p => p.LastSeenHWId!.Type == hardware.Type && p.LastSeenHWId!.Hwid == number)
            .Select(p => p.UserId)
            .ToListAsync();
        return accounts.Select(account => new NetUserId(account)).ToList();
    }
}
