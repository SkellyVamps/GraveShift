// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Content.IntegrationTests.Tests._GraveShift.Body;
using Content.Server._GraveShift.Database;
using Content.Server.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using Robust.Shared.Log;
using Serilog.Events;

namespace Content.IntegrationTests.Tests._GraveShift.Updates;

/// <summary>
/// A server folder as start.sh makes it, in a temporary place, with version 41 in use.
/// </summary>
public sealed class UpdateFolder : IDisposable
{
    public const string Old = "graveshift-40";
    public const string Current = "graveshift-41";
    public const string Copy = "data/database-copies/20270103-201500_before_graveshift-41.sql.gz";
    public static readonly string Sum = new('a', 64);

    public string Home { get; } = Directory.CreateTempSubdirectory("graveshift_gate_").FullName;
    public UpdateMarks Marks { get; }

    public UpdateFolder()
    {
        Marks = new UpdateMarks(Home);
        Directory.CreateDirectory(At("update"));
        Write("versions/current.txt", $"{Current}\n");
    }

    public UpdateFolder Trial(string copy = Copy, string? database = null, string version = Current)
    {
        Write("update/trial/info", $"VERSION={version}\nPREVIOUS={Old}\nCOPY={copy}\nCOPY_SHA256=none\nDATABASE={database ?? Sum}\nCHANGED=yes\n");
        Write("update/trial/not-proven", "");
        return this;
    }

    public string At(string file) => Path.Combine(Home, file);

    public void Write(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(At(file))!);
        File.WriteAllText(At(file), text);
    }

    /// <summary>
    /// All files with "refused" in the name, with what is in them.
    /// </summary>
    public string[] Refusals => Directory.GetFiles(At("update"), "*refused*", SearchOption.AllDirectories)
        .Select(file => $"{Path.GetRelativePath(Home, file)}: {File.ReadAllText(file)}")
        .ToArray();

    public void Dispose()
    {
        Directory.Delete(Home, true);
    }
}

/// <summary>
/// Stands for the running program: notes how the game would have ended, and can press Stop.
/// </summary>
public sealed class FakeGateHost : IDatabaseGateHost
{
    public readonly List<int> Ends = [];
    public Action? Stop { get; private set; }

    public void End(int code)
    {
        Ends.Add(code);
    }

    public IDisposable OnStop(Action stop)
    {
        Stop = stop;
        return new StopHandler(this);
    }

    private sealed class StopHandler(FakeGateHost host) : IDisposable
    {
        public void Dispose()
        {
            host.Stop = null;
        }
    }
}

/// <summary>
/// Keeps the lines that would go to the console.
/// </summary>
public sealed class GateLog : ILogHandler
{
    private readonly ConcurrentQueue<string> _lines = new();

    public ISawmill Sawmill { get; }
    public string Text => string.Join('\n', _lines);

    public GateLog()
    {
        var log = new LogManager();
        log.RootSawmill.AddHandler(this);
        Sawmill = log.GetSawmill("db.gate");
    }

    void ILogHandler.Log(string sawmillName, LogEvent message)
    {
        _lines.Enqueue($"{message.Level} {message.RenderMessage()} {message.Exception}");
    }
}

/// <summary>
/// Something at the address of the database that is no PostgreSQL. It answers each connection with an error, or with nothing.
/// </summary>
public sealed class FakePostgres : IDisposable
{
    public const string Silent = "silent";
    public const string AsksForPassword = "asks for a password";

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly ConcurrentBag<TcpClient> _clients = [];
    private readonly string _answer;
    private int _connections;

    public int Port => ((IPEndPoint) _listener.LocalEndpoint).Port;
    public int Connections => _connections;

    /// <param name="answer">The code of an error, or one of the constants.</param>
    public FakePostgres(string answer)
    {
        _answer = answer;
        _listener.Start();
        _ = Accept();
    }

    /// <summary>
    /// A port on which nothing listens.
    /// </summary>
    public static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint) listener.LocalEndpoint).Port;
    }

    private async Task Accept()
    {
        try
        {
            while (true)
            {
                var client = await _listener.AcceptTcpClientAsync();
                Interlocked.Increment(ref _connections);
                _clients.Add(client);
                _ = Answer(client);
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException)
        {
            // Closed at the end of the test.
        }
    }

    private async Task Answer(TcpClient client)
    {
        try
        {
            if (_answer == Silent)
                return;

            var stream = client.GetStream();
            var head = new byte[8];
            while (true)
            {
                await stream.ReadExactlyAsync(head);
                await stream.ReadExactlyAsync(new byte[BinaryPrimitives.ReadInt32BigEndian(head) - 8]);
                // Only the start of a connection has the version 3 here. Questions for encryption come before it: no.
                if (BinaryPrimitives.ReadInt16BigEndian(head.AsSpan(4)) == 3)
                    break;
                await stream.WriteAsync("N"u8.ToArray());
            }

            var body = _answer == AsksForPassword
                ? new byte[] { 0, 0, 0, 3 }
                : Encoding.ASCII.GetBytes($"SFATAL\0VFATAL\0C{_answer}\0Mrefused for user secretuser\0\0");
            var message = new byte[5 + body.Length];
            message[0] = (byte) (_answer == AsksForPassword ? 'R' : 'E');
            BinaryPrimitives.WriteInt32BigEndian(message.AsSpan(1), 4 + body.Length);
            body.CopyTo(message, 5);
            await stream.WriteAsync(message);
            client.Client.Shutdown(SocketShutdown.Send);
        }
        catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException)
        {
            // The other side was faster.
        }
    }

    public void Dispose()
    {
        _listener.Stop();
        foreach (var client in _clients)
        {
            client.Dispose();
        }
    }
}

/// <summary>
/// Notes every command that is sent through the game's model of the database.
/// </summary>
public sealed class CommandRecorder(Func<string> state) : DbCommandInterceptor
{
    public readonly ConcurrentQueue<(string Text, int Limit, string State)> Commands = new();

    private void Note(DbCommand command)
    {
        Commands.Enqueue((command.CommandText, command.CommandTimeout, state()));
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData data,
        InterceptionResult<int> result,
        CancellationToken cancel = default)
    {
        Note(command);
        return base.NonQueryExecutingAsync(command, data, result, cancel);
    }
}

/// <summary>
/// The name of an empty PostgreSQL database for one test. The test can leave out <see cref="Create"/>. Removed at the end.
/// </summary>
public sealed class GateDatabase : IAsyncDisposable
{
    public static string? Server => Environment.GetEnvironmentVariable(CharacterDatabase.PostgresVariable) is { Length: > 0 } text ? text : null;

    public string Name { get; } = $"graveshift_gate_{Guid.NewGuid():N}";

    public string ConnectionString => Connection().ConnectionString;

    public NpgsqlConnectionStringBuilder Connection() => new(Server) { Database = Name, Pooling = false };

    public static PostgresServerDbContext Open(string connection, IInterceptor? interceptor = null)
    {
        var options = new DbContextOptionsBuilder<PostgresServerDbContext>().UseNpgsql(connection);
        if (interceptor != null)
            options.AddInterceptors(interceptor);
        return new PostgresServerDbContext(options.Options);
    }

    public PostgresServerDbContext Open(IInterceptor? interceptor = null) => Open(ConnectionString, interceptor);

    public Task Create() => Run(Server!, $"CREATE DATABASE {Name}");

    public async Task<bool> Exists() => await Ask<long>(Server!, $"SELECT count(*) FROM pg_database WHERE datname = '{Name}'") == 1;

    public Task Run(string text) => Run(ConnectionString, text);

    public Task<T> Ask<T>(string text) => Ask<T>(ConnectionString, text);

    /// <summary>
    /// The number of tables and all steps. If this is the same, nothing was changed by a migration.
    /// </summary>
    public async Task<string> State()
    {
        var tables = await Ask<long>("SELECT count(*) FROM pg_tables WHERE schemaname = 'public'");
        var steps = tables == 0 ? "" : await Ask<string>("""SELECT coalesce(string_agg("MigrationId", ',' ORDER BY "MigrationId"), '') FROM "__EFMigrationsHistory" """);
        return $"{tables} {steps}";
    }

    private static async Task Run(string connectionString, string text)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(text, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<T> Ask<T>(string connectionString, string text)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(text, connection);
        return (T) (await command.ExecuteScalarAsync())!;
    }

    public async ValueTask DisposeAsync()
    {
        await Run(Server!, $"DROP DATABASE IF EXISTS {Name} WITH (FORCE)");
    }
}
