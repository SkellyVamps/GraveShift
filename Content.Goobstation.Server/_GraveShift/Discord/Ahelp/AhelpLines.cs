// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Server._GraveShift.Discord.Core;

namespace Content.Goobstation.Server._GraveShift.Discord.Ahelp;

/// <summary>
/// A part of a message that staff wrote on Discord.
/// </summary>
/// <param name="AdminOnly">Whether only staff may see it.</param>
/// <param name="Text">Without the mark. Mentions still look as Discord sends them.</param>
public readonly record struct AhelpPart(bool AdminOnly, string Text);

/// <summary>
/// Finds the notes for staff in a message, which start with <see cref="Mark"/>. Nothing here touches the game, so it can be tested alone.
/// </summary>
public static class AhelpLines
{
    public const string Mark = "//";

    /// <summary>
    /// Splits a message at its line breaks. Neighbouring lines of the same kind stay together, and the order stays.
    /// </summary>
    /// <param name="text">As it was written. It must not be cleaned before, or the lines are gone.</param>
    /// <returns>
    /// Null if the mark stands at the start or end of a word inside a line, or alone on a line. Then nothing of the message may be passed
    /// on, since the writer probably wanted to hide the rest. Empty if there is no text.
    /// </returns>
    public static List<AhelpPart>? Split(string text)
    {
        var parts = new List<AhelpPart>();
        foreach (var raw in text.ReplaceLineEndings("\n").Split('\n'))
        {
            // Invisible signs could hide a mark from us that shows up later, when the text is cleaned.
            var line = ClerkText.OneLine(raw);
            if (line == string.Empty)
                continue;

            var start = 0;
            while (start < line.Length && (line[start] == '>' || char.IsWhiteSpace(line[start])))
            {
                start++;
            }

            var adminOnly = line.AsSpan(start).StartsWith(Mark);
            if (adminOnly)
            {
                line = line[(start + Mark.Length)..].Trim();
                if (line == string.Empty)
                    return null;
            }
            else if (HasMarkInside(line))
            {
                return null;
            }

            if (parts.Count > 0 && parts[^1].AdminOnly == adminOnly)
                parts[^1] = new AhelpPart(adminOnly, $"{parts[^1].Text}\n{line}");
            else
                parts.Add(new AhelpPart(adminOnly, line));
        }

        return parts;
    }

    /// <summary>
    /// Whether two slashes stand anywhere but in the middle of a word or address, as in "https://" and "a//b".
    /// </summary>
    private static bool HasMarkInside(string line)
    {
        for (var i = line.IndexOf(Mark, StringComparison.Ordinal); i >= 0; i = line.IndexOf(Mark, i + 1, StringComparison.Ordinal))
        {
            var after = i + Mark.Length;
            if (i == 0
                || !(char.IsLetterOrDigit(line[i - 1]) || line[i - 1] is ':' or '/')
                || after == line.Length
                || char.IsWhiteSpace(line[after]))
            {
                return true;
            }
        }

        return false;
    }
}
