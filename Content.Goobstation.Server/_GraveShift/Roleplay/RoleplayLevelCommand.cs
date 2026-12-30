// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Administration;
using Content.Shared._GraveShift.Roleplay;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Goobstation.Server._GraveShift.Roleplay;

/// <summary>
/// Shows the roleplay level of this round and what the settings would give a new one.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class RoleplayLevelCommand : LocalizedEntityCommands
{
    [Dependency] private RoleplayLevelSystem _roleplay = default!;

    public override string Command => "roleplaylevel";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var schedule = _roleplay.ReadSettings();
        var now = _roleplay.Clock.GetUtcNow();
        var local = schedule.LocalTime(now);

        shell.WriteLine(Loc.GetString("cmd-roleplaylevel-current", ("level", RoleplayLevelText.Name(_roleplay.Current.Level))));
        shell.WriteLine(Loc.GetString("cmd-roleplaylevel-next", ("level", RoleplayLevelText.Name(schedule.At(now).Level))));
        shell.WriteLine(Loc.GetString("cmd-roleplaylevel-setting",
            ("mode", schedule.Mode.ToString().ToLowerInvariant()),
            ("start", RoleplayLevelText.Time(schedule.Start)),
            ("end", RoleplayLevelText.Time(schedule.End)),
            ("time", RoleplayLevelText.Time(RoleplaySchedule.WeekTime(local))),
            ("zone", schedule.Zone.Id)));
    }
}
