// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT

using Robust.Shared.Console;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// Opens the Headset channels panel, the same one that the worn headset and the PDA program show.
/// </summary>
public sealed partial class VoiceChannelsCommand : LocalizedCommands
{
    [Dependency] private IEntitySystemManager _systems = default!;

    public override string Command => "voicechannels";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        // Entity systems only run while connected to a server; the command also exists on the main menu.
        if (!_systems.TryGetEntitySystem<VoiceChannelsMenuSystem>(out var menu))
        {
            shell.WriteLine(Loc.GetString("cmd-voicechannels-not-connected"));
            return;
        }

        menu.OpenWindow();
    }
}
