// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Content.Goobstation.Server._GraveShift.Discord.Core;

/// <summary>
/// Cleans text on its way between Discord and the game. All of it can be called from any thread.
/// </summary>
public static partial class ClerkText
{
    /// <summary>
    /// Discord's limit for the text of one message.
    /// </summary>
    public const int MaxLength = 2000;

    /// <summary>
    /// Makes text from Discord fit for the game: mentions and emoji become plain words, control characters and those that change the
    /// writing direction go, and line breaks become spaces. Whoever needs the lines must split the text before.
    /// </summary>
    /// <remarks>
    /// It does not escape markup. That happens once, at the last step of each way: admin help does it itself, admin chat only for the
    /// text and not for the name, and out-of-character chat not at all.
    /// </remarks>
    /// <param name="names">Names of the mentioned people, roles and channels, see <c>ClerkMessage.Names</c>.</param>
    /// <param name="maxLength">The game's own limit, "chat.max_message_length".</param>
    public static string ToGame(string text, IReadOnlyDictionary<ulong, string> names, int maxLength)
    {
        // All in one pass, so that a name can't bring in a mention of its own.
        var plain = Mention().Replace(text, match =>
        {
            if (match.Groups["emoji"].Success)
                return $":{match.Groups["emoji"].Value}:";

            var name = ReadNumber(match.Groups["id"].Value) is { } id && names.TryGetValue(id, out var known) ? known : "?";
            return (match.Value[1] == '#' ? "#" : "@") + name;
        });

        plain = Clean(plain, keepLines: false).Trim();
        if (plain.Length <= maxLength)
            return plain;

        var end = maxLength > 0 && char.IsHighSurrogate(plain[maxLength - 1]) ? maxLength - 1 : maxLength;
        return plain[..end];
    }

    /// <summary>
    /// Makes text from the game or from a player fit for a post: it shows exactly as it was written, without formatting, hidden links
    /// or mentions. Text of our own, from the locale files, must not go through it.
    /// </summary>
    /// <remarks>
    /// The result can be longer than the text. Cut or split it afterwards.
    /// </remarks>
    public static string ToDiscord(string text)
    {
        const string always = @"\*_~`|<>[]()@#:/";

        var clean = Clean(text, keepLines: true);
        var result = new StringBuilder(clean.Length + 16);
        var start = true; // Only spaces since the line began.
        var number = false; // Only spaces and digits since then.
        foreach (var c in clean)
        {
            // Lists, small print and numbered lists only exist at the start of a line. Slashes and colons would make an address a link.
            if (always.Contains(c) || start && c is ('-' or '+') || number && c == '.')
                result.Append('\\');
            result.Append(c);

            if (c == '\n')
            {
                start = true;
                number = false;
                continue;
            }

            number = char.IsAsciiDigit(c) && (start || number);
            start = start && c == ' ';
        }

        return result.ToString();
    }

    /// <summary>
    /// Puts typed text on one line, so that it can't look like several lines of the bot, and takes away control characters.
    /// </summary>
    public static string OneLine(string text) => Clean(text, keepLines: false).Trim();

    /// <summary>
    /// Takes away control characters and invisible signs, such as those that turn the writing direction around.
    /// </summary>
    private static string Clean(string text, bool keepLines)
    {
        var result = new StringBuilder(text.Length);
        foreach (var rune in text.ReplaceLineEndings("\n").EnumerateRunes())
        {
            if (rune.Value == '\n')
                result.Append(keepLines ? '\n' : ' ');
            else if (rune.Value == '\t')
                result.Append(' ');
            else if (Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.Format))
                result.Append(rune.ToString());
        }

        return result.ToString();
    }

    // <@1>, <@!1>, <@&1>, <#1>, <:name:1> and <a:name:1>
    [GeneratedRegex(@"<(?:@[!&]?|#)(?<id>[0-9]+)>|<a?:(?<emoji>\w+):[0-9]+>", RegexOptions.CultureInvariant)]
    private static partial Regex Mention();

    /// <summary>
    /// Shortens a text that <see cref="ToDiscord"/> has made, with an ellipsis at the end, and never in the middle of an escaped sign.
    /// </summary>
    public static string Cut(string text, int maxLength = MaxLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, 2);
        return text.Length <= maxLength ? text : text[..SafeEnd(text, maxLength - 1)].TrimEnd() + "…";
    }

    /// <summary>
    /// Splits a text that <see cref="ToDiscord"/> has made into pieces that fit, at line breaks or spaces where possible. Nothing is lost.
    /// </summary>
    /// <returns>Empty if there is nothing to see in the text, since Discord accepts no empty message.</returns>
    public static List<string> Split(string text, int maxLength = MaxLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxLength, 2);

        var pieces = new List<string>();
        while (text.Length > 0)
        {
            var end = text.Length;
            if (end > maxLength)
            {
                // Not too early, or a long word after a short line would make many tiny pieces.
                var half = maxLength / 2;
                end = text.LastIndexOf('\n', maxLength - 1, maxLength - half) + 1;
                if (end == 0)
                    end = text.LastIndexOf(' ', maxLength - 1, maxLength - half) + 1;
                if (end == 0)
                    end = SafeEnd(text, maxLength);
            }

            if (!string.IsNullOrWhiteSpace(text[..end]))
                pieces.Add(text[..end]);
            text = text[end..];
        }

        return pieces;
    }

    /// <summary>
    /// The place at or just before the given one where a text can be cut without splitting an escaped or a double sign.
    /// </summary>
    private static int SafeEnd(string text, int end)
    {
        var slashes = 0;
        while (slashes < end && text[end - slashes - 1] == '\\')
        {
            slashes++;
        }

        // An odd one belongs to the sign behind it.
        if (slashes % 2 == 1 || char.IsHighSurrogate(text[end - 1]))
            end--;
        return end;
    }

    /// <summary>
    /// Shows a date to everyone in their own time zone.
    /// </summary>
    /// <param name="style">'f' for date and time, 'D' for the date, 't' for the time, 'R' for "in 3 hours".</param>
    public static string Time(DateTimeOffset time, char style = 'f') => $"<t:{time.ToUnixTimeSeconds()}:{style}>";

    /// <summary>
    /// Shows a person on Discord with their name there. It pings nobody.
    /// </summary>
    public static string Person(ulong user) => $"<@{user}>";

    /// <summary>
    /// Shows a channel or thread as a link.
    /// </summary>
    public static string Channel(ulong channel) => $"<#{channel}>";

    /// <summary>
    /// Reads the number of a channel, role or person, for example from a setting. Null if it is empty or no such number.
    /// </summary>
    public static ulong? ReadNumber(string? text)
    {
        return ulong.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number != 0 ? number : null;
    }

    /// <summary>
    /// Reads several numbers with commas between them. What is no number is left out.
    /// </summary>
    public static HashSet<ulong> ReadNumbers(string text)
    {
        return text.Split(',').Select(ReadNumber).OfType<ulong>().ToHashSet();
    }
}
