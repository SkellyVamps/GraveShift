// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Server.Player;
using Robust.Shared.Console;

namespace Content.Goobstation.Server._GraveShift.VoiceChat;

/// <summary>
/// Gives a player their real voice in voice chat for the rest of the round, or takes that back.
/// </summary>
[AdminCommand(AdminFlags.Moderator)]
public sealed partial class CharacterVoiceResetCommand : LocalizedEntityCommands
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private CharacterVoiceSystem _characterVoice = default!;

    public override string Command => "charactervoicereset";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            return;
        }

        if (!_player.TryGetSessionByUsername(args[0], out var session))
        {
            shell.WriteError(Loc.GetString("shell-target-player-does-not-exist"));
            return;
        }

        var reset = _characterVoice.ToggleReset(session.UserId);
        _adminLog.Add(LogType.AdminCommands, LogImpact.Medium,
            $"{shell.Player?.Name ?? "The server":admin} {(reset ? "took away" : "gave back")} the character voice of {session.Name:player}");
        shell.WriteLine(Loc.GetString(reset ? "cmd-charactervoicereset-reset" : "cmd-charactervoicereset-restored", ("player", session.Name)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(CompletionHelper.SessionNames(players: _player), Loc.GetString("cmd-charactervoicereset-hint"))
            : CompletionResult.Empty;
    }
}
