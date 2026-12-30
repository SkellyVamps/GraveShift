// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Discord;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.Discord.Core;

/// <summary>
/// What came of <see cref="ClerkSystem.SetStaffActions"/>.
/// </summary>
/// <param name="Changed">False if it was like that already.</param>
/// <param name="FileFailed">
/// The file that keeps the stop could not be written, so a restart ends the stop, or it could not be deleted, so the stop goes on.
/// </param>
public readonly record struct ClerkSwitchResult(bool Changed, bool FileFailed);

// The stop switch. A stop is kept in a file, so that a restart does not end it, not even one after the database or the config was changed.
// The start script for updates makes the same file when it had to go back to an older version.
public sealed partial class ClerkSystem
{
    /// <summary>
    /// As long as this file is in the data folder of the server, staff can do nothing from Discord. What is in it does not matter.
    /// </summary>
    public static readonly ResPath StopFile = new("/clerk-stopped");

    [Dependency] private IResourceManager _resources = default!;

    private IWritableDirProvider? _dataFolder;

    /// <summary>
    /// Stopped by a command or by the file. The setting can also forbid staff actions, but not allow them against this.
    /// </summary>
    private bool _stopped;

    /// <summary>
    /// The stop only lasts until the next restart, because its file could not be written.
    /// </summary>
    private bool _stopNotKept;

    /// <summary>
    /// What staff have to hear about a stop from before the start, or null if they know it.
    /// </summary>
    private string? _stopNews;

    /// <summary>
    /// The data folder of the server. Tests put another one in its place.
    /// </summary>
    public IWritableDirProvider DataFolder
    {
        get => _dataFolder ?? _resources.UserData;
        set => _dataFolder = value;
    }

    /// <summary>
    /// Whether staff can act on the game from Discord now, and look players up.
    /// </summary>
    public bool StaffActionsAllowed => !_stopped && _cfg.GetCVar(ClerkCVars.StaffActions);

    /// <summary>
    /// Stops all staff actions from Discord, or lets them go on, and tells staff about it. A stop lasts until it is taken back here,
    /// also over a restart.
    /// </summary>
    /// <param name="who">Name of whoever did it.</param>
    public ClerkSwitchResult SetStaffActions(bool allowed, string who)
    {
        var changed = StaffActionsAllowed != allowed;
        if (allowed && !DeleteStopFile())
            return new ClerkSwitchResult(false, true);

        // The stop counts at once, whatever becomes of the file.
        _stopped = !allowed;
        _stopNews = null;
        _cfg.SetCVar(ClerkCVars.StaffActions, allowed);
        _stopNotKept = !allowed && !WriteStopFile();

        if (changed)
            TellStaff(Loc.GetString(allowed ? "clerk-start-notice" : "clerk-stop-notice", ("name", who)));
        if (_stopNotKept)
            TellStaff(Loc.GetString("clerk-stop-not-kept", ("file", StopFile.Filename)));

        return new ClerkSwitchResult(changed, _stopNotKept);

        void TellStaff(string text)
        {
            StaffLog.Notice(text);
            _chat.SendAdminAnnouncement(text);
        }
    }

    /// <summary>
    /// Looks for a stop from before the start. Called when the server starts.
    /// </summary>
    public void ReadStopFile()
    {
        try
        {
            // Not Exists: that also says no when the file is there but can't be read.
            using var file = DataFolder.OpenRead(StopFile);
            _stopNews = "clerk-stop-remembered";
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return;
        }
        catch (Exception e)
        {
            Log.Error($"The file \"{StopFile.Filename}\" in the data folder can't be read, so staff actions from Discord stay stopped: {e}");
            _stopNews = "clerk-stop-unreadable";
        }

        _stopped = true;
    }

    private bool WriteStopFile()
    {
        try
        {
            DataFolder.WriteAllText(StopFile, "Staff actions from Discord are stopped. The command \"clerkstart\" in the game allows them again.\n");
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"The file \"{StopFile.Filename}\" can't be written into the data folder. A restart will end the stop of staff actions from Discord: {e}");
            return false;
        }
    }

    private bool DeleteStopFile()
    {
        try
        {
            DataFolder.Delete(StopFile);
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"The file \"{StopFile.Filename}\" in the data folder can't be deleted, so staff actions from Discord stay stopped: {e}");
            return false;
        }
    }

    /// <summary>
    /// Nobody was there when the server started, so staff hear about the old stop as soon as their log works.
    /// </summary>
    private Task TellOldStop()
    {
        if (_stopNews is { } news && StaffLog.Works)
        {
            _stopNews = null;
            StaffLog.Notice(Loc.GetString(news, ("file", StopFile.Filename)));
        }

        return Task.CompletedTask;
    }

    private Task StopFromDiscord(ClerkCall call)
    {
        // A Discord administrator does not need to be linked.
        var result = SetStaffActions(false, call.Actor?.Name ?? $"Discord {call.User}");
        var text = Loc.GetString(result.Changed ? "clerk-stop-done" : "clerk-stop-already");
        if (result.FileFailed)
            text += "\n" + Loc.GetString("clerk-stop-not-kept", ("file", StopFile.Filename));
        return call.Answer(text);
    }
}
