// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._GraveShift.Merits;

/// <summary>
/// The player's command exam, as part of <see cref="MeritStateEvent"/>.
/// </summary>
/// <param name="Required">Whether a passed exam is part of qualifying for the command jobs.</param>
/// <param name="Passed">Whether the player has passed.</param>
/// <param name="Offered">
/// Whether the player may sit the exam: they have the points for at least one job that needs it.
/// </param>
/// <param name="RetrySeconds">Seconds until the next attempt is possible after a fail. 0 when there is no wait.</param>
/// <param name="Questions">How many questions one attempt has.</param>
/// <param name="PassMark">Right answers needed to pass.</param>
[Serializable, NetSerializable]
public sealed record MeritExamData(bool Required, bool Passed, bool Offered, int RetrySeconds, int Questions, int PassMark);

/// <summary>
/// One question of an attempt. <see cref="Order"/> holds the four answer numbers (1 to 4) in the order they
/// are shown.
/// </summary>
[Serializable, NetSerializable]
public sealed record MeritExamQuestion(string Id, byte[] Order);

/// <summary>
/// Client to server: start the exam, or show me my open attempt again.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritExamStartRequestEvent : EntityEventArgs;

/// <summary>
/// Server to the player: the questions of their open attempt.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritExamQuestionsEvent(List<MeritExamQuestion> questions) : EntityEventArgs
{
    public readonly List<MeritExamQuestion> Questions = questions;
}

/// <summary>
/// Client to server: hand in. For each question the position (0 to 3) of the answer picked.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritExamSubmitEvent(byte[] chosen) : EntityEventArgs
{
    public readonly byte[] Chosen = chosen;
}

/// <summary>
/// Server to the player: the outcome of a hand-in, or why a request was refused. The message is already
/// localised.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritExamResultEvent(bool finished, bool passed, int score, int total, string message) : EntityEventArgs
{
    /// <summary>
    /// False when the request was refused and no attempt ended.
    /// </summary>
    public readonly bool Finished = finished;

    public readonly bool Passed = passed;
    public readonly int Score = score;
    public readonly int Total = total;
    public readonly string Message = message;
}
