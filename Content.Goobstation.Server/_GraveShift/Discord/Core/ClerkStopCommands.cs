// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Goobstation.Server._GraveShift.Discord.Core;

/// <summary>
/// Stops everything that staff do in the game from Discord, for example after somebody's Discord account was stolen. It lasts until
/// <see cref="ClerkStartCommand"/>, also over a restart.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class ClerkStopCommand : LocalizedEntityCommands
{
    [Dependency] private ClerkSystem _clerk = default!;

    public override string Command => "clerkstop";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var result = _clerk.SetStaffActions(false, shell.Player?.Name ?? Loc.GetString("clerk-console"));
        shell.WriteLine(Loc.GetString(result.Changed ? "cmd-clerkstop-done" : "cmd-clerkstop-already"));
        if (result.FileFailed)
            shell.WriteError(Loc.GetString("clerk-stop-not-kept", ("file", ClerkSystem.StopFile.Filename)));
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
        var result = _clerk.SetStaffActions(true, shell.Player?.Name ?? Loc.GetString("clerk-console"));
        if (result.FileFailed)
            shell.WriteError(Loc.GetString("cmd-clerkstart-stuck", ("file", ClerkSystem.StopFile.Filename)));
        else
            shell.WriteLine(Loc.GetString(result.Changed ? "cmd-clerkstart-done" : "cmd-clerkstart-already"));
    }
}
