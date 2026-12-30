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
                click => Write(click, player, NoteType.Note, text, severity, secret))
            {
                Target = player.Account,
            });
    }

    /// <summary>
    /// A note of the kind <see cref="NoteType.Message"/>. The game shows it at once if the player is there, and otherwise when they join,
    /// until they confirm it.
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
                click => Write(click, player, NoteType.Message, text, null, false))
            {
                Target = player.Account,
            });
    }

    private async Task<ClerkOutcome> Write(
        ClerkCall call,
        ClerkPlayer player,
        NoteType type,
        string text,
        NoteSeverity? severity,
        bool secret)
    {
        var staff = call.Actor!;
        if (await _notes.AddAdminRemark(staff.Account, staff.Name, player.Account, type, text, severity, secret, null) is not { } number)
            return new ClerkOutcome(Loc.GetString("clerk-note-nobody"), false);

        var name = ClerkText.ToDiscord(player.Name);
        return new ClerkOutcome(
            type == NoteType.Message
                ? Loc.GetString("clerk-warn-done", ("number", Number(number)), ("name", name), ("shown", await Show(player, number)))
                : Loc.GetString("clerk-note-done", ("number", Number(number)), ("name", name)),
            Log: Loc.GetString("clerk-note-done-log", ("number", Number(number))));
    }

    /// <returns>Whether the player has the message on the screen now.</returns>
    private async Task<bool> Show(ClerkPlayer player, int message)
    {
        try
        {
            return await _shownNotes.ShowMessage(player.Account, message);
        }
        catch (Exception e)
        {
            // It is written, so it comes at the next join. The staff member must not think that it failed.
            Log.Error($"Could not show message {message} to a player at once:\n{e}");
            return false;
        }
    }
}
