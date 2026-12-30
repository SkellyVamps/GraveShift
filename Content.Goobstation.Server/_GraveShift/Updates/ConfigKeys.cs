// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Text.RegularExpressions;

namespace Content.Goobstation.Server._GraveShift.Updates;

/// <summary>
/// Compares two config files by the names of their settings. Values are never looked at, since there are passwords among them.
/// </summary>
public static partial class ConfigKeys
{
    // A name, or several with dots in between. Each can have quotes.
    private const string Name = """["']?[A-Za-z0-9_-]+["']?(?:[ \t]*\.[ \t]*["']?[A-Za-z0-9_-]+["']?)*""";

    [GeneratedRegex($@"\A\[[ \t]*({Name})[ \t]*\][ \t]*(?:#.*)?\z")]
    private static partial Regex Section();

    [GeneratedRegex($@"\A({Name})[ \t]*=[ \t]*(.*)\z")]
    private static partial Regex Setting();

    /// <summary>
    /// The settings that the example config of a new version has and the owner's does not, such as "graveshift.update.watch", in the order
    /// of the example. A setting that stands behind a # in the owner's config counts as there: they know it.
    /// </summary>
    /// <param name="example">Text of server_config.toml in the release.</param>
    /// <param name="own">Text of the owner's server_config.toml.</param>
    public static IReadOnlyList<string> Missing(string example, string own)
    {
        var known = Read(own, true).ToHashSet();
        return Read(example, false).Distinct().Where(name => !known.Contains(name)).ToList();
    }

    private static IEnumerable<string> Read(string text, bool comments)
    {
        // The section of the settings, and the one that a comment has begun.
        var section = "";
        var hidden = "";
        string? end = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim().TrimStart('\uFEFF');

            // Inside of a text with several lines nothing is a setting.
            if (end != null)
            {
                if (line.Contains(end))
                    end = null;
                continue;
            }

            if (line.StartsWith('#'))
            {
                if (!comments)
                    continue;

                line = line.TrimStart('#', ' ', '\t');
                if (Section().Match(line) is { Success: true } begun)
                {
                    hidden = Clean(begun);
                }
                else if (Setting().Match(line) is { Success: true } known)
                {
                    yield return Join(section, Clean(known));
                    yield return Join(hidden, Clean(known));
                }
            }
            else if (Section().Match(line) is { Success: true } begun)
            {
                section = hidden = Clean(begun);
            }
            else if (Setting().Match(line) is { Success: true } setting)
            {
                yield return Join(section, Clean(setting));

                var value = setting.Groups[2].Value;
                var quotes = value.Length < 3 ? "" : value[..3];
                if (quotes is "\"\"\"" or "'''" && !value[3..].Contains(quotes))
                    end = quotes;
            }
        }
    }

    private static string Clean(Match match) => string.Concat(match.Groups[1].Value.Where(c => c is not ('"' or '\'' or ' ' or '\t')));

    private static string Join(string section, string name) => section == "" ? name : $"{section}.{name}";
}
