// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.IO;
using System.Linq;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// Files with recorded behaviour, in the folder "Recorded" next to the tests. Like the game's Resources they are read from the
/// source tree, two folders above the test program.
/// </summary>
public static class RecordedData
{
    /// <summary>
    /// Set this environment variable to 1 to write new files from today's behaviour instead of comparing with them. Only the
    /// files that a test can make by itself are written: characters from old databases and old export files never are.
    /// </summary>
    public const string RewriteVariable = "GRAVESHIFT_REWRITE_RECORDED_DATA";

    public static bool Rewrite => Environment.GetEnvironmentVariable(RewriteVariable) == "1";

    private static string PathOf(string name)
    {
        var program = Path.GetDirectoryName(typeof(RecordedData).Assembly.Location)!;
        return Path.GetFullPath(Path.Combine(program, "..", "..", "Content.IntegrationTests", "Tests", "_GraveShift", "Body", "Recorded", name));
    }

    /// <summary>
    /// The text of a file, always with "\n" at the ends of the lines.
    /// </summary>
    public static string Read(string name)
    {
        var path = PathOf(name);
        Assert.That(File.Exists(path), $"{path} is missing.");
        return File.ReadAllText(path).ReplaceLineEndings("\n");
    }

    /// <summary>
    /// The repository keeps no spaces at the ends of lines, so an empty value has to compare and be written without its space.
    /// </summary>
    public static string TrimLineEnds(string text)
    {
        return string.Join('\n', text.Split('\n').Select(line => line.TrimEnd(' ')));
    }

    public static void Write(string name, string text)
    {
        File.WriteAllText(PathOf(name), TrimLineEnds(text));
    }
}
