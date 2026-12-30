// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server._GraveShift.Discord;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.Discord.Core;

/// <summary>
/// Counts what each person on Discord does, by their Discord number. The game's own counter needs a session. Main thread only.
/// </summary>
/// <remarks>
/// It lives in memory, so a restart sets it back. The limit for bans and kicks is counted in the database instead.
/// </remarks>
public sealed partial class ClerkFlood(ClerkSystem clerk)
{
    private const int MaxActions = 20;
    private const int MaxMenuSteps = 100;
    private const int MaxWrongCodes = 5;
    private static readonly TimeSpan ActionTime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan CommandPause = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan CodeTime = TimeSpan.FromHours(1);
    private static readonly TimeSpan CleanInterval = TimeSpan.FromMinutes(10);

    [Dependency] private IConfigurationManager _cfg = default!;

    private readonly ClerkSystem _clerk = clerk;

    /// <summary>
    /// For each person and kind the moments at which something counted stops to count, the oldest first.
    /// </summary>
    private readonly Dictionary<(ulong User, string Kind), Queue<DateTimeOffset>> _counted = new();

    private DateTimeOffset _nextClean;

    /// <summary>
    /// Counts a command, click or form. False if it is too much: more than 20 of all in 5 minutes, or more than one command in
    /// 2 seconds. A quick click on a card that has just appeared is no flood. The core asks this itself.
    /// </summary>
    /// <param name="menuStep">
    /// A step in a menu that only leads somewhere counts by itself, up to 100 in 5 minutes. What does the same as a command is no such step.
    /// </param>
    public bool Command(ulong user, ClerkInteractionKind kind, bool menuStep = false)
    {
        if (menuStep)
            return Take(user, "menu", MaxMenuSteps, ActionTime);

        if (Count(user, "action") >= MaxActions)
            return false;

        if (kind == ClerkInteractionKind.Command && !Take(user, "command", 1, CommandPause))
            return false;

        return Take(user, "action", MaxActions, ActionTime);
    }

    /// <summary>
    /// Counts a line that goes from Discord into the game. False if it is too much, with the limits of the game's chat
    /// ("chat.rate_limit_count" and "chat.rate_limit_period").
    /// </summary>
    public bool Chat(ulong user)
    {
        return Take(user, "chat", _cfg.GetCVar(CCVars.ChatRateLimitCount), TimeSpan.FromSeconds(_cfg.GetCVar(CCVars.ChatRateLimitPeriod)));
    }

    /// <summary>
    /// Whether somebody may hand in a code. Not after 5 wrong ones within an hour.
    /// </summary>
    public bool MayTryCode(ulong user) => Count(user, "code") < MaxWrongCodes;

    /// <summary>
    /// Counts a wrong code.
    /// </summary>
    public void WrongCode(ulong user) => Take(user, "code", int.MaxValue, CodeTime);

    /// <summary>
    /// True for the first call, and again when the time since the last true one is over. For hints that must not be repeated all the time.
    /// </summary>
    public bool FirstIn(TimeSpan time, ulong user, string hint) => Take(user, "hint " + hint, 1, time);

    private int Count(ulong user, string kind)
    {
        if (!_counted.TryGetValue((user, kind), out var times))
            return 0;

        var now = _clerk.Clock.GetUtcNow();
        while (times.TryPeek(out var end) && end <= now)
        {
            times.Dequeue();
        }

        return times.Count;
    }

    /// <summary>
    /// Counts one more, unless there are already as many as allowed. What is refused does not count.
    /// </summary>
    private bool Take(ulong user, string kind, int max, TimeSpan time)
    {
        Clean();
        if (Count(user, kind) >= max)
            return false;

        _counted.GetOrNew((user, kind)).Enqueue(_clerk.Clock.GetUtcNow() + time);
        return true;
    }

    /// <summary>
    /// Forgets people who have done nothing for a while.
    /// </summary>
    private void Clean()
    {
        var now = _clerk.Clock.GetUtcNow();
        if (now < _nextClean)
            return;

        _nextClean = now + CleanInterval;
        foreach (var key in _counted.Where(c => c.Value.All(end => end <= now)).Select(c => c.Key).ToList())
        {
            _counted.Remove(key);
        }
    }
}
