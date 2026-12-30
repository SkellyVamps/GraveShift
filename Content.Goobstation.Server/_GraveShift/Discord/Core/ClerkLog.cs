// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common._GraveShift.Discord;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Logs;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;

namespace Content.Goobstation.Server._GraveShift.Discord.Core;

/// <summary>
/// Writes down what staff do from Discord, in the staff log channel and in the admin log of the game. Main thread only.
/// </summary>
/// <remarks>
/// <para>The core logs each command of a route with <see cref="ClerkRoute.Need"/> or <see cref="ClerkRoute.StaffAction"/> by itself, refused
/// ones too, and what a menu does with <see cref="ClerkRoute.LikeCommand"/>. Handlers add what was asked and what came of it.</para>
/// <para>Never write codes, addresses, the text of a note, whether a note is secret, or the answer to a lookup into it. Names and reasons are
/// cleaned here, so hand them in as they are. Each entry is one line, whatever somebody typed. <see cref="ClerkText.Person"/> only shows a
/// person afterwards if their number is also handed in, so that nobody can type an entry that looks like a real one.</para>
/// <para>Name and account number of the staff member are written into the text, since the admin log cannot link them without a session.</para>
/// </remarks>
public sealed partial class ClerkLog(ClerkSystem clerk)
{
    private const int MaxAsked = 600;

    [Dependency] private IAdminLogManager _adminLog = default!;

    private readonly ClerkSystem _clerk = clerk;

    /// <summary>
    /// Whether there is a staff log channel and the bot can write in it. If not, staff actions are refused.
    /// </summary>
    public bool Works => _clerk.ChannelWorks(ClerkCVars.StaffLogChannel);

    /// <summary>
    /// Somebody used a command, or a button or form of a menu that does the same. The core writes only its name, because the
    /// options can hold what does not belong here.
    /// </summary>
    internal void Used(ClerkCall call) => Write(call, "clerk-log-used", string.Empty);

    /// <summary>
    /// Before something is done: who does it, and what it is.
    /// </summary>
    /// <param name="people">Discord numbers of the people whom the text shows with <see cref="ClerkText.Person"/>.</param>
    public void Before(ClerkCall call, string what, params ulong[] people)
    {
        Write(call, "clerk-log-before", what, people);
    }

    /// <summary>
    /// What came of it.
    /// </summary>
    public void After(ClerkCall call, string result)
    {
        Write(call, "clerk-log-after", result);
    }

    /// <summary>
    /// Something was refused.
    /// </summary>
    /// <param name="asked">What was asked for, as in <see cref="Before"/>. Null if that is not known.</param>
    public void Refused(ClerkCall call, string why, string? asked = null)
    {
        // The reason comes last and must not be cut off.
        Write(call, "clerk-log-refused", why, asked == null ? string.Empty : ClerkText.Cut(asked, MaxAsked));
    }

    /// <summary>
    /// A notice to staff that belongs to no command, such as a new link of a staff account or a channel that is missing.
    /// </summary>
    /// <inheritdoc cref="Before"/>
    public void Notice(string text, params ulong[] people)
    {
        Post(Clean(text, people), ClerkText.OneLine(text));
    }

    private void Write(ClerkCall call, string line, string what, params ulong[] people) => Write(call, line, what, string.Empty, people);

    private void Write(ClerkCall call, string line, string what, string asked, params ulong[] people)
    {
        // Once for Discord, where names must not become formatting, and once as it is for the game.
        Post(
            Loc.GetString(line,
                ("who", Who(call, ClerkText.Person(call.User), text => Clean(text))),
                ("command", Clean(call.Name)),
                ("known", asked != string.Empty),
                ("asked", Clean(asked)),
                ("what", Clean(what, people))),
            Loc.GetString(line,
                ("who", Who(call, $"Discord {call.User}", ClerkText.OneLine)),
                ("command", call.Name),
                ("known", asked != string.Empty),
                ("asked", ClerkText.OneLine(asked)),
                ("what", ClerkText.OneLine(what))));
    }

    private static string Who(ClerkCall call, string discord, Func<string, string> clean)
    {
        return call.Actor is { } actor
            ? Loc.GetString("clerk-log-staff", ("name", clean(actor.Name)), ("account", actor.Account.ToString()), ("discord", discord))
            : Loc.GetString("clerk-log-stranger", ("discord", discord));
    }

    private void Post(string onDiscord, string message)
    {
        _adminLog.Add(LogType.AdminCommands, LogImpact.Medium, $"Discord bot: {message}");

        // Failures are reported by the outbox, and the channel is checked again then.
        if (Works && _clerk.Number(ClerkCVars.StaffLogChannel) is { } channel)
            _clerk.Outbox.Send(channel, new ClerkPost(ClerkText.Cut(onDiscord)));
    }

    private static string Clean(string text, params ulong[] people)
    {
        var clean = ClerkText.ToDiscord(ClerkText.OneLine(text));
        foreach (var person in people)
        {
            var shown = ClerkText.Person(person);
            clean = clean.Replace(ClerkText.ToDiscord(shown), shown);
        }

        return clean;
    }
}
