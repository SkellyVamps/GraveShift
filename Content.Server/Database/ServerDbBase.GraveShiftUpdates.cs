// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

// GraveShift: what an update of the server has to know about the database.
public abstract partial class ServerDbBase
{
    /// <summary>
    /// Reads which steps (migrations) were made in the database, and on PostgreSQL its major version. Changes nothing.
    /// </summary>
    public async Task<DatabaseSteps> GetDatabaseStepsAsync(CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        var database = db.DbContext.Database;
        var steps = await database.GetAppliedMigrationsAsync(cancel);
        int? major = null;
        if (database.IsNpgsql())
        {
            // 160004 is 16.4.
            major = await database
                .SqlQueryRaw<int>("""SELECT current_setting('server_version_num')::int / 10000 AS "Value" """)
                .SingleAsync(cancel);
        }

        return new DatabaseSteps(steps.ToList(), major);
    }
}
