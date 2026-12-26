// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Shared._GraveShift.NanoChat;

/// <summary>
/// A voice recording keeps one text beside the speaker's name: the radio channel. A recording made during a call
/// keeps the name of the other person in the same text, so that the file format stays as it is.
/// </summary>
public static class NanoChatCallLog
{
    private const char Separator = '\n';

    public static string Join(string channel, string? partner)
    {
        return partner == null ? channel : channel + Separator + partner;
    }

    public static (string Channel, string? Partner) Split(string text)
    {
        var index = text.IndexOf(Separator);
        return index < 0 ? (text, null) : (text[..index], text[(index + 1)..]);
    }
}
