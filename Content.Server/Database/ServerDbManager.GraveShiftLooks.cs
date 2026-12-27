// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading;
using System.Threading.Tasks;

namespace Content.Server.Database;

// GraveShift: reading the characters of all players, to check the conversion of their looks.
public partial interface IServerDbManager
{
    /// <inheritdoc cref="ServerDbBase.GetCharactersAsync"/>
    Task<List<Profile>> GetCharactersAsync(int after, int count, CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public Task<List<Profile>> GetCharactersAsync(int after, int count, CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetCharactersAsync(after, count, cancel));
    }
}
