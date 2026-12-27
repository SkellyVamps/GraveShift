// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

// GraveShift: reading the characters of all players, to check the conversion of their looks.
public abstract partial class ServerDbBase
{
    /// <summary>
    /// Some characters of all players in the order of their numbers, with their owners but without jobs, traits and loadouts.
    /// Changes to them are never saved.
    /// </summary>
    /// <param name="after">The number of the last character that was read before, or 0.</param>
    /// <param name="count">How many to read at most.</param>
    /// <param name="cancel">Stops the reading.</param>
    public async Task<List<Profile>> GetCharactersAsync(int after, int count, CancellationToken cancel = default)
    {
        await using var db = await GetDb(cancel);

        return await db.DbContext.Profile
            .AsNoTracking()
            .Include(profile => profile.Preference)
            .Where(profile => profile.Id > after)
            .OrderBy(profile => profile.Id)
            .Take(count)
            .ToListAsync(cancel);
    }
}
