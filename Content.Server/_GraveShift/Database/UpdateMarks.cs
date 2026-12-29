// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Content.Server._GraveShift.Database;

/// <summary>
/// The files through which the game and the start script (Tools/_GraveShift/pelican/start.sh) talk to each other, as far as the
/// checks of the database, the trial of a new version and the end of the game need them. Values are read by the same rules as in the
/// script, so that both always agree. Orders and everything else belong to the UpdateHost in Content.Goobstation.Server.
/// </summary>
public sealed partial class UpdateMarks
{
    public const string HomeVariable = "GRAVESHIFT_HOME";
    public const string ScriptVariable = "GRAVESHIFT_START_SCRIPT";

    // VERSION, COPY_FILE and SHA in the script.
    [GeneratedRegex(@"\Agraveshift-[0-9]{1,9}\z")]
    private static partial Regex Version();

    [GeneratedRegex(@"\Adata/database-copies/[0-9]{8}-[0-9]{6}_before_graveshift-[0-9]{1,9}\.sql\.gz\z")]
    private static partial Regex CopyFile();

    [GeneratedRegex(@"\A[0-9a-f]{64}\z")]
    private static partial Regex Checksum();

    /// <summary>
    /// The words that the script knows for <see cref="SetWhere"/>.
    /// </summary>
    public const string InLobby = "lobby";
    public const string InRound = "round";

    /// <summary>
    /// The folder of the server, with start.sh in it.
    /// </summary>
    public string Home { get; }

    private readonly string _currentFile;
    private readonly string _folder;
    private readonly string _trial;

    /// <param name="home">The folder with start.sh in it.</param>
    public UpdateMarks(string home)
    {
        Home = home;
        _currentFile = Path.Combine(home, "versions", "current.txt");
        _folder = Path.Combine(home, "update");
        _trial = Path.Combine(_folder, "trial");
    }

    /// <summary>
    /// Null if the server was not started by the start script.
    /// </summary>
    public static UpdateMarks? FromEnvironment()
    {
        var home = Environment.GetEnvironmentVariable(HomeVariable);
        var script = Environment.GetEnvironmentVariable(ScriptVariable);
        return string.IsNullOrEmpty(home) || string.IsNullOrEmpty(script) ? null : new UpdateMarks(home);
    }

    /// <summary>
    /// Whether the version in use was just installed and has not proved itself yet. The function on_trial of the script.
    /// </summary>
    public bool OnTrial => File.Exists(Path.Combine(_trial, "not-proven"))
        && TrialVersion is { } version
        && version == Current;

    /// <summary>
    /// The name of the version in use, such as "graveshift-41". Null if the file is missing or damaged.
    /// </summary>
    public string? Current => CurrentVersion();

    /// <summary>
    /// The version that was installed last, also after it has proved itself or was taken back.
    /// </summary>
    public string? TrialVersion => Info("VERSION", Version());

    /// <summary>
    /// The version to which going back would lead.
    /// </summary>
    public string? Previous => Info("PREVIOUS", Version());

    /// <summary>
    /// Whether the database was copied before the update. Anything that doesn't look like a copy counts as none.
    /// </summary>
    public bool HasCopy => Info("COPY", CopyFile()) != null;

    /// <summary>
    /// The checksum of the database for which the update was approved, see <see cref="DatabaseGate.Identity"/>.
    /// </summary>
    public string? Database => Info("DATABASE", Checksum());

    /// <summary>
    /// Leaves the reason why the game doesn't start, for the script.
    /// </summary>
    public void WriteRefusal(string reason)
    {
        Put(Path.Combine(OnTrial ? _trial : _folder, "refused"), $"{reason}\n");
    }

    /// <summary>
    /// Tells the script that the game ends on purpose. Without this it takes the end for a crash, and during a trial for a failure.
    /// After it the game has 3 minutes to end, then the script ends it by force. If it can't be written, nothing is left behind.
    /// </summary>
    /// <param name="update">The approved version, or null if the server only restarts.</param>
    public void WriteLeaving(string? update)
    {
        Put(Path.Combine(_folder, "leaving"), update == null ? "uptime\n" : $"update {update}\n");
    }

    /// <summary>
    /// The server is up: this try of a version on trial has worked so far. The script made the mark, so a full disk can't hide this.
    /// </summary>
    public void SetStarted()
    {
        if (OnTrial)
            File.Delete(Path.Combine(_trial, "not-started"));
    }

    /// <summary>
    /// Ends the trial: the version has proved itself.
    /// </summary>
    public void SetProven()
    {
        if (OnTrial)
            File.Delete(Path.Combine(_trial, "not-proven"));
    }

    /// <summary>
    /// Notes how far a version on trial has come, <see cref="InLobby"/> or <see cref="InRound"/>, for the message if it crashes.
    /// </summary>
    public void SetWhere(string where)
    {
        if (OnTrial)
            Put(Path.Combine(_trial, "where"), $"{where}\n");
    }

    /// <summary>
    /// Writes a file for the script: afterwards it is there completely or not at all, also after a power cut.
    /// </summary>
    /// <param name="secret">Only the user of the server can read it.</param>
    public static void Put(string file, string text, bool secret = false)
    {
        var other = $"{file}.tmp";
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (secret && !OperatingSystem.IsWindows())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

        try
        {
            // It can be left over from a crash, and would keep its old rights.
            File.Delete(other);
            using (var stream = new FileStream(other, options))
            {
                stream.Write(new UTF8Encoding(false).GetBytes(text));
                stream.Flush(true);
            }

            File.Move(other, file, true);
        }
        catch
        {
            TryDelete(other);
            throw;
        }
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The first error is the one that counts.
        }
    }

    /// <summary>
    /// As long as this mark is there, the script gives a version on trial 2 hours to start instead of 30 minutes, counted from the start
    /// of the game. The script itself deletes it before each start.
    /// </summary>
    public void SetMigrating(bool migrating)
    {
        var file = Path.Combine(_trial, "migrating");
        if (migrating)
            File.WriteAllBytes(file, []);
        else
            File.Delete(file);
    }

    private string? CurrentVersion()
    {
        // The file may have been edited by hand, also with an editor that puts invisible bytes in front.
        var text = string.Concat(Read(_currentFile).Where(c => c != '\uFEFF' && !char.IsWhiteSpace(c)));
        return Version().IsMatch(text) ? text : null;
    }

    /// <summary>
    /// The value of the last line KEY=... in trial/info, but only if it looks as it must. The function "value" of the script.
    /// </summary>
    private string? Info(string key, Regex pattern)
    {
        var line = Read(Path.Combine(_trial, "info")).Split('\n').LastOrDefault(l => l.StartsWith($"{key}=", StringComparison.Ordinal));
        var text = line?[(key.Length + 1)..];
        return text != null && pattern.IsMatch(text) ? text : null;
    }

    private static string Read(string file)
    {
        try
        {
            return File.ReadAllText(file).Replace("\0", string.Empty).Replace("\r", string.Empty);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }
}
