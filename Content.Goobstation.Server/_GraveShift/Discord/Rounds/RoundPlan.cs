// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.GameTicking;

namespace Content.Goobstation.Server._GraveShift.Discord.Rounds;

/// <summary>
/// How it stands with the round now, as far as people outside may know it.
/// </summary>
/// <param name="Round">The number of the round. When a new lobby opens, the run level changes before the number does.</param>
/// <param name="Map">Null while none is chosen.</param>
/// <param name="Time">How long the round has been running. Zero in the lobby.</param>
/// <param name="Roleplay">The roleplay level in words.</param>
/// <param name="Alert">The alert level in words. Null in the lobby and on stations without one.</param>
/// <param name="Paused">Whether the clock stands still because nobody is there.</param>
public sealed record RoundSnapshot(
    int Round,
    GameRunLevel Level,
    int Players,
    string? Map,
    TimeSpan Time,
    string Roleplay,
    string? Alert,
    bool Paused);

/// <summary>
/// What stands on Discord about a round.
/// </summary>
/// <param name="Shown">What the message shows. Null if there is no message yet.</param>
/// <param name="ShownAt">When it was posted or edited last.</param>
/// <param name="Locked">Whether the thread is locked.</param>
/// <param name="Summary">Whether the summary was posted.</param>
/// <param name="Started">Whether the round has really begun. If not, the message and the thread go on with the next number.</param>
public sealed record RoundSent(
    RoundSnapshot? Shown,
    DateTimeOffset ShownAt,
    bool HasThread,
    bool Locked,
    bool Summary,
    bool Started)
{
    public static readonly RoundSent Nothing = new(null, default, false, false, false, false);
}

/// <summary>
/// One thing to do on Discord.
/// </summary>
public enum RoundStep : byte
{
    /// <summary>Post the message of a new round.</summary>
    Post,

    /// <summary>The new message pings the role for a new lobby. It only comes directly after <see cref="Post"/> and is done with it.</summary>
    Ping,

    /// <summary>Bring the message up to date.</summary>
    Edit,

    OpenThread,
    Lock,
    Unlock,

    /// <summary>Post the summary of the round.</summary>
    Summary,

    /// <summary>The message of the last round gets its final text, and its thread is locked and archived.</summary>
    Close,
}

/// <summary>
/// Works out what has to happen on Discord, from the state of the round and what stands there already. It neither knows the game nor
/// Discord, so it can be tested alone.
/// </summary>
public static class RoundPlan
{
    /// <summary>
    /// The shortest time between two changes of the message.
    /// </summary>
    public static readonly TimeSpan EditPause = TimeSpan.FromSeconds(20);

    /// <summary>
    /// The same if only the clock has moved.
    /// </summary>
    public static readonly TimeSpan ClockPause = TimeSpan.FromSeconds(60);

    /// <param name="now">How it stands with the round.</param>
    /// <param name="sent">What stands on Discord, <see cref="RoundSent.Nothing"/> at the start.</param>
    /// <param name="time">The time now.</param>
    /// <param name="lastPing">When the role for a new lobby was pinged last, also before a restart.</param>
    /// <param name="pingPause">The shortest time between two pings.</param>
    /// <returns>
    /// The steps in the order in which they must happen. Empty if everything is right. Only the first is sure: after it, look again,
    /// since the round has gone on in the meantime.
    /// </returns>
    public static List<RoundStep> Next(RoundSnapshot now, RoundSent sent, DateTimeOffset time, DateTimeOffset? lastPing, TimeSpan pingPause)
    {
        var steps = new List<RoundStep>();

        // The server has not counted a round yet.
        if (now.Round == 0)
            return steps;

        var inLobby = now.Level == GameRunLevel.PreRoundLobby;
        var inRound = now.Level == GameRunLevel.InRound;
        if (sent is { Shown: { } last, Started: true })
        {
            if (now.Round != last.Round)
            {
                steps.Add(RoundStep.Close);
                sent = RoundSent.Nothing;
            }
            else if (inLobby)
            {
                // The new lobby has no number yet.
                return steps;
            }
        }

        if (sent.Shown == null)
        {
            steps.Add(RoundStep.Post);
            if (inLobby && (lastPing is not { } ping || time - ping >= pingPause))
                steps.Add(RoundStep.Ping);
            sent = RoundSent.Nothing with { Shown = now, ShownAt = time };
        }

        if (!sent.HasThread)
            steps.Add(RoundStep.OpenThread);

        // Before the message, so that nobody writes in the thread longer than they should.
        if (sent.Locked != inRound)
            steps.Add(inRound ? RoundStep.Lock : RoundStep.Unlock);

        if (now.Level == GameRunLevel.PostRound && !sent.Summary)
            steps.Add(RoundStep.Summary);

        if (MustEdit(now, sent.Shown, time - sent.ShownAt))
            steps.Add(RoundStep.Edit);

        return steps;
    }

    private static bool MustEdit(RoundSnapshot now, RoundSnapshot shown, TimeSpan since)
    {
        if (now with { Time = shown.Time } != shown)
            return since >= EditPause;

        // The message shows whole minutes.
        return (int) now.Time.TotalMinutes != (int) shown.Time.TotalMinutes && since >= ClockPause;
    }
}
