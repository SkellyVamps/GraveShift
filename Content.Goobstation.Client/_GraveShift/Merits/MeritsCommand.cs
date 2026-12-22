// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Goobstation.Client._GraveShift.Merits;

/// <summary>
/// Opens the player's service record. Works in the lobby, as a ghost and in game. The lobby's Service Record
/// button runs this command.
/// </summary>
[AnyCommand]
public sealed partial class MeritsCommand : LocalizedCommands
{
    [Dependency] private IEntitySystemManager _systems = default!;

    public const string Name = "merits";

    public override string Command => Name;

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        // Entity systems only run while connected to a server; the command also exists on the main menu.
        if (!_systems.TryGetEntitySystem<MeritClientSystem>(out var merits))
        {
            shell.WriteLine(Loc.GetString("cmd-merits-not-connected"));
            return;
        }

        merits.ToggleWindow();
    }
}
