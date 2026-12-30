// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Server._GraveShift.Discord;
using Content.Server.Database;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Goobstation.Server._GraveShift.Discord.Core;

/// <summary>
/// A game account that has been on the server. It leaves out addresses and hardware numbers on purpose.
/// </summary>
/// <param name="LastSeen">When they came in last.</param>
public sealed record ClerkPlayer(NetUserId Account, string Name, DateTimeOffset FirstSeen, DateTimeOffset LastSeen);

/// <summary>
/// Finds the game accounts that staff name in a command. Main thread only.
/// </summary>
public sealed partial class ClerkPlayers
{
    private const int MaxNames = 500;
    private const int MaxChoices = 25;

    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IPlayerManager _players = default!;

    /// <summary>
    /// Who has been here since the server started, the latest last.
    /// </summary>
    private readonly List<(NetUserId Account, string Name)> _seen = new();

    internal void Initialize() => _players.PlayerStatusChanged += OnStatus;

    internal void Shutdown() => _players.PlayerStatusChanged -= OnStatus;

    private void OnStatus(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus != SessionStatus.Connected)
            return;

        _seen.RemoveAll(s => s.Account == args.Session.UserId);
        _seen.Add((args.Session.UserId, args.Session.Name));
        if (_seen.Count > MaxNames)
            _seen.RemoveAt(0);
    }

    /// <summary>
    /// Finds an account by its exact name or its number. Null if it has never been on this server. Nobody outside is asked.
    /// </summary>
    public async Task<ClerkPlayer?> Find(string nameOrNumber)
    {
        PlayerRecord? record;
        if (Guid.TryParse(nameOrNumber, out var number))
            record = await _db.GetPlayerRecordByUserId(new NetUserId(number));
        else if (_players.TryGetSessionByUsername(nameOrNumber, out var session))
            record = await _db.GetPlayerRecordByUserId(session.UserId);
        else
            record = await _db.GetPlayerRecordByUserName(nameOrNumber);

        return record == null
            ? null
            : new ClerkPlayer(record.UserId, record.LastSeenUserName, record.FirstSeenTime, record.LastSeenTime);
    }

    /// <summary>
    /// Suggests accounts that were here since the server started. The bot gets the number of the chosen one.
    /// </summary>
    public IReadOnlyList<ClerkChoice> Suggest(string typed)
    {
        // Names that begin like that come first, then whoever was here last.
        return _seen
            .Where(s => s.Name.Contains(typed, StringComparison.OrdinalIgnoreCase))
            .Reverse()
            .OrderByDescending(s => s.Name.StartsWith(typed, StringComparison.OrdinalIgnoreCase))
            .Take(MaxChoices)
            .Select(s => new ClerkChoice(s.Name, s.Account.ToString()))
            .ToList();
    }
}
