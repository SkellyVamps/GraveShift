// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Content.IntegrationTests.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.Body.Looks;

/// <summary>
/// The recorded text files with the looks of every species, and how a test compares itself with them.
/// </summary>
/// <remarks>
/// To record them anew after an agreed change of looks, set the environment variable GRAVESHIFT_REWRITE_LOOKS to 1 and
/// run the tests in this folder. They write the files in Records and end as inconclusive. Read the difference in git
/// before committing it, and run the tests again without the variable. The markings shown for a species stay the ones
/// named in its file; delete that file first to have them chosen anew. The choice leaves out what is listed in
/// Records/Markings/_NotSeen.txt, so renew that one before.
///
/// How to read them: "colour" values are the ones the client draws with, "over" names the layer below, "empty" is a
/// place that shows nothing now (for example for clothes, or of a lost limb), and "bends" marks a displacement picture
/// that shapes another layer. In a comparison "-" is a layer that is gone or hidden, "+" a new one and "~" one that is
/// drawn differently.
/// </remarks>
public static class LooksRecord
{
    public const string RewriteVariable = "GRAVESHIFT_REWRITE_LOOKS";

    private const int MostLinesShown = 40;

    public static bool Rewriting => Environment.GetEnvironmentVariable(RewriteVariable) == "1";

    /// <summary>
    /// The files are read from the source folder, like the game's own resources.
    /// </summary>
    private static readonly string Folder = Path.GetFullPath(Path.Combine(GameDataScrounger.GetContentPathOnDisk("/"),
        "..", "Content.IntegrationTests", "Tests", "_GraveShift", "Body", "Looks", "Records"));

    public static string[]? Read(string name)
    {
        var path = Path.Combine(Folder, name);
        return File.Exists(path) ? File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd('\n').Split('\n') : null;
    }

    public static IEnumerable<string> Names(string folder)
    {
        var path = Path.Combine(Folder, folder);
        return Directory.Exists(path)
            ? Directory.EnumerateFiles(path, "*.txt").Select(file => Path.GetFileNameWithoutExtension(file)!)
            : [];
    }

    /// <summary>
    /// Compares the lines with the recorded file, or writes the file when asked to.
    /// </summary>
    public static void Check(string name, IReadOnlyList<string> lines)
    {
        if (Rewriting)
        {
            var path = Path.Combine(Folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, string.Join('\n', lines) + "\n");
            return;
        }

        var recorded = Read(name);
        if (recorded == null)
        {
            Assert.Fail($"{name} was never recorded. {nameof(LooksRecord)} says how.");
            return;
        }

        // A new place that shows nothing changes no looks. A place that is gone does, because clothes may need it.
        var known = recorded.ToHashSet();
        lines = lines.Where(l => !l.EndsWith(LooksTest.Empty, StringComparison.Ordinal)
                                 || l.StartsWith("~ ", StringComparison.Ordinal)
                                 || l.StartsWith("- ", StringComparison.Ordinal)
                                 || known.Contains(l)).ToList();
        // It is fine when a severed limb gets the picture that it had on the body.
        if (recorded.Length == lines.Count)
        {
            lines = lines.Select((line, i) => recorded[i].EndsWith(LooksTest.OtherPicture, StringComparison.Ordinal)
                                              && line.StartsWith(LooksTest.Limb, StringComparison.Ordinal)
                                              && !line.EndsWith(LooksTest.OtherPicture, StringComparison.Ordinal)
                ? recorded[i]
                : line).ToList();
        }

        if (recorded.SequenceEqual(lines))
            return;

        var message = new StringBuilder($"{name} differs from what was recorded (- recorded, + now):\n");
        var shown = 0;
        var heading = string.Empty;
        foreach (var (mark, line) in Compare(recorded, lines))
        {
            if (line.StartsWith("==", StringComparison.Ordinal) && mark != '+')
                heading = line;
            if (mark == ' ')
                continue;
            if (heading != string.Empty)
                message.Append(heading).Append('\n');
            heading = string.Empty;
            message.Append(mark).Append(' ').Append(line).Append('\n');
            if (++shown < MostLinesShown)
                continue;
            message.Append("and more\n");
            break;
        }

        Assert.Fail(message.ToString());
    }

    /// <summary>
    /// To be called last by every test that records something.
    /// </summary>
    public static void FinishRewriting()
    {
        if (Rewriting)
            Assert.Inconclusive($"The looks were recorded anew. Unset {RewriteVariable} to compare with them.");
    }

    /// <summary>
    /// Goes through two lists in step: ' ' for a line in both, '-' for one only in the first and '+' for one only in
    /// the second.
    /// </summary>
    public static IEnumerable<(char Mark, string Line)> Compare(IReadOnlyList<string> old, IReadOnlyList<string> now)
    {
        // Equal ends are cut off first, because the table grows with both lengths.
        var start = 0;
        while (start < old.Count && start < now.Count && old[start] == now[start])
            start++;
        var end = 0;
        while (end < old.Count - start && end < now.Count - start && old[old.Count - 1 - end] == now[now.Count - 1 - end])
            end++;

        var rows = old.Count - start - end;
        var columns = now.Count - start - end;
        var common = new int[rows + 1, columns + 1];
        for (var i = rows - 1; i >= 0; i--)
        {
            for (var j = columns - 1; j >= 0; j--)
            {
                common[i, j] = old[start + i] == now[start + j]
                    ? common[i + 1, j + 1] + 1
                    : Math.Max(common[i + 1, j], common[i, j + 1]);
            }
        }

        for (var i = 0; i < start; i++)
            yield return (' ', old[i]);

        var (row, column) = (0, 0);
        while (row < rows || column < columns)
        {
            if (row < rows && column < columns && old[start + row] == now[start + column])
            {
                yield return (' ', old[start + row++]);
                column++;
            }
            else if (row < rows && (column == columns || common[row + 1, column] >= common[row, column + 1]))
                yield return ('-', old[start + row++]);
            else
                yield return ('+', now[start + column++]);
        }

        for (var i = old.Count - end; i < old.Count; i++)
            yield return (' ', old[i]);
    }

    /// <summary>
    /// Writes only what differs between two looks: "-" for a layer that is gone, "+" for a new one with the layer under
    /// it, "~" for a layer that is drawn differently now. A layer that moved is both gone and new.
    /// </summary>
    public static IEnumerable<string> Differences(IReadOnlyList<string> old, IReadOnlyList<string> now)
    {
        var (oldNames, nowNames) = (old.Select(Name).ToList(), now.Select(Name).ToList());
        var (row, column) = (0, 0);
        var any = false;
        foreach (var (mark, _) in Compare(oldNames, nowNames))
        {
            string? text = null;
            if (mark == '-')
                text = $"- {old[row]}";
            else if (mark == '+')
                text = $"+ {now[column]} [over {(column == 0 ? "nothing" : nowNames[column - 1])}]";
            else if (old[row] != now[column])
                text = $"~ {now[column]}";

            row += mark == '+' ? 0 : 1;
            column += mark == '-' ? 0 : 1;
            if (text == null)
                continue;
            any = true;
            yield return text;
        }

        if (!any)
            yield return "no difference";
    }

    private static string Name(string line)
    {
        // Layers without a name can only be told apart by what they show.
        var name = line.Split(": ")[0];
        return name == LooksTest.NoName ? line : name;
    }
}
