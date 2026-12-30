// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using Content.Server._GraveShift.Database;
using Content.Shared.GameTicking;

namespace Content.Goobstation.Server._GraveShift.Updates;

// The trial of a version that was just installed, Docs/Designs/auto-update-technical.md, 5.1. It goes on whenever the server was started by the
// start script, whatever the main switch says. The first mark, "not-started", belongs to the ServerUpdateManager.
public sealed partial class ServerUpdateSystem
{
    /// <summary>
    /// A version has to run this long. After it, staff can also install another one over a version on trial.
    /// </summary>
    private static readonly TimeSpan TrialTime = TimeSpan.FromMinutes(10);

    /// <summary>
    /// One round has to run this long. An empty lobby at night proves nothing.
    /// </summary>
    private static readonly TimeSpan TrialRound = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The most that counts between two beats. If the server hung in between, that time does not speak for the version.
    /// </summary>
    private static readonly TimeSpan LongestBeat = TimeSpan.FromMinutes(1);

    private bool _onTrial;
    private string? _where;
    private bool _trialFileFailed;
    private long _lastBeat;
    private TimeSpan _roundTime;
    private bool _roundWorked;

    private void StartTrial()
    {
        _onTrial = _state?.OnTrial == true;
        _where = null;
        _trialFileFailed = false;
        _lastBeat = Clock.GetTimestamp();
        _roundTime = TimeSpan.Zero;
        _roundWorked = false;
        NoteWhere(_ticker.RunLevel);
    }

    private void BeatTrial()
    {
        if (!_onTrial || _manager.Marks is not { } marks)
            return;

        var now = Clock.GetTimestamp();
        var passed = Clock.GetElapsedTime(_lastBeat, now);
        _lastBeat = now;
        // On an empty server the round stands still.
        if (_ticker.RunLevel == GameRunLevel.InRound && !_timing.Paused)
            _roundTime += passed < LongestBeat ? passed : LongestBeat;
        _roundWorked |= _roundTime >= TrialRound;
        NoteWhere(_ticker.RunLevel);

        if (!_roundWorked || Clock.GetElapsedTime(_startedAt, now) < TrialTime || !TryMark(marks.SetProven))
            return;

        _onTrial = false;
        _state = Host!.ReadState();
        if (UpdateVersion.Read(marks.Current) is not { } version)
            return;

        Tell(Loc.GetString("server-update-notice-proven", ("version", version.ToString())));
        RaiseChanged(version);
    }

    private void OnTrialRound(GameRunLevel level)
    {
        if (level == GameRunLevel.InRound)
        {
            _roundTime = TimeSpan.Zero;
            _lastBeat = Clock.GetTimestamp();
        }

        NoteWhere(level);
    }

    /// <summary>
    /// For the message if the version crashes. If it can't be written, the next beat tries again.
    /// </summary>
    private void NoteWhere(GameRunLevel level)
    {
        var where = level == GameRunLevel.PreRoundLobby ? UpdateMarks.InLobby : UpdateMarks.InRound;
        if (_onTrial && where != _where && _manager.Marks is { } marks && TryMark(() => marks.SetWhere(where)))
            _where = where;
    }

    private bool TryMark(Action change)
    {
        try
        {
            change();
            _trialFileFailed = false;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!_trialFileFailed)
                Log.Warning($"A mark for the trial of this version could not be changed. Trying again. {e.GetType().Name}");
            _trialFileFailed = true;
            return false;
        }
    }
}
