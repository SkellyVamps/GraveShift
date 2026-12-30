// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Content.Server.Database;
using Content.Shared.Humanoid.Markings;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using NpgsqlTypes;
using Robust.Shared.Configuration;
using Robust.Shared.Log;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// An empty database of its own for one test, made and read by the game's real database code. Removed at the end.
/// </summary>
public sealed class CharacterDatabase : IAsyncDisposable
{
    /// <summary>
    /// The live server uses PostgreSQL. Set this environment variable to a connection string (for example
    /// "Host=127.0.0.1;Port=5432;Username=postgres;Password=...") to run the tests of saved characters there too. The user must be
    /// allowed to create databases: every test makes a new one and drops it, and touches no other.
    /// </summary>
    public const string PostgresVariable = "GRAVESHIFT_TEST_POSTGRES";

    public const string Sqlite = "SQLite";
    public const string Postgres = "PostgreSQL";

    private const string MarkingsColumn = "markings";
    private const string FavoritesColumn = "construction_favorites";

    private static string? PostgresServer => Environment.GetEnvironmentVariable(PostgresVariable) is { Length: > 0 } text ? text : null;

    public static IEnumerable<string> Engines => PostgresServer == null ? [Sqlite] : [Sqlite, Postgres];

    private readonly string _engine;
    private readonly string _name;
    private readonly IConfigurationManager _cfg;
    private readonly ILogManager _log;
    private readonly MarkingManager _markings;
    private readonly List<ServerDbBase> _opened = [];

    /// <summary>
    /// How to reach the database. For SQLite it is a file, so that opening it again really reads what was saved.
    /// </summary>
    public string ConnectionString { get; }

    private CharacterDatabase(string engine, IConfigurationManager cfg, ILogManager log, MarkingManager markings)
    {
        _markings = markings;
        _engine = engine;
        _cfg = cfg;
        _log = log;
        _name = $"graveshift_test_{Guid.NewGuid():N}";
        ConnectionString = engine == Postgres
            ? new NpgsqlConnectionStringBuilder(PostgresServer) { Database = _name }.ConnectionString
            : new SqliteConnectionStringBuilder { DataSource = Path.Combine(Path.GetTempPath(), $"{_name}.db"), Pooling = false }.ConnectionString;
    }

    public static async Task<CharacterDatabase> Create(string engine, IConfigurationManager cfg, ILogManager log, MarkingManager markings)
    {
        var database = new CharacterDatabase(engine, cfg, log, markings);
        if (engine == Postgres)
            await PostgresCommand($"CREATE DATABASE {database._name}");
        return database;
    }

    /// <summary>
    /// Opens the database as the server does when it starts, which also creates or updates its tables.
    /// </summary>
    /// <param name="threads">
    /// Whether SQLite works as on a real server, where several commands run at the same time. PostgreSQL always does.
    /// </param>
    public ServerDbBase Open(bool threads = false)
    {
        var log = _log.GetSawmill("db.op");
        ServerDbBase db;
        if (_engine == Postgres)
        {
            var options = new DbContextOptionsBuilder<PostgresServerDbContext>().UseNpgsql(ConnectionString).Options;
            db = new ServerDbPostgres(options, ConnectionString, _cfg, log, _log.GetSawmill("db.notify"), _markings);
        }
        else
        {
            db = new ServerDbSqlite(() => new DbContextOptionsBuilder<SqliteServerDbContext>().UseSqlite(ConnectionString).Options,
                // Not in memory, but only then may it work without threads of its own.
                !threads,
                _cfg,
                !threads,
                log,
                false,
                _markings);
        }

        _opened.Add(db);
        return db;
    }

    /// <summary>
    /// The game's own model of the database, to read and change characters past the game's functions.
    /// </summary>
    public ServerDbContext OpenContext()
    {
        return _engine == Postgres
            ? new PostgresServerDbContext(new DbContextOptionsBuilder<PostgresServerDbContext>().UseNpgsql(ConnectionString).Options)
            : new SqliteServerDbContext(new DbContextOptionsBuilder<SqliteServerDbContext>().UseSqlite(ConnectionString).Options);
    }

    /// <summary>
    /// Brings the tables to what they were after a migration, forwards or back.
    /// </summary>
    /// <param name="name">The name of the migration, without its date.</param>
    public async Task Migrate(string name)
    {
        await using var context = OpenContext();
        var migration = context.Database.GetMigrations().Single(id => id.EndsWith($"_{name}", StringComparison.Ordinal));
        await context.GetService<IMigrator>().MigrateAsync(migration);
    }

    public async Task<DbConnection> Connect()
    {
        DbConnection connection = _engine == Postgres ? new NpgsqlConnection(ConnectionString) : new SqliteConnection(ConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    /// <summary>
    /// Writes rows that were recorded as text (table, then rows, then column and value) into the tables, past the game's code.
    /// Columns that a row doesn't name get their default, as they do when a new version adds them to an old database.
    /// </summary>
    public async Task Insert(Dictionary<string, List<Dictionary<string, string?>>> tables)
    {
        await using var connection = await Connect();
        await using var transaction = await connection.BeginTransactionAsync();
        foreach (var (table, rows) in tables)
        {
            foreach (var row in rows)
            {
                await using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = $"INSERT INTO {table} ({string.Join(", ", row.Keys)}) VALUES ({string.Join(", ", row.Keys.Select(column => $"@{column}"))})";
                foreach (var (column, value) in row)
                {
                    command.Parameters.Add(MakeParameter(column, value));
                }

                await command.ExecuteNonQueryAsync();
            }

            // The rows bring their own numbers, so the counter for new ones has to follow.
            if (_engine != Postgres || rows.Count == 0)
                continue;
            await using var counter = connection.CreateCommand();
            counter.Transaction = transaction;
            var id = rows[0].Keys.First();
            counter.CommandText = $"SELECT setval(pg_get_serial_sequence('{table}', '{id}'), (SELECT max({id}) FROM {table}))";
            await counter.ExecuteScalarAsync();
        }

        await transaction.CommitAsync();
    }

    private DbParameter MakeParameter(string column, string? value)
    {
        if (_engine == Postgres)
        {
            // An untyped text becomes whatever the column holds. A list of texts is written with other brackets.
            if (column == FavoritesColumn)
                value = value?.Replace('[', '{').Replace(']', '}');
            return new NpgsqlParameter(column, NpgsqlDbType.Unknown) { Value = value ?? (object) DBNull.Value };
        }

        // SQLite keeps the list of markings as bytes.
        object stored = value == null ? DBNull.Value : column == MarkingsColumn ? Encoding.UTF8.GetBytes(value) : value;
        return new SqliteParameter(column, stored);
    }

    /// <summary>
    /// The rows of the table with the characters, by the character's name, as text that is the same for both kinds of database.
    /// </summary>
    public async Task<Dictionary<string, Dictionary<string, string?>>> ReadCharacterRows()
    {
        var result = new Dictionary<string, Dictionary<string, string?>>();
        await using var connection = await Connect();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM profile";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var row = new Dictionary<string, string?>();
            for (var i = 0; i < reader.FieldCount; i++)
            {
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null : ToText(reader.GetName(i), reader.GetValue(i));
            }

            result.Add(row["char_name"]!, row);
        }

        return result;
    }

    private static string ToText(string column, object value)
    {
        return value switch
        {
            byte[] bytes => ToText(column, Encoding.UTF8.GetString(bytes)),
            bool flag => flag ? "1" : "0",
            double number => ((float) number).ToString("R", System.Globalization.CultureInfo.InvariantCulture),
            float number => number.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
            // PostgreSQL adds spaces.
            string text when column == MarkingsColumn => JsonSerializer.Serialize(JsonSerializer.Deserialize<List<string>>(text)),
            _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)!,
        };
    }

    private static async Task PostgresCommand(string text)
    {
        await using var connection = new NpgsqlConnection(PostgresServer);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = text;
        await command.ExecuteNonQueryAsync();
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var db in _opened)
        {
            db.Shutdown();
        }

        if (_engine == Postgres)
        {
            await PostgresCommand($"DROP DATABASE {_name} WITH (FORCE)");
            return;
        }

        var path = new SqliteConnectionStringBuilder(ConnectionString).DataSource;
        foreach (var file in new[] { path, $"{path}-wal", $"{path}-shm" })
        {
            File.Delete(file);
        }
    }
}
