// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Content.Server._GraveShift.Database;

/// <summary>
/// The files through which the game and the start script (Tools/_GraveShift/pelican/start.sh) talk to each other, as far as the
/// checks of the database need them. Values are read by the same rules as in the script, so that both always agree.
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

    private readonly string _currentFile;
    private readonly string _folder;
    private readonly string _trial;

    /// <param name="home">The folder with start.sh in it.</param>
    public UpdateMarks(string home)
    {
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
        && Info("VERSION", Version()) is { } version
        && version == CurrentVersion();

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
        var folder = OnTrial ? _trial : _folder;
        var file = Path.Combine(folder, "refused");
        // Under another name first, so that the script never sees half a file.
        using (var stream = new FileStream($"{file}.tmp", FileMode.Create, FileAccess.Write))
        {
            stream.Write(Encoding.ASCII.GetBytes($"{reason}\n"));
            stream.Flush(true);
        }

        File.Move($"{file}.tmp", file, true);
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
