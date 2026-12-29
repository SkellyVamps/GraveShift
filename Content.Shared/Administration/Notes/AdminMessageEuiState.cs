// SPDX-License-Identifier: MIT

using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared.Administration.Notes;

[Serializable, NetSerializable]
public sealed class AdminMessageEuiState(TimeSpan time, AdminMessageEuiState.Message[] messages, bool justWritten = false) : EuiStateBase // GraveShift: justWritten
{
    public TimeSpan Time { get; } = time;
    public Message[] Messages { get; } = messages;

    /// <summary>
    /// GraveShift: the message was written this moment, not while the player was away.
    /// </summary>
    public bool JustWritten { get; } = justWritten;

    [Serializable]
    public sealed class Message(string text, string adminName, DateTime addedOn)
    {
        public string Text = text;
        public string AdminName = adminName;
        public DateTime AddedOn = addedOn;
    }
}

public static class AdminMessageEuiMsg
{
    [Serializable, NetSerializable]
    public sealed class Dismiss(bool permanent) : EuiMessageBase
    {
        public bool Permanent { get; } = permanent;
    }
}
