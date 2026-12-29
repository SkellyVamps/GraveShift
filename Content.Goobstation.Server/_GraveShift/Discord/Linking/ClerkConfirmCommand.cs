// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Goobstation.Server._GraveShift.Discord.Linking;

/// <summary>
/// The owner of a staff account agrees that the linked Discord account may use its rights, or takes that back. Everybody can use it, because it must
/// also work for staff who have stepped down.
/// </summary>
[AnyCommand]
public sealed partial class ClerkConfirmCommand : LocalizedEntityCommands
{
    [Dependency] private ClerkSystem _clerk = default!;
    [Dependency] private ClerkLinkSystem _links = default!;

    public override string Command => "clerkconfirm";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (shell.Player is not { } player)
        {
            shell.WriteError(Loc.GetString("shell-cannot-run-command-from-server"));
            return;
        }

        switch (args)
        {
            case []:
                _clerk.Hand(async () => shell.WriteLine(await _links.ConfirmRights(player)));
                break;
            case ["off"]:
                _clerk.Hand(async () => shell.WriteLine(await _links.WithdrawRights(player)));
                break;
            default:
                shell.WriteError(Help);
                break;
        }
    }
}
