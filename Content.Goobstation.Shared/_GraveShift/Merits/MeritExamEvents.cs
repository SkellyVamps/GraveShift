// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._GraveShift.Merits;

/// <summary>
/// One exam as it stands for the player, as part of <see cref="MeritStateEvent"/>.
/// </summary>
/// <param name="Exam">The id of the <see cref="MeritExamPrototype"/>.</param>
/// <param name="Required">Whether a passed exam is part of qualifying for the jobs that name it.</param>
/// <param name="Passed">Whether the player has passed.</param>
/// <param name="Offered">
/// Whether the player may sit the exam: they have the points for at least one job that needs it.
/// </param>
/// <param name="RetrySeconds">Seconds until the next attempt is possible after a fail. 0 when there is no wait.</param>
/// <param name="Questions">How many questions one attempt has.</param>
/// <param name="PassMark">Right answers needed to pass.</param>
[Serializable, NetSerializable]
public sealed record MeritExamData(
    string Exam,
    bool Required,
    bool Passed,
    bool Offered,
    int RetrySeconds,
    int Questions,
    int PassMark);

/// <summary>
/// One question of an attempt, as it was drawn: the texts travel with it, so that an open attempt stays
/// whole when the exam file is changed under it.
/// </summary>
/// <param name="Id">The id of the question in the exam.</param>
/// <param name="Order">
/// The four answer numbers in the order they are shown. 1 is the right answer, 2 to 4 are the wrong ones.
/// </param>
/// <param name="Question">The question, as plain text.</param>
/// <param name="Answers">The answers in the order shown, as plain text.</param>
[Serializable, NetSerializable]
public sealed record MeritExamQuestion(string Id, byte[] Order, string Question, string[] Answers);

/// <summary>
/// Client to server: start an exam, or show me my open attempt at it again.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritExamStartRequestEvent(string exam) : EntityEventArgs
{
    public readonly string Exam = exam;
}

/// <summary>
/// Server to the player: the questions of their open attempt.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritExamQuestionsEvent(string exam, List<MeritExamQuestion> questions) : EntityEventArgs
{
    public readonly string Exam = exam;
    public readonly List<MeritExamQuestion> Questions = questions;
}

/// <summary>
/// Client to server: hand in. For each question the position (0 to 3) of the answer picked.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritExamSubmitEvent(string exam, byte[] chosen) : EntityEventArgs
{
    public readonly string Exam = exam;
    public readonly byte[] Chosen = chosen;
}

/// <summary>
/// Server to the player: the outcome of a hand-in, or why a request was refused. The message is already
/// localised.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritExamResultEvent(string exam, bool finished, bool passed, int score, int total, string message)
    : EntityEventArgs
{
    public readonly string Exam = exam;

    /// <summary>
    /// False when the request was refused and no attempt ended.
    /// </summary>
    public readonly bool Finished = finished;

    public readonly bool Passed = passed;
    public readonly int Score = score;
    public readonly int Total = total;
    public readonly string Message = message;
}
