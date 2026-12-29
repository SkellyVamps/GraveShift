// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading;

namespace Content.Server._GraveShift.Database;

/// <summary>
/// What <see cref="DatabaseGate"/> needs from the running program. Tests have one of their own.
/// </summary>
public interface IDatabaseGateHost
{
    /// <summary>
    /// Ends the game. Doesn't return on a real server.
    /// </summary>
    void End(int code);

    /// <summary>
    /// Calls this when somebody presses Stop, until the result is disposed.
    /// </summary>
    IDisposable OnStop(Action stop);
}

public sealed class DatabaseGateHost : IDatabaseGateHost
{
    /// <summary>
    /// The main thread is still starting the game or waits for the database, so the normal way to shut down can't be used yet.
    /// Nothing needs to be saved at that point.
    /// </summary>
    public void End(int code)
    {
        // The console is written by a timer. Without this the last lines would be lost.
        Thread.Sleep(TimeSpan.FromMilliseconds(500));
        Environment.Exit(code);
    }

    /// <summary>
    /// The engine also hears Stop, but acts on it only when the main thread runs, which is after the database is ready.
    /// </summary>
    public IDisposable OnStop(Action stop)
    {
        return new StopHandler(stop);
    }

    private sealed class StopHandler : IDisposable
    {
        private readonly Action _stop;

        public StopHandler(Action stop)
        {
            _stop = stop;
            System.Console.CancelKeyPress += Handle;
        }

        // The engine's own handler already keeps the program from being killed.
        private void Handle(object? sender, ConsoleCancelEventArgs args)
        {
            _stop();
        }

        public void Dispose()
        {
            System.Console.CancelKeyPress -= Handle;
        }
    }
}
