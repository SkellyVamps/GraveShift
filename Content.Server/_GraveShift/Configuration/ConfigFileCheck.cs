// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Content.Server._GraveShift.Database;
using Nett;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;

namespace Content.Server._GraveShift.Configuration;

/// <summary>
/// Keeps the server off if its config file has a mistake. The engine only logs one and goes on without the file, so the server would run
/// with another name, another database and none of its rules.
/// </summary>
public static partial class ConfigFileCheck
{
    /// <summary>
    /// The word for the start script, see <see cref="UpdateMarks.WriteRefusal"/>.
    /// </summary>
    public const string WrongConfig = "wrong-config";

    private const string FileName = "server_config.toml";
    private const string FileArgument = "--config-file";

    [GeneratedRegex("""^\s*(?<name>[A-Za-z0-9_\-.]+|"[^"]*"|'[^']*')\s*=""")]
    private static partial Regex Setting();

    [GeneratedRegex(@"^\s*\[\s*(?<name>[^\[\]]+?)\s*\]\s*(#.*)?$")]
    private static partial Regex Section();

    [GeneratedRegex(@"\bline\s+(?<line>[0-9]+)", RegexOptions.IgnoreCase)]
    private static partial Regex LineNumber();

    /// <summary>
    /// Ends the program if the file has a mistake. Must be called when all settings are registered and before the database is opened.
    /// </summary>
    public static void Run(IConfigurationManager cfg, IResourceManager res, ILogManager log, IDatabaseGateHost? host = null)
    {
        // A server for tests has no folder of its own and does not read a config file.
        if (res.UserData.RootDir == null)
            return;

        var path = FilePath(Environment.GetCommandLineArgs());
        if (!File.Exists(path))
            return;

        List<string> mistakes;
        try
        {
            mistakes = Find(File.ReadAllText(path), cfg);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            mistakes = [$"The file can't be read: {e.Message}"];
        }

        if (mistakes.Count == 0)
            return;

        var text = new StringBuilder("THE SERVER DOES NOT START, because there is a mistake in its config file ").Append(path).Append(':');
        foreach (var mistake in mistakes)
        {
            text.Append("\n  - ").Append(mistake);
        }

        text.Append("\nCorrect it and start the server again. The database was not opened.");
        var sawmill = log.GetSawmill("cfg");
        sawmill.Fatal(text.ToString());

        try
        {
            UpdateMarks.FromEnvironment()?.WriteRefusal(WrongConfig);
        }
        catch (Exception e)
        {
            sawmill.Error($"The start script can't be told why the server does not start: {e}");
        }

        (host ?? new DatabaseGateHost()).End(1);
    }

    /// <summary>
    /// The file that the engine reads: the one from the command line, or the one beside the program.
    /// </summary>
    public static string FilePath(string[] arguments)
    {
        var index = Array.LastIndexOf(arguments, FileArgument);
        return index >= 0 && index + 1 < arguments.Length && arguments[index + 1] != string.Empty
            ? arguments[index + 1]
            : Path.Combine(AppContext.BaseDirectory, FileName);
    }

    /// <summary>
    /// What is wrong with a config file, in words for its owner. Never contains a value, because it could be a password.
    /// </summary>
    public static List<string> Find(string text, IConfigurationManager cfg)
    {
        TomlTable table;
        try
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
            table = Toml.ReadStream(stream);
        }
        catch (Exception e)
        {
            var mistakes = FindDoubles(text);
            if (mistakes.Count == 0)
            {
                var line = LineNumber().Match(e.Message);
                mistakes.Add(line.Success
                    ? $"Line {line.Groups["line"].Value} can't be read. Look for a missing quote or a missing = there and in the line above."
                    : "The file can't be read. Look for a missing quote or a missing =. The error of the engine further up says more.");
            }

            return mistakes;
        }

        var wrong = new List<string>();
        CheckTypes(table, "", cfg, wrong);
        return wrong;
    }

    /// <summary>
    /// Sections and settings that are there twice, with their lines.
    /// </summary>
    private static List<string> FindDoubles(string text)
    {
        var lines = new Dictionary<(string Section, string? Setting), List<int>>();
        var section = "";
        var inText = false;
        var number = 0;
        foreach (var line in text.Split('\n').Select(l => l.TrimEnd('\r')))
        {
            number++;
            // Texts between """ or ''' may go over several lines, and what stands in them is no setting.
            var ends = (line.Split("\"\"\"").Length - 1) + (line.Split("'''").Length - 1);
            var startedInText = inText;
            if (ends % 2 == 1)
                inText = !inText;
            if (startedInText)
                continue;

            string? setting = null;
            if (Section().Match(line) is { Success: true } header)
                section = header.Groups["name"].Value;
            else if (Setting().Match(line) is { Success: true } match)
                setting = match.Groups["name"].Value.Trim('"', '\'');
            else
                continue;

            if (!lines.TryGetValue((section, setting), out var found))
                lines[(section, setting)] = found = [];
            found.Add(number);
        }

        var doubles = lines.Where(l => l.Value.Count > 1).ToList();
        return doubles
            .Select(l =>
            {
                var where = string.Join(" and ", l.Value);
                return l.Key.Setting is { } name
                    ? $"The setting {name} is there {l.Value.Count} times under [{l.Key.Section}], in the lines {where}. Keep one of them."
                    : $"The section [{l.Key.Section}] is there {l.Value.Count} times, in the lines {where}. Put all its settings under one of them.";
            })
            .ToList();
    }

    /// <summary>
    /// The engine leaves out a setting whose value has the wrong kind, and everything after a value of a kind that it doesn't know.
    /// </summary>
    private static void CheckTypes(TomlTable table, string path, IConfigurationManager cfg, List<string> wrong)
    {
        foreach (var (key, item) in table)
        {
            var name = path + key;
            if (item is TomlTable inner)
            {
                CheckTypes(inner, $"{name}.", cfg, wrong);
                continue;
            }

            object value;
            switch (item.TomlType)
            {
                case TomlObjectType.Bool:
                    value = item.Get<bool>();
                    break;
                case TomlObjectType.Float:
                    value = item.Get<float>();
                    break;
                case TomlObjectType.Int:
                    value = item.Get<long>();
                    break;
                case TomlObjectType.String:
                    value = item.Get<string>();
                    break;
                default:
                    wrong.Add($"The setting {name} has a value of a kind that the server doesn't know. Only text, numbers, true and false work.");
                    continue;
            }

            // Those that nobody knows are only a warning of the engine, for example settings that an update has removed.
            if (!cfg.IsCVarRegistered(name))
                continue;

            var type = cfg.GetCVarType(name);
            try
            {
                if (type.IsEnum)
                    Enum.Parse(type, value.ToString() ?? "");
                else
                    Convert.ChangeType(value, type, CultureInfo.CurrentCulture);
            }
            catch (Exception)
            {
                wrong.Add($"The setting {name} needs {Kind(type)}.");
            }
        }
    }

    private static string Kind(Type type)
    {
        if (type == typeof(bool))
            return "true or false, without quotes";
        if (type.IsEnum)
            return $"one of these: {string.Join(", ", Enum.GetNames(type))}";
        if (type == typeof(string))
            return "text in quotes";
        return type == typeof(float) || type == typeof(double) ? "a number, without quotes" : "a whole number that is not too large, without quotes";
    }
}
