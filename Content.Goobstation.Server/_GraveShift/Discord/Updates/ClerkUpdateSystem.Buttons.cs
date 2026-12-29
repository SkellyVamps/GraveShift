// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Updates;

namespace Content.Goobstation.Server._GraveShift.Discord.Updates;

// The two buttons. The core has checked the right "Server" and the channel before each of them is called, and again at the second click.
public sealed partial class ClerkUpdateSystem
{
    private async Task AskInstall(ClerkCall call)
    {
        if (await ReadVersion(call) is not { } version)
            return;

        // This reads the release and the database again, whatever the card says.
        var question = await _updates.Ask(version);
        if (question.Refused != null || question.Report?.Release is not { } release || question.Sha256 is not { } sha256)
        {
            var refused = question.Refused ?? Loc.GetString("clerk-update-gone");
            _clerk.StaffLog.Refused(call, refused, Loc.GetString("clerk-update-log-install-short", ("version", version.ToString())));
            await call.Answer(Safe(refused));
            return;
        }

        var warning = question.Warning;
        var built = _updates.BuiltFromText(release.Info);
        var card = Loc.GetString("clerk-update-card",
            ("version", version.ToString()),
            ("running", Safe(_updates.GetOverview().Running?.ToString() ?? "?")),
            ("built", Safe(built, 500)));
        if (question.Report.Database is { } database)
            card += "\n" + Safe(_updates.DatabaseText(database), 500);
        if (warning != null)
            card += "\n\n" + Loc.GetString("clerk-update-careful", ("text", Safe(warning, 900)));

        var log = Loc.GetString("clerk-update-log-install", ("version", version.ToString()), ("built", built), ("warned", warning != null));
        await _clerk.Actions.Ask(call, new ClerkAction(card, log, click => Install(click, version, sha256, warning)) { Dangerous = warning != null });
    }

    /// <param name="warning">What the person has seen and confirmed.</param>
    private async Task<ClerkOutcome> Install(ClerkCall click, UpdateVersion version, string sha256, string? warning)
    {
        var actor = click.Actor!;
        var by = new UpdateApprover(ApproverKind.Discord, actor.Name, actor.Account, click.User);
        var answer = await _updates.Install(version, sha256, by, sure: warning != null, shown: warning);
        var text = answer.Text;

        // Something new speaks against it, which nobody has confirmed.
        if (!answer.Done && _updates.GetReport(version)?.Warning == text)
            text += " " + Loc.GetString("clerk-update-ask-again");
        return new ClerkOutcome(Safe(text), answer.Done, text);
    }

    private async Task Cancel(ClerkCall call)
    {
        if (await ReadVersion(call) is not { } version)
            return;

        // The admin log gets these lines even if the staff log does not work.
        var actor = call.Actor!;
        _clerk.StaffLog.Before(call, Loc.GetString("clerk-update-log-cancel", ("version", version.ToString())));
        var answer = await _updates.Cancel(version, new UpdateApprover(ApproverKind.Discord, actor.Name, actor.Account, call.User));
        _clerk.StaffLog.After(call, answer.Text);
        await call.Answer(Safe(answer.Text));
    }

    /// <summary>
    /// The number in a button comes back from Discord, so it is read like any other text.
    /// </summary>
    private async Task<UpdateVersion?> ReadVersion(ClerkCall call)
    {
        if (UpdateVersion.TryParse(call.Argument, out var version))
            return version;

        await call.Answer(Loc.GetString("clerk-unknown"));
        return null;
    }
}
