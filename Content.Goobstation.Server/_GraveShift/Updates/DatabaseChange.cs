// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server._GraveShift.Database;
using Content.Server.Database;

namespace Content.Goobstation.Server._GraveShift.Updates;

/// <summary>
/// What a release would do with our database.
/// </summary>
public enum DatabaseChangeKind : byte
{
    /// <summary>Nothing. No copy is needed.</summary>
    None,

    /// <summary>It adds steps. The script saves a copy first.</summary>
    Steps,

    /// <summary>
    /// It adds no step, but one that was made already has other contents in the release than in the running version. The database may not be
    /// what the release expects, so staff are warned and a copy is saved.
    /// </summary>
    OtherContents,

    /// <summary>The database has steps that the release does not know, so it is older or from another line of code. Can't be installed.</summary>
    Unknown,

    /// <summary>It has other steps, but the database is SQLite, for which there is no copy. Can't be installed.</summary>
    Sqlite,

    /// <summary>A copy is needed, but the running version has no programs for this PostgreSQL. Can't be installed.</summary>
    NoPrograms,
}

/// <param name="Kind">The table in Docs/Designs/auto-update-technical.md, 3.2.</param>
/// <param name="Steps">The new steps, or for <see cref="DatabaseChangeKind.Unknown"/> those that the release does not know.</param>
/// <param name="Changed">Steps with other contents than in the running version. Can be there together with new steps.</param>
public sealed record DatabaseChange(DatabaseChangeKind Kind, IReadOnlyList<string> Steps, IReadOnlyList<string> Changed)
{
    public bool CanInstall => Kind is DatabaseChangeKind.None or DatabaseChangeKind.Steps or DatabaseChangeKind.OtherContents;

    public bool NeedsCopy => Kind is DatabaseChangeKind.Steps or DatabaseChangeKind.OtherContents;

    /// <param name="database">What was made in the database.</param>
    /// <param name="running">The version in use.</param>
    public static DatabaseChange Compare(DatabaseSteps database, ReleaseInfo release, ReleaseInfo running)
    {
        var old = running.Migrations.ToDictionary(m => m.Id, m => m.Checksum, StringComparer.OrdinalIgnoreCase);
        var changed = release.Migrations.Where(m => old.TryGetValue(m.Id, out var sum) && sum != m.Checksum).Select(m => m.Id).ToList();
        var known = release.Migrations.Select(m => m.Id).ToList();

        // The steps for SQLite have other names, so there only the two versions can be compared.
        if (database.PostgresMajor is not { } major)
        {
            var other = known.Except(old.Keys, StringComparer.OrdinalIgnoreCase).Concat(old.Keys.Except(known, StringComparer.OrdinalIgnoreCase)).ToList();
            return new DatabaseChange(other.Count + changed.Count > 0 ? DatabaseChangeKind.Sqlite : DatabaseChangeKind.None, other, changed);
        }

        // As in DatabaseGate, or the new version would refuse a database that was accepted here.
        var unknown = database.Steps.Except(known.Concat(DatabaseGate.WithdrawnSteps), StringComparer.OrdinalIgnoreCase).ToList();
        if (unknown.Count > 0)
            return new DatabaseChange(DatabaseChangeKind.Unknown, unknown, changed);

        var steps = known.Except(database.Steps, StringComparer.OrdinalIgnoreCase).ToList();
        if (steps.Count + changed.Count == 0)
            return new DatabaseChange(DatabaseChangeKind.None, steps, changed);

        // The copy is made with the programs of the version in use, see "dump" in start.sh. Going back uses those of the version before.
        if (!running.Postgres.Contains(major))
            return new DatabaseChange(DatabaseChangeKind.NoPrograms, steps, changed);

        return new DatabaseChange(steps.Count > 0 ? DatabaseChangeKind.Steps : DatabaseChangeKind.OtherContents, steps, changed);
    }
}
