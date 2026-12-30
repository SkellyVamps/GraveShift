// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Shared._GraveShift.Roleplay;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Shared.Console;

namespace Content.Goobstation.Server._GraveShift.Roleplay;

/// <summary>
/// Sets the roleplay level for the next rounds. "/server roleplay" on Discord does the same.
/// </summary>
[AdminCommand(AdminFlags.Server)]
public sealed partial class SetRoleplayLevelCommand : LocalizedEntityCommands
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private RoleplayLevelSystem _roleplay = default!;

    public override string Command => "setroleplaylevel";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            shell.WriteLine(Help);
            return;
        }

        if (!RoleplaySchedule.TryParseMode(args[0], out var mode))
        {
            shell.WriteError(Loc.GetString("cmd-setroleplaylevel-bad", ("mode", args[0])));
            return;
        }

        var next = _roleplay.SetMode(mode);
        if (shell.Player is { } player)
            _adminLog.Add(LogType.AdminCommands, LogImpact.Medium, $"{player:actor} set the roleplay level of the next rounds to {mode}");
        else
            _adminLog.Add(LogType.AdminCommands, LogImpact.Medium, $"The server console set the roleplay level of the next rounds to {mode}");

        shell.WriteLine(Loc.GetString("cmd-setroleplaylevel-done",
            ("mode", mode.ToString().ToLowerInvariant()),
            ("level", RoleplayLevelText.Name(next)),
            ("current", RoleplayLevelText.Name(_roleplay.Current.Level))));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(
                Enum.GetNames<RoleplayLevelMode>().Select(name => name.ToLowerInvariant()),
                Loc.GetString("cmd-setroleplaylevel-hint"))
            : CompletionResult.Empty;
    }
}
