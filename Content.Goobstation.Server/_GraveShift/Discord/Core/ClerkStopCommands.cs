// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Goobstation.Server._GraveShift.Discord.Core;

/// <summary>
/// Stops everything that staff do in the game from Discord, for example after somebody's Discord account was stolen.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class ClerkStopCommand : LocalizedEntityCommands
{
    [Dependency] private ClerkSystem _clerk = default!;

    public override string Command => "clerkstop";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var done = _clerk.SetStaffActions(false, shell.Player?.Name ?? Loc.GetString("clerk-console"));
        shell.WriteLine(Loc.GetString(done ? "cmd-clerkstop-done" : "cmd-clerkstop-already"));
    }
}

/// <summary>
/// Takes back <see cref="ClerkStopCommand"/>. It only exists in the game, so that a stolen Discord account can't do it.
/// </summary>
[AdminCommand(AdminFlags.Host)]
public sealed partial class ClerkStartCommand : LocalizedEntityCommands
{
    [Dependency] private ClerkSystem _clerk = default!;

    public override string Command => "clerkstart";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var done = _clerk.SetStaffActions(true, shell.Player?.Name ?? Loc.GetString("clerk-console"));
        shell.WriteLine(Loc.GetString(done ? "cmd-clerkstart-done" : "cmd-clerkstart-already"));
    }
}
