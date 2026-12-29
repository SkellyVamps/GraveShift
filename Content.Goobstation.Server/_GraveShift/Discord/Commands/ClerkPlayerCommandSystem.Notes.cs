// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Shared.Database;

namespace Content.Goobstation.Server._GraveShift.Discord.Commands;

// "/note" and "/warn". Not everybody who reads the staff log may read notes, so it only gets the number.
public sealed partial class ClerkPlayerCommandSystem
{
    /// <summary>
    /// The staff log gets neither the text of the note nor whether it is secret.
    /// </summary>
    public async Task AskToNote(ClerkCall call)
    {
        if (await ReadText(call, TextOption, MaxTextLength) is not { } text
            || await _clerk.Actions.FindPlayer(call) is not { } player)
        {
            return;
        }

        var severity = ReadSeverity(call);
        var secret = call.YesNo(SecretOption) ?? true;
        await _clerk.Actions.Ask(call,
            new ClerkAction(
                Loc.GetString("clerk-note-card",
                    ("player", ClerkActions.About(player)),
                    ("severity", SeverityName(severity)),
                    ("secret", secret),
                    ("text", ClerkText.ToDiscord(text))),
                Loc.GetString("clerk-note-log", ("player", ClerkActions.LogName(player))),
                click => Write(click, player, "clerk-note-done", NoteType.Note, text, severity, secret))
            {
                Target = player.Account,
            });
    }

    /// <summary>
    /// A note of the kind <see cref="NoteType.Message"/>, which the game shows when the player joins, until they confirm it.
    /// </summary>
    public async Task AskToWarn(ClerkCall call)
    {
        if (await ReadText(call, TextOption, MaxTextLength) is not { } text
            || await _clerk.Actions.FindPlayer(call) is not { } player)
        {
            return;
        }

        await _clerk.Actions.Ask(call,
            new ClerkAction(
                Loc.GetString("clerk-warn-card", ("player", ClerkActions.About(player)), ("text", ClerkText.ToDiscord(text))),
                Loc.GetString("clerk-warn-log", ("player", ClerkActions.LogName(player))),
                click => Write(click, player, "clerk-warn-done", NoteType.Message, text, null, false))
            {
                Target = player.Account,
            });
    }

    private async Task<ClerkOutcome> Write(
        ClerkCall call,
        ClerkPlayer player,
        string done,
        NoteType type,
        string text,
        NoteSeverity? severity,
        bool secret)
    {
        var staff = call.Actor!;
        if (await _notes.AddAdminRemark(staff.Account, staff.Name, player.Account, type, text, severity, secret, null) is not { } number)
            return new ClerkOutcome(Loc.GetString("clerk-note-nobody"), false);

        return new ClerkOutcome(
            Loc.GetString(done, ("number", Number(number)), ("name", ClerkText.ToDiscord(player.Name)), ("here", IsHere(player.Account, out _))),
            Log: Loc.GetString("clerk-note-done-log", ("number", Number(number))));
    }
}
