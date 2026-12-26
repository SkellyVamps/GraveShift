// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using Content.Goobstation.Common._GraveShift.Roleplay;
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
        var today = (RoleplayDays) (1 << (int) local.DayOfWeek);

        shell.WriteLine(Loc.GetString("cmd-roleplaylevel-current", ("level", RoleplayLevelText.Name(_roleplay.Current.Level))));
        shell.WriteLine(Loc.GetString("cmd-roleplaylevel-next", ("level", RoleplayLevelText.Name(schedule.At(now).Level))));
        shell.WriteLine(Loc.GetString("cmd-roleplaylevel-setting",
            ("mode", schedule.Mode.ToString().ToLowerInvariant()),
            ("days", schedule.MediumDays == RoleplayDays.None
                ? Loc.GetString("cmd-roleplaylevel-no-days")
                : RoleplayLevelText.Days(schedule.MediumDays)),
            ("day", RoleplayLevelText.Days(today)),
            ("time", local.ToString("HH:mm", CultureInfo.InvariantCulture)),
            ("zone", schedule.Zone.Id)));
    }
}
