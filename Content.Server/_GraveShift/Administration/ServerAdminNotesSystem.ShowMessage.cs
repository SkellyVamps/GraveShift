// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.Administration.Notes;

// Shows a message that was just written to somebody who is in the game, in the same window that comes up at joining.
public sealed partial class ServerAdminNotesSystem
{
    /// <summary>
    /// The messages that each connected player has been shown since they came. Somebody can be joining while a message for them is
    /// written, and then both ways find it.
    /// </summary>
    private readonly Dictionary<ICommonSession, HashSet<int>> _shown = new();

    /// <summary>
    /// Shows a message to its player at once, if they are in the game. Until they dismiss it for good, it also comes at each join.
    /// </summary>
    /// <param name="message">The number of the message.</param>
    /// <returns>False if they are not in the game. Then they see it when they join.</returns>
    public async Task<bool> ShowMessage(NetUserId player, int message)
    {
        if (!IsInGame(player, out _))
            return false;

        var stored = (await _notes.GetNewMessages(player)).Find(m => m.Id == message && !m.Dismissed);

        // They may have left in the meantime.
        if (stored == null || !IsInGame(player, out var session))
            return false;

        // The window for joining has it already if this is not the first time.
        if (NoteShown(session, message))
            _euis.OpenEui(new AdminMessageEui([stored], true), session);

        return true;
    }

    private bool IsInGame(NetUserId player, [NotNullWhen(true)] out ICommonSession? session)
    {
        return _playerManager.TryGetSessionById(player, out session) && session.Status == SessionStatus.InGame;
    }

    /// <returns>Whether it has to be shown: this player has not seen it since they came, and is still here.</returns>
    private bool NoteShown(ICommonSession session, int message)
    {
        return session.Status == SessionStatus.InGame && _shown.GetOrNew(session).Add(message);
    }

    private void ForgetShown(object? sender, SessionStatusEventArgs e)
    {
        if (e.NewStatus == SessionStatus.Disconnected)
            _shown.Remove(e.Session);
    }
}
