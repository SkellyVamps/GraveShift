// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Server._GraveShift.Discord.Core;

/// <summary>
/// Remembers that something failed and when to try it again: after a minute, then each time after twice as long, at most after an hour
/// or the time that was given.
/// The heartbeat asks <see cref="IsTime"/>. Main thread only.
/// </summary>
public sealed class ClerkRetry(ClerkSystem clerk, TimeSpan? longest = null)
{
    public static readonly TimeSpan FirstPause = TimeSpan.FromMinutes(1);
    private readonly TimeSpan _longestPause = longest ?? TimeSpan.FromHours(1);

    private TimeSpan _pause = FirstPause;
    private DateTimeOffset? _next;

    /// <summary>
    /// Whether it failed last time and the pause is over.
    /// </summary>
    public bool IsTime => _next is { } next && clerk.Clock.GetUtcNow() >= next;

    /// <summary>
    /// Whether it failed last time and must not be tried yet.
    /// </summary>
    public bool IsPause => _next is { } next && clerk.Clock.GetUtcNow() < next;

    /// <summary>
    /// It failed. Several failures during one pause count as one.
    /// </summary>
    public void Failed()
    {
        if (IsPause)
            return;

        _next = clerk.Clock.GetUtcNow() + _pause;
        _pause = _pause * 2 < _longestPause ? _pause * 2 : _longestPause;
    }

    public void Worked()
    {
        _next = null;
        _pause = FirstPause;
    }
}
