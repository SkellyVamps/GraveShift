// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Data;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Updates;
using Content.Shared.CCVar;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Server._GraveShift.Database;

/// <summary>
/// Checks that a version makes before it changes the database: can it be reached, is it the right one, does this version know
/// everything in it, and was it copied. If not, the reason is left for the start script and the game ends without having changed anything.
/// See Docs/Designs/auto-update-technical.md, 5.2.
/// </summary>
/// <remarks>
/// Without the start script (another way of hosting, a developer's computer, tests) nothing waits and only the check for a newer
/// database is made.
/// </remarks>
public sealed class DatabaseGate
{
    // The words that start.sh knows.
    public const string Unreachable = "unreachable";
    public const string NewerDatabase = "newer-database";
    public const string OtherDatabase = "other-database";
    public const string NoCopy = "no-copy";

    /// <summary>
    /// Steps that once were in Goob's or our code and were taken out again. A database can still have them, and that does no harm.
    /// A step belongs here only if this version runs well with what it has left behind.
    /// </summary>
    public static readonly IReadOnlyList<string> WithdrawnSteps =
    [
        // Goob, 2025-07-13 to 2025-09-10. It has only made the table goob_spiders, which nothing uses.
        "20250705002611_SpiderFriend",
    ];

    private readonly ISawmill _log;
    private readonly UpdateMarks? _marks;
    private readonly IDatabaseGateHost? _host;
    private readonly DatabaseGateTimes _times;
    private readonly bool _allowNewer;

    /// <param name="log">Gets lines for the console, never with a user name or password.</param>
    /// <param name="marks">Null if the server was not started by the start script.</param>
    /// <param name="host">Null: the game is not ended, there is only an exception.</param>
    /// <param name="times">Null: the normal times.</param>
    /// <param name="allowNewer">See <see cref="UpdateCVars.AllowNewerDatabase"/>.</param>
    public DatabaseGate(
        ISawmill log,
        UpdateMarks? marks = null,
        IDatabaseGateHost? host = null,
        DatabaseGateTimes? times = null,
        bool allowNewer = false)
    {
        _log = log;
        _marks = marks;
        _host = host;
        _times = times ?? new DatabaseGateTimes();
        _allowNewer = allowNewer;
    }

    public static DatabaseGate ForThisServer(IConfigurationManager cfg, ILogManager log)
    {
        return new DatabaseGate(log.GetSawmill("db.gate"),
            UpdateMarks.FromEnvironment(),
            new DatabaseGateHost(),
            allowNewer: cfg.GetCVar(UpdateCVars.AllowNewerDatabase));
    }

    /// <summary>
    /// Whether the server waits for a database that can't be reached.
    /// </summary>
    public bool Waits => _marks != null;

    /// <summary>
    /// A checksum that says which database is set, without the user and the password. It is DATABASE in the order for an update.
    /// </summary>
    public static string Identity(IConfigurationManager cfg)
    {
        var engine = cfg.GetCVar(CCVars.DatabaseEngine).ToLowerInvariant();
        return engine == "postgres"
            ? Identity(engine,
                cfg.GetCVar(CCVars.DatabasePgHost).Trim().ToLowerInvariant(),
                cfg.GetCVar(CCVars.DatabasePgPort).ToString(),
                cfg.GetCVar(CCVars.DatabasePgDatabase))
            : Identity(engine, cfg.GetCVar(CCVars.DatabaseSqliteDbPath));
    }

    private static string Identity(params string[] parts)
    {
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', parts))));
    }

    /// <summary>
    /// On trial: is this the database for which the update was approved? Comes before the choice between PostgreSQL and SQLite,
    /// because a lost config would mean an empty SQLite database.
    /// </summary>
    /// <param name="identity">See <see cref="Identity(IConfigurationManager)"/>.</param>
    public void CheckIdentity(string identity)
    {
        if (_marks is { OnTrial: true } && _marks.Database != identity)
        {
            throw Refuse(OtherDatabase,
                "The database settings are not those from before the update. They can come from the config file, the environment or the start command.");
        }
    }

    /// <summary>
    /// Makes all other checks and then brings the database to this version.
    /// </summary>
    public async Task Migrate(DbContext db)
    {
        var applied = await ReadSteps(db);
        var known = db.Database.GetMigrations().ToList();

        var unknown = applied.Except(known.Concat(WithdrawnSteps), StringComparer.OrdinalIgnoreCase).ToList();
        if (unknown.Count > 0)
        {
            var names = string.Join(", ", unknown.Take(5)) + (unknown.Count > 5 ? ", ..." : string.Empty);
            if (!_allowNewer)
            {
                throw Refuse(NewerDatabase,
                    $"The database was changed by a newer or different version. This version does not know {Steps(unknown.Count)} of it: {names}. Use that version again, or the copy from before.");
            }

            _log.Warning($"This version does not know {Steps(unknown.Count)} of the database: {names}. It starts because {UpdateCVars.AllowNewerDatabase.Name} is set.");
        }

        var pending = known.Except(applied, StringComparer.OrdinalIgnoreCase).Count();
        var trial = _marks is { OnTrial: true } ? _marks : null;
        if (pending > 0 && trial is { HasCopy: false })
            throw Refuse(NoCopy, $"This version has to change the database in {Steps(pending)}, but no copy was made before the update.");

        // One command may take long on a big database. If it is cut off, it fails again at every start.
        db.Database.SetCommandTimeout(_times.MigrationLimit);
        if (pending > 0)
        {
            _log.Info($"Changing the database, {Steps(pending)}. This can take a while.");
            SetMigrating(trial, true);
        }

        try
        {
            await db.Database.MigrateAsync();
        }
        catch
        {
            if (pending > 0)
                SetMigrating(trial, false);
            throw;
        }

        // After success the mark stays until the next start. The script counts the time from the start of the game, so without the
        // mark it would end this version right after long steps, while it still loads its first lobby.
    }

    /// <summary>
    /// The steps that were already made in the database. With the start script this waits until the database can be reached.
    /// </summary>
    private async Task<List<string>> ReadSteps(DbContext db)
    {
        // Not disposed: Stop may still come from another thread.
        var stop = new CancellationTokenSource();
        using var handler = Waits ? _host?.OnStop(() => _ = stop.CancelAsync()) : null;

        // The connection itself is opened, not through the context, which would write a long error each time.
        var connection = db.Database.GetDbConnection();
        var waited = RStopwatch.StartNew();
        var nextNews = TimeSpan.Zero;
        while (true)
        {
            var opened = false;
            Exception error;
            try
            {
                // Npgsql doesn't look at the token while it waits for the first answer, so Stop must not wait for it.
                await connection.OpenAsync(stop.Token).WaitAsync(stop.Token);
                opened = true;
                var steps = await ReadSteps(connection, stop.Token);
                stop.Token.ThrowIfCancellationRequested();
                if (nextNews > TimeSpan.Zero)
                    _log.Info("The database can be reached again.");
                return steps;
            }
            catch (Exception) when (stop.IsCancellationRequested)
            {
                throw Stopped();
            }
            catch (Exception e)
            {
                error = e;
                if (!Waits)
                {
                    // PostgreSQL has no database with that name. As always, it is made by the first step.
                    if (e is PostgresException { SqlState: PostgresErrorCodes.InvalidCatalogName })
                        return [];
                    throw;
                }

                if (opened && !IsWorthWaiting(e))
                    throw;
            }
            finally
            {
                // Only after Stop it can still be connecting, and then it can't be closed.
                if (connection.State != ConnectionState.Connecting)
                    await connection.CloseAsync();
            }

            if (!IsWorthWaiting(error))
                throw Refuse(Unreachable, $"The database cannot be used: {Describe(error)}. Waiting would not help.");

            if (waited.Elapsed >= _times.Wait)
                throw Refuse(Unreachable, $"The database cannot be reached: {Describe(error)}. Waited {Minutes(waited.Elapsed)} minutes.");

            if (waited.Elapsed >= nextNews)
            {
                _log.Warning(nextNews == TimeSpan.Zero
                    ? $"The database cannot be reached: {Describe(error)}. Trying again for up to {Minutes(_times.Wait)} minutes. Stop ends this."
                    : $"Still waiting for the database, {Minutes(waited.Elapsed)} of {Minutes(_times.Wait)} minutes: {Describe(error)}.");
                nextNews = waited.Elapsed + _times.News;
            }

            try
            {
                await Task.Delay(_times.Interval, stop.Token);
            }
            catch (OperationCanceledException)
            {
                throw Stopped();
            }
        }
    }

    private static async Task<List<string>> ReadSteps(DbConnection connection, CancellationToken cancel)
    {
        await using var command = connection.CreateCommand();
        // An empty database doesn't have the list yet.
        command.CommandText = """SELECT to_regclass('"__EFMigrationsHistory"') IS NOT NULL""";
        if (await command.ExecuteScalarAsync(cancel) is not true)
            return [];

        command.CommandText = """SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY "MigrationId" """;
        await using var reader = await command.ExecuteReaderAsync(cancel);
        var steps = new List<string>();
        while (await reader.ReadAsync(cancel))
        {
            steps.Add(reader.GetString(0));
        }

        return steps;
    }

    /// <summary>
    /// Whether the database may be back by itself later. Not so with a wrong password or name: there PostgreSQL has answered.
    /// </summary>
    private static bool IsWorthWaiting(Exception? error)
    {
        return error switch
        {
            null => false,
            // Connection lost, too little memory or too many connections, starting or stopping, trouble with the system.
            PostgresException answer => answer.SqlState.Length == 5 && answer.SqlState[..2] is "08" or "53" or "57" or "58",
            AggregateException several => several.InnerExceptions.Any(IsWorthWaiting),
            SocketException or IOException or TimeoutException => true,
            _ => IsWorthWaiting(error.InnerException),
        };
    }

    /// <summary>
    /// In our own words, because the texts of the errors can contain the user name and parts of the settings.
    /// </summary>
    private static string Describe(Exception error)
    {
        for (var e = error; e != null; e = e.InnerException)
        {
            switch (e)
            {
                case PostgresException { SqlState: PostgresErrorCodes.InvalidPassword or PostgresErrorCodes.InvalidAuthorizationSpecification }:
                    return "it refuses the user or the password";
                case PostgresException { SqlState: PostgresErrorCodes.InvalidCatalogName }:
                    return "it has no database with the name that is set";
                case PostgresException { SqlState: PostgresErrorCodes.CannotConnectNow }:
                    return "it is starting or stopping";
                case PostgresException { SqlState: PostgresErrorCodes.TooManyConnections }:
                    return "it has too many connections";
                case PostgresException answer:
                    return $"it answers with error {answer.SqlState}";
                case SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.TryAgain or SocketError.NoData }:
                    return "the name of its host is not known";
                case SocketException { SocketErrorCode: SocketError.ConnectionRefused }:
                    return "nothing answers at its address";
                case SocketException socket:
                    return $"the network says {socket.SocketErrorCode}";
                case TimeoutException:
                    return "it does not answer in time";
            }
        }

        return error.InnerException == null && error is NpgsqlException
            ? "the password is missing or the connection settings do not fit"
            : "the connection failed";
    }

    private static string Steps(int count)
    {
        return count == 1 ? "1 step" : $"{count} steps";
    }

    private static int Minutes(TimeSpan time)
    {
        return (int) Math.Round(time.TotalMinutes);
    }

    /// <summary>
    /// Ends the game before anything was changed. Without the program around it, the exception does that.
    /// </summary>
    private Exception Refuse(string reason, string text)
    {
        _log.Error($"The game does not start ({reason}). {text} The database was not changed.");
        try
        {
            _marks?.WriteRefusal(reason);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.Error($"The reason could not be written for the start script: {e.Message}");
        }

        _host?.End(1);
        return new DatabaseRefusedException(reason, text);
    }

    private Exception Stopped()
    {
        _log.Info("Stopped while waiting for the database.");
        _host?.End(0);
        return new OperationCanceledException("Stopped while waiting for the database.");
    }

    private void SetMigrating(UpdateMarks? trial, bool migrating)
    {
        try
        {
            trial?.SetMigrating(migrating);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // It only gives more time. A full disk must not stop a healthy version.
            _log.Warning($"The mark for the start script could not be changed: {e.Message}");
        }
    }
}

/// <summary>
/// Shorter in tests.
/// </summary>
public sealed record DatabaseGateTimes
{
    /// <summary>
    /// How long to wait for the database. The start script says something after 11 minutes, so this has to be shorter.
    /// </summary>
    public TimeSpan Wait { get; init; } = TimeSpan.FromMinutes(10);

    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Between two lines on the console while waiting.
    /// </summary>
    public TimeSpan News { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How long one command may take while the database is changed. Normally it is 30 seconds.
    /// </summary>
    public TimeSpan MigrationLimit { get; init; } = TimeSpan.FromMinutes(60);
}

public sealed class DatabaseRefusedException(string reason, string text) : Exception($"{reason}: {text}")
{
    public string Reason { get; } = reason;
}
