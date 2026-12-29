// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server._GraveShift.Discord;

namespace Content.Goobstation.Server._GraveShift.Discord.Core;

/// <summary>
/// What admin chat and out-of-character chat have in common on their way between the game and Discord. Main thread only.
/// </summary>
public static class ClerkChat
{
    private static readonly TimeSpan HintPause = TimeSpan.FromMinutes(10);

    /// <summary>
    /// A line of the game as it stands on Discord. A very long one becomes several, each with the name in front, so that nobody can make
    /// the second half of a line look like one of somebody else.
    /// </summary>
    /// <returns>Empty if there is nothing to see in the text.</returns>
    public static List<string> FromGame(string name, string text)
    {
        name = ClerkText.ToDiscord(ClerkText.OneLine(name));
        var start = Loc.GetString("clerk-chat-from-game", ("name", name), ("text", string.Empty)).Length;
        return ClerkText.Split(ClerkText.ToDiscord(ClerkText.OneLine(text)), ClerkText.MaxLength - start)
            .Select(piece => Loc.GetString("clerk-chat-from-game", ("name", name), ("text", piece)))
            .ToList();
    }

    /// <summary>
    /// Tells somebody in the channel why their line was not passed on, or not all of it. The same hint comes once in 10 minutes for each
    /// person.
    /// </summary>
    /// <param name="hint">The id of the text.</param>
    public static void Hint(ClerkSystem clerk, ClerkMessage message, string hint, params (string, object)[] args)
    {
        if (!clerk.Flood.FirstIn(HintPause, message.User, hint))
            return;

        var text = Loc.GetString("clerk-chat-hint", ("person", ClerkText.Person(message.User)), ("text", Loc.GetString(hint, args)));
        clerk.Outbox.Send(message.Channel, new ClerkPost(text), ClerkPatience.DropWhileOffline);
    }

    /// <summary>
    /// Tells somebody if a part of their message has not reached the game.
    /// </summary>
    /// <param name="passed">What <see cref="ClerkText.ToGame"/> has made of it. Empty if nothing was passed on.</param>
    public static void HintAtRest(ClerkSystem clerk, ClerkMessage message, string passed)
    {
        if (ClerkText.ToGame(message.Text, message.Names, int.MaxValue).Length > passed.Length)
            Hint(clerk, message, "clerk-chat-too-long", ("count", passed.Length));
        else if (message.HasAttachments)
            Hint(clerk, message, passed == string.Empty ? "clerk-chat-only-picture" : "clerk-chat-picture");
    }
}
