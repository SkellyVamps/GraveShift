// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Network;
using Robust.Shared.Utility;

namespace Content.Server.Administration.Systems;

// Messages to admins, in which player names can be clicked. Everybody else gets the text without links.
public sealed partial class BwoinkSystem
{
    /// <summary>
    /// How long a message waits for its links. After that it is sent without them, so that a very long message cannot
    /// hold up the others.
    /// </summary>
    private static readonly TimeSpan NameLinkTimeLimit = TimeSpan.FromSeconds(1);

    private readonly Queue<WaitingMessage> _waitingMessages = new();

    /// <summary>
    /// Sends a message to admins once the names in it have been looked up, which happens beside the game.
    /// </summary>
    /// <param name="message">The message without links.</param>
    /// <param name="start">What comes before the written text, as markup.</param>
    /// <param name="text">The text as it was written.</param>
    /// <param name="admins">Who gets it.</param>
    private void SendWithNameLinks(BwoinkTextMessage message, string start, string text, IList<INetChannel> admins)
    {
        if (admins.Count == 0)
            return;

        var waiting = new WaitingMessage(message, start, text, admins, _timing.RealTime + NameLinkTimeLimit);
        _waitingMessages.Enqueue(waiting);
        LookUpNames(waiting);
    }

    private async void LookUpNames(WaitingMessage waiting)
    {
        try
        {
            waiting.LinkedText = await GenerateNameLinks(waiting.Text);
        }
        catch (Exception e)
        {
            Log.Error($"Could not look up the names in an admin help message:\n{e}");
        }
        finally
        {
            waiting.Ready = true;
        }
    }

    /// <summary>
    /// Sends the messages whose links are ready, in the order in which they were written.
    /// </summary>
    private void SendWaitingMessages()
    {
        while (_waitingMessages.TryPeek(out var waiting) && (waiting.Ready || _timing.RealTime >= waiting.Deadline))
        {
            _waitingMessages.Dequeue();
            SendWaitingMessage(waiting);
        }
    }

    private void SendWaitingMessage(WaitingMessage waiting)
    {
        var plain = waiting.Message;
        var text = waiting.LinkedText ?? FormattedMessage.EscapeText(waiting.Text);
        var linked = new BwoinkTextMessage(plain.UserId,
            plain.TrueSender,
            waiting.Start + text,
            plain.SentAt,
            plain.PlaySound,
            plain.AdminOnly);

        var admins = GetTargetAdmins();
        foreach (var channel in waiting.Admins)
        {
            if (!channel.IsConnected)
                continue;

            if (admins.Contains(channel))
                RaiseNetworkEvent(linked, channel);
            else if (channel.UserId == plain.UserId && !plain.AdminOnly) // Stopped being an admin just now.
                RaiseNetworkEvent(plain, channel);
        }
    }

    private sealed record WaitingMessage(
        BwoinkTextMessage Message,
        string Start,
        string Text,
        IList<INetChannel> Admins,
        TimeSpan Deadline)
    {
        /// <summary>
        /// The text with links, or null while there is none.
        /// </summary>
        public string? LinkedText { get; set; }

        /// <summary>
        /// Whether the look-up has ended, with or without a result.
        /// </summary>
        public bool Ready { get; set; }
    }
}
