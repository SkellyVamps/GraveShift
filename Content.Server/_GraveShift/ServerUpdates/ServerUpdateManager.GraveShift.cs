// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using Content.Server._GraveShift.Database;

// The namespace of the official part, not of this folder.
namespace Content.Server.ServerUpdates;

/// <summary>
/// What our own updates need beside the official watchdog: the restart is wanted by us and can be taken back, and the start script
/// (Tools/_GraveShift/pelican/start.sh) hears that the server is up and that it ends on purpose. See Docs/Designs/auto-update-technical.md, 3.10.
/// </summary>
/// <remarks>
/// Without the start script nothing here does anything, and the watchdog works as it always did. Main thread only.
/// </remarks>
public sealed partial class ServerUpdateManager
{
    private static readonly TimeSpan MarkRetry = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The watchdog has asked for a restart too. That is never taken back.
    /// </summary>
    private bool _watchdogUpdate;

    private string? _release;
    private TimeSpan _releaseDelay;

    /// <summary>
    /// When to try once more to tell the script that the server is up. Null: it knows.
    /// </summary>
    private TimeSpan? _nextStartedMark = TimeSpan.Zero;

    /// <summary>
    /// Null if the server was not started by the start script. Tests put others in their place.
    /// </summary>
    public UpdateMarks? Marks { get; set; } = UpdateMarks.FromEnvironment();

    /// <summary>
    /// Whether the main loop runs: the database is ready and the first lobby is made.
    /// </summary>
    public bool Started { get; private set; }

    /// <summary>
    /// The server is ending now. It is too late to take anything back.
    /// </summary>
    public bool Leaving { get; private set; }

    /// <summary>
    /// The approved version for which the server restarts after the round or when it is empty. Null if there is none.
    /// </summary>
    public string? Release => _release;

    /// <summary>
    /// Once, at the first <see cref="Update"/>. Handlers must not throw.
    /// </summary>
    public event Action? FirstUpdate;

    /// <summary>
    /// The server should have restarted for the update, but the mark for the start script could not be written. The server goes on, and
    /// <see cref="Release"/> is already taken back. The order for the script is still there.
    /// </summary>
    public event Action<string>? LeavingFailed;

    /// <summary>
    /// The delay for an empty server if our update is the only reason to restart.
    /// </summary>
    private TimeSpan? ReleaseDelay => _release != null && !_watchdogUpdate && !ShouldShutdownDueToUptime() ? _releaseDelay : null;

    /// <summary>
    /// From now on the server restarts after the round, or when it has been empty for a while. Call it when the order for the start script
    /// is completely written. Calling it again changes nothing, and another version takes the place of the first one.
    /// </summary>
    /// <param name="version">Such as "graveshift-41".</param>
    /// <param name="emptyDelay">How long the server has to be empty.</param>
    /// <returns>
    /// False if it is not possible: before the first <see cref="Update"/>, because starting the server also counts as the end of a round,
    /// while the server ends, without the start script, or if this version is already running.
    /// </returns>
    public bool SetUpdate(string version, TimeSpan emptyDelay)
    {
        if (!Started || Leaving || Marks?.Current is not { } running || running == version)
            return false;

        _release = version;
        _releaseDelay = emptyDelay;
        _updateOnRoundEnd = true;
        ServerEmptyUpdateRestartCheck("approved update");
        return true;
    }

    /// <summary>
    /// Takes <see cref="SetUpdate"/> back. What the watchdog or the uptime wants stays.
    /// </summary>
    /// <returns>False if the server is already ending.</returns>
    public bool ClearUpdate()
    {
        if (Leaving)
            return false;

        if (_release == null)
            return true;

        _release = null;
        _updateOnRoundEnd = _watchdogUpdate;
        _restartTime = null;
        ServerEmptyUpdateRestartCheck("update taken back");
        return true;
    }

    private void ReportUpdate()
    {
        if (_nextStartedMark is { } next && next <= _gameTiming.RealTime)
            ReportStarted();

        if (Started)
            return;

        Started = true;
        FirstUpdate?.Invoke();
    }

    /// <summary>
    /// As long as the script does not know it, it thinks that the version hangs, and ends it after 30 minutes.
    /// </summary>
    private void ReportStarted()
    {
        try
        {
            Marks?.SetStarted();
            _nextStartedMark = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _sawmill.Error($"The start script could not be told that the server is up. Trying again. {e.Message}");
            _nextStartedMark = _gameTiming.RealTime + MarkRetry;
        }
    }

    /// <summary>
    /// The first step of every restart.
    /// </summary>
    /// <returns>False if the server has to go on, because the start script would not know that this is on purpose.</returns>
    private bool MarkLeaving()
    {
        if (Leaving)
            return true;

        try
        {
            Marks?.WriteLeaving(_release);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _sawmill.Error($"The start script could not be told that the server ends on purpose. {e.Message}");

            // Without an update the script only passes the end on to the panel. But a version on trial would lose a try.
            if (_release is not { } release)
            {
                Leaving = Marks is not { OnTrial: true };
                if (!Leaving)
                    _restartTime = null;
                return Leaving;
            }

            ClearUpdate();
            LeavingFailed?.Invoke(release);
            return false;
        }

        Leaving = true;
        return true;
    }
}
