// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.Merits;

/// <summary>
/// One exam: its questions, how many one attempt draws and how many right answers pass. A job asks for an
/// exam by naming its id in the rules (<see cref="MeritJobGate.Exam"/>).
/// </summary>
/// <remarks>
/// Each exam is one file under Resources/Prototypes/_GraveShift/Merits/Exams, with every question and its
/// answers in plain text, so that editing an exam needs only that file. The server shuffles the four answers
/// for every attempt. A mistake in a file never stops the game: a question that cannot be asked is left out,
/// the numbers are held to what the file has, and <see cref="Problems"/> says what is wrong in plain words.
/// </remarks>
[Prototype]
public sealed partial class MeritExamPrototype : IPrototype
{
    /// <summary>
    /// How many answers every question has: the right one and <see cref="WrongAnswers"/> wrong ones.
    /// </summary>
    public const int Answers = 4;

    public const int WrongAnswers = Answers - 1;

    /// <summary>
    /// The longest id of an exam: the width of its column in the database.
    /// </summary>
    public const int MaxIdLength = 64;

    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// The name shown to players and administrators, as plain text.
    /// </summary>
    [DataField]
    public string Name = string.Empty;

    [DataField(required: true, customTypeSerializer: typeof(MeritExamQuestionsSerializer))]
    public List<MeritExamEntry> Questions = new();

    [DataField]
    public int QuestionsPerAttempt = 10;

    /// <summary>
    /// Right answers needed to pass.
    /// </summary>
    [DataField]
    public int PassMark = 8;

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? ID : Name;

    /// <summary>
    /// The questions that can be asked: complete ones, and of two with the same id only the first.
    /// </summary>
    public List<MeritExamEntry> Usable()
    {
        var ids = new HashSet<string>();
        return Questions.Where(entry => entry.Problem() == null && ids.Add(entry.Id)).ToList();
    }

    /// <summary>
    /// How many questions one attempt has. 0 when there is no question to ask, and then the exam cannot be
    /// sat and no job asks for it.
    /// </summary>
    public int Drawn
    {
        get
        {
            var usable = Usable().Count;
            return usable == 0 ? 0 : Math.Clamp(QuestionsPerAttempt, 1, usable);
        }
    }

    /// <summary>
    /// Right answers that pass an attempt of <paramref name="questions"/> questions: the pass mark, at least
    /// 1 and never more than were asked.
    /// </summary>
    public int Needed(int questions)
    {
        return questions <= 0 ? 0 : Math.Clamp(PassMark, 1, questions);
    }

    /// <summary>
    /// Everything that is wrong with this exam, in plain words. Empty when nothing is.
    /// </summary>
    public List<string> Problems()
    {
        var problems = new List<string>();
        var exam = $"Exam '{ID}'";

        if (ID.Length > MaxIdLength)
            problems.Add($"{exam}: the id is longer than {MaxIdLength} characters.");

        if (string.IsNullOrWhiteSpace(Name))
            problems.Add($"{exam}: it has no name.");

        var ids = new HashSet<string>();
        for (var i = 0; i < Questions.Count; i++)
        {
            var entry = Questions[i];
            var question = string.IsNullOrWhiteSpace(entry.Id) ? $"number {i + 1}" : $"'{entry.Id}'";

            if (entry.Problem() is { } problem)
                problems.Add($"{exam}, question {question}: {problem}.");
            else if (!ids.Add(entry.Id))
                problems.Add($"{exam}, question {question}: another question has the same id.");
        }

        var usable = Usable().Count;

        if (usable == 0)
            problems.Add($"{exam}: it has no question that can be asked.");

        if (QuestionsPerAttempt < 1)
            problems.Add($"{exam}: questionsPerAttempt must be at least 1.");
        else if (QuestionsPerAttempt > usable)
            problems.Add($"{exam}: questionsPerAttempt is {QuestionsPerAttempt} but only {usable} questions can be asked.");

        if (PassMark < 1)
            problems.Add($"{exam}: passMark must be at least 1.");
        else if (PassMark > Drawn)
            problems.Add($"{exam}: passMark is {PassMark} but an attempt has only {Drawn} questions.");

        return problems;
    }
}

/// <summary>
/// One question of an exam as written in its file. All texts are plain text.
/// </summary>
[DataDefinition]
public sealed partial class MeritExamEntry
{
    /// <summary>
    /// A short name of the question, unique in its exam.
    /// </summary>
    [DataField]
    public string Id = string.Empty;

    [DataField]
    public string Question = string.Empty;

    /// <summary>
    /// The right answer.
    /// </summary>
    [DataField]
    public string Right = string.Empty;

    /// <summary>
    /// The three wrong answers.
    /// </summary>
    [DataField]
    public List<string> Wrong = new();

    public const string UnreadableProblem =
        "it cannot be read: a line of it is left empty or has the wrong shape (put texts in quotes)";

    /// <summary>
    /// Set by the list serializer for a question it could not read at all.
    /// </summary>
    public bool Unreadable;

    /// <summary>
    /// Why this question cannot be asked, or null when it can.
    /// </summary>
    public string? Problem()
    {
        if (Unreadable)
            return UnreadableProblem;

        if (string.IsNullOrWhiteSpace(Id))
            return "it has no id";

        if (string.IsNullOrWhiteSpace(Question))
            return "it has no question text";

        if (string.IsNullOrWhiteSpace(Right))
            return "it has no right answer";

        if (Wrong.Count != MeritExamPrototype.WrongAnswers)
            return $"it needs exactly {MeritExamPrototype.WrongAnswers} wrong answers and has {Wrong.Count}";

        if (Wrong.Any(string.IsNullOrWhiteSpace))
            return "one of its wrong answers is empty";

        if (Wrong.Append(Right).Distinct().Count() != MeritExamPrototype.Answers)
            return "two of its answers are the same";

        return null;
    }
}
