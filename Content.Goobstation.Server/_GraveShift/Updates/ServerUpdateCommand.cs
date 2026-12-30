// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;

namespace Content.Goobstation.Server._GraveShift.Updates;

/// <summary>
/// Everything about updates of the server without Discord, also in the console of the panel: the state, "check", "install graveshift-41",
/// "install graveshift-41 again" (instead of the second, red confirmation), "cancel" and "webhook".
/// </summary>
[AdminCommand(AdminFlags.Server)]
public sealed partial class ServerUpdateCommand : LocalizedEntityCommands
{
    private const string Again = "again";

    [Dependency] private ServerUpdateSystem _updates = default!;

    public override string Command => "serverupdate";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var by = WhoIs(shell);
        switch (args)
        {
            case []:
                ShowState(shell);
                break;
            case ["check"]:
                _ = Say(shell, _updates.CheckNow());
                break;
            case ["install" or "cancel" or "webhook", ..] when by == null:
                shell.WriteError(Loc.GetString("cmd-serverupdate-sudo"));
                break;
            case ["install", var name]:
                Install(shell, name, by!, false);
                break;
            case ["install", var name, Again]:
                Install(shell, name, by!, true);
                break;
            case ["cancel"]:
                _ = Say(shell, _updates.Cancel(null, by!));
                break;
            case ["webhook"]:
                _ = Say(shell, _updates.TestWebhook(by!));
                break;
            default:
                shell.WriteError(Loc.GetString("cmd-serverupdate-wrong"));
                shell.WriteLine(Help);
                break;
        }
    }

    /// <summary>
    /// Null if it is not known who types. "sudo" of an admin has no player either, but a shell of its own around that of the console. The
    /// right of an approver is asked again and again, so an admin must never count as the console.
    /// </summary>
    private UpdateApprover? WhoIs(IConsoleShell shell)
    {
        if (shell.Player is { } player)
            return new UpdateApprover(ApproverKind.Game, player.Name, player.UserId);

        // The console gets a new shell for each line, so it can't be compared with IConsoleHost.LocalShell.
        return shell is ConsoleShell ? new UpdateApprover(ApproverKind.Console, Loc.GetString("clerk-console")) : null;
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args switch
        {
            [_] => CompletionResult.FromOptions(new[] { "check", "install", "cancel", "webhook" }),
            ["install", _] => CompletionResult.FromHintOptions(
                _updates.GetOverview().Releases.Where(r => r.CanInstall).Select(r => new CompletionOption(r.Version.ToString())),
                Loc.GetString("cmd-serverupdate-hint-version")),
            _ => CompletionResult.Empty,
        };
    }

    private void Install(IConsoleShell shell, string name, UpdateApprover by, bool sure)
    {
        if (UpdateVersion.TryParse(name, out var version))
            _ = Say(shell, Install(version, by, sure));
        else
            shell.WriteError(Loc.GetString("cmd-serverupdate-wrong-version"));
    }

    /// <summary>
    /// Typing the whole name of the version stands for the click on "Confirm".
    /// </summary>
    private async Task<UpdateAnswer> Install(UpdateVersion version, UpdateApprover by, bool sure)
    {
        var question = await _updates.Ask(version);
        if (question.Refused is { } refused)
            return new UpdateAnswer(false, refused);
        if (question.Warning is { } warning && !sure)
            return new UpdateAnswer(false, $"{warning} {Loc.GetString("cmd-serverupdate-again", ("version", version.ToString()))}");

        var answer = await _updates.Install(version, question.Sha256!, by, sure);
        return answer.Done && question.Report?.Release is { } release
            ? answer with { Text = $"{answer.Text} {_updates.BuiltFromText(release.Info)}" }
            : answer;
    }

    // The methods of the system answer in any case and never throw.
    private static async Task Say(IConsoleShell shell, Task<UpdateAnswer> work)
    {
        var answer = await work;
        if (answer.Done)
            shell.WriteLine(answer.Text);
        else
            shell.WriteError(answer.Text);
    }

    private void ShowState(IConsoleShell shell)
    {
        var state = _updates.GetOverview();
        if (state.Off == UpdateOff.Starting)
        {
            shell.WriteLine(_updates.OffText(UpdateOff.Starting));
            return;
        }

        shell.WriteLine(state.Running is { } running
            ? Loc.GetString(state.OnTrial ? "cmd-serverupdate-running-trial" : "cmd-serverupdate-running", ("version", running.ToString()))
            : Loc.GetString("cmd-serverupdate-running-unknown"));
        shell.WriteLine(state.DiskLimitMb switch
        {
            < 0 => Loc.GetString("cmd-serverupdate-limit-unknown"),
            0 => Loc.GetString("cmd-serverupdate-limit-none"),
            _ => Loc.GetString("cmd-serverupdate-limit", ("limit", state.DiskLimitMb.ToString())),
        });
        if (state.Space is { } space)
            shell.WriteLine(Loc.GetString("cmd-serverupdate-space", ("used", space.UsedMb.ToString()), ("free", space.FreeMb.ToString())));

        if (state.Off is { } off)
        {
            shell.WriteLine(_updates.OffText(off));
            return;
        }

        shell.WriteLine(_updates.WebhookText(state.Webhook));
        shell.WriteLine(state.LastCheck is { } check
            ? Loc.GetString("cmd-serverupdate-checked", ("time", check.UtcDateTime.ToString("yyyy-MM-dd HH:mm")))
            : Loc.GetString("cmd-serverupdate-checked-never"));
        if (state.LastError is { } error)
            shell.WriteLine(_updates.ErrorText(error));

        if (state.Releases.Count == 0)
            shell.WriteLine(Loc.GetString("server-update-check-none"));
        foreach (var release in state.Releases)
        {
            shell.WriteLine(Loc.GetString("cmd-serverupdate-release", ("version", release.Version.ToString()), ("text", release.Text)));
            if (release.Release is { } signed)
                shell.WriteLine($"    {_updates.BuiltFromText(signed.Info)}");
            if (release.Database is { } change)
                shell.WriteLine($"    {_updates.DatabaseText(change)}");
            if (release.NewSettings.Count > 0)
                shell.WriteLine($"    {Loc.GetString("cmd-serverupdate-settings", ("settings", string.Join(", ", release.NewSettings)))}");
        }
    }
}
