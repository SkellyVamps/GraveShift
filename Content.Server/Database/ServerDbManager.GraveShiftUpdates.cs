// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Updates;
using Content.Server._GraveShift.Database;

namespace Content.Server.Database;

/// <summary>
/// What an update has to know about the database.
/// </summary>
/// <param name="Steps">The names of all steps (migrations) that were made in it, in order.</param>
/// <param name="PostgresMajor">The major version of the PostgreSQL server, such as 16. Null for SQLite.</param>
public sealed record DatabaseSteps(IReadOnlyList<string> Steps, int? PostgresMajor);

// GraveShift: what an update of the server has to know about the database.
public partial interface IServerDbManager
{
    /// <summary>
    /// Which database is used since the start, see <see cref="DatabaseGate.Identity"/>. It is DATABASE in the order for the start script.
    /// </summary>
    string DatabaseIdentity { get; }

    /// <summary>
    /// How PostgreSQL is reached since the start, with the password. Null for SQLite.
    /// </summary>
    PostgresSettings? PostgresSettings { get; }

    /// <inheritdoc cref="ServerDbBase.GetDatabaseStepsAsync"/>
    Task<DatabaseSteps> GetDatabaseStepsAsync(CancellationToken cancel = default);
}

public sealed partial class ServerDbManager
{
    public string DatabaseIdentity { get; private set; } = string.Empty;

    public PostgresSettings? PostgresSettings { get; private set; }

    public Task<DatabaseSteps> GetDatabaseStepsAsync(CancellationToken cancel = default)
    {
        DbReadOpsMetric.Inc();
        return RunDbCommand(() => _db.GetDatabaseStepsAsync(cancel));
    }

    /// <summary>
    /// Keeps the settings for later and adds the encryption to the connection.
    /// </summary>
    private string UsePostgresSettings(string connectionString)
    {
        PostgresSettings = PostgresSettings.Read(_cfg);
        if (PostgresSettings.RootCertificate == null && _cfg.GetCVar(UpdateCVars.DatabaseSslRootCertificate) != string.Empty)
        {
            _sawmill.Warning($"{UpdateCVars.DatabaseSslRootCertificate.Name} is not used, because {UpdateCVars.DatabaseSslMode.Name} is not \"{PostgresSettings.VerifyFull}\". Nobody checks who answers as the database.");
        }

        return PostgresSettings.Encrypt(connectionString);
    }
}
