// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._GraveShift.Database;
using Content.Server.Administration;
using Content.Server.Database;
using Content.Shared._GraveShift.Humanoid;
using Content.Shared.Administration;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.Looks;

/// <summary>
/// Converts the looks of every saved character to official's form without saving anything, and lists what would be different.
/// Also writes the list into the server's log. For the time before stage 8 of the body system goes live.
/// </summary>
[AdminCommand(AdminFlags.Host)]
public sealed partial class CheckSavedLooksCommand : LocalizedCommands
{
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MarkingManager _markings = default!;
    [Dependency] private IComponentFactory _components = default!;
    [Dependency] private ILogManager _log = default!;

    /// <summary>
    /// How many characters are read and compared at once. The game goes on in between.
    /// </summary>
    private const int Batch = 50;

    public override string Command => "checksavedlooks";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 0)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            shell.WriteLine(Help);
            return;
        }

        var log = _log.GetSawmill("looks");
        try
        {
            var converter = new LooksConverter(_prototypes, _markings, _components);
            var last = 0;
            var all = 0;
            var different = 0;
            var converted = 0;
            while (await _db.GetCharactersAsync(last, Batch) is { Count: > 0 } characters)
            {
                foreach (var character in characters)
                {
                    last = character.Id;
                    all++;
                    // Saved in the new form already. Its old columns come from there.
                    if (character.OrganMarkings != null)
                    {
                        converted++;
                        continue;
                    }

                    var lines = Check(character, converter);
                    if (lines.Count == 0)
                        continue;

                    different++;
                    Write(Loc.GetString("cmd-checksavedlooks-character",
                        ("character", character.CharacterName),
                        ("slot", character.Slot),
                        ("species", character.Species),
                        ("player", character.Preference.UserId)));
                    foreach (var line in lines)
                    {
                        Write("  " + line);
                    }
                }
            }

            Write(Loc.GetString("cmd-checksavedlooks-done", ("all", all), ("different", different), ("converted", converted)));
        }
        catch (Exception e)
        {
            log.Error($"{Command} failed: {e}");
            shell.WriteError(Loc.GetString("cmd-checksavedlooks-failed"));
        }

        void Write(string line)
        {
            shell.WriteLine(line);
            log.Info(line);
        }
    }

    private List<string> Check(Profile character, LooksConverter converter)
    {
        var lines = new List<string>();
        try
        {
            var (faults, differences) = SavedLooks.Check(character, converter);
            foreach (var fault in faults)
            {
                lines.Add(Loc.GetString("cmd-checksavedlooks-fault", ("kind", fault.Kind.ToString()), ("text", fault.Text)));
            }

            foreach (var difference in differences)
            {
                lines.Add(Loc.GetString("cmd-checksavedlooks-difference",
                    ("kind", difference.Kind.ToString()),
                    ("layer", difference.Layer?.ToString() ?? "-"),
                    ("before", Text(difference.Before)),
                    ("after", Text(difference.After))));
            }
        }
        catch (Exception e)
        {
            // One broken character must not hide the others.
            lines.Add(Loc.GetString("cmd-checksavedlooks-error", ("error", e.Message)));
        }

        return lines;

        string Text(string text) => text == string.Empty ? Loc.GetString("cmd-checksavedlooks-nothing") : text;
    }
}
