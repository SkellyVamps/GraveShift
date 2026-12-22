// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.Merits;

/// <summary>
/// The command exam: which questions exist, how many one attempt draws and how many right answers pass.
/// Code reads the single instance <see cref="MeritMath.ExamId"/>.
/// </summary>
/// <remarks>
/// The text of a question lives in the locale file: "merits-exam-q-(id)" is the question and
/// "merits-exam-q-(id)-a1" to "-a4" are its answers. The first answer is always the right one; the server
/// shuffles the four for every attempt.
/// </remarks>
[Prototype]
public sealed partial class MeritExamPrototype : IPrototype
{
    /// <summary>
    /// How many answers every question has.
    /// </summary>
    public const int Answers = 4;

    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// The ids of the questions.
    /// </summary>
    [DataField(required: true)]
    public List<string> Questions = new();

    [DataField]
    public int QuestionsPerAttempt = 10;

    /// <summary>
    /// Right answers needed to pass.
    /// </summary>
    [DataField]
    public int PassMark = 8;
}
