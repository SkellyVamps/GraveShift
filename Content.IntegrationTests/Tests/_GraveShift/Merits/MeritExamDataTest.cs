// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

/// <summary>
/// Checks every exam file. The messages are written for whoever edits the questions.
/// </summary>
[TestOf(typeof(MeritExamPrototype))]
public sealed class MeritExamDataTest : GameTest
{
    private const string Folder = "/Prototypes/_GraveShift/Merits/Exams";

    // Longer texts no longer read well in the record window.
    private const int LongestName = 60;
    private const int LongestQuestion = 300;
    private const int LongestAnswer = 200;

    private static readonly Regex ExamIdRegex = new(@"^  id:\s*(\S+)", RegexOptions.Multiline);

    [SidedDependency(Side.Server)] private IResourceManager _resources = default!;

    [Test]
    [Description("Every exam has enough complete questions, a pass mark that can be reached, unique ids, four different answers and texts that fit the window.")]
    public async Task EveryExamFileIsReadyToUse()
    {
        await Server.WaitAssertion(() =>
        {
            var files = FilesByExam();
            var wrong = new List<string>();
            var exams = SProtoMan.EnumeratePrototypes<MeritExamPrototype>().ToList();
            Assert.That(exams, Is.Not.Empty, "No exam was loaded.");

            foreach (var exam in exams)
            {
                var file = files.GetValueOrDefault(exam.ID, $"(the file of exam '{exam.ID}')");

                // Question count, pass mark, ids, empty texts, the three wrong answers.
                wrong.AddRange(exam.Problems().Select(problem => $"{file}: {problem}"));

                if (exam.Name.Length > LongestName)
                    wrong.Add($"{file}: the name of the exam is longer than {LongestName} characters.");

                foreach (var entry in exam.Questions)
                {
                    var where = $"{file}: Exam '{exam.ID}', question '{entry.Id}'";

                    if (entry.Question.Length > LongestQuestion)
                        wrong.Add($"{where}: the question is longer than {LongestQuestion} characters.");

                    var answers = entry.Wrong.Append(entry.Right).ToList();
                    if (answers.Any(answer => answer.Length > LongestAnswer))
                        wrong.Add($"{where}: an answer is longer than {LongestAnswer} characters.");

                    // Answers that differ only in capitals or spaces look the same to a player.
                    var looks = answers.Select(answer => answer.Trim()).Distinct(StringComparer.OrdinalIgnoreCase);
                    if (entry.Problem() == null && looks.Count() != answers.Count)
                        wrong.Add($"{where}: two answers differ only in capital letters or spaces.");
                }
            }

            foreach (var id in MeritMath.Exams(SProtoMan.Index(MeritMath.Rules)))
            {
                if (!SProtoMan.HasIndex(id))
                    wrong.Add($"rules.yml: a job asks for the exam '{id}', and no exam file has that id.");
            }

            Assert.That(wrong, Is.Empty, "Please fix these:\n" + string.Join('\n', wrong));
        });
    }

    /// <summary>
    /// The file each exam of the exam folder is written in.
    /// </summary>
    private Dictionary<string, string> FilesByExam()
    {
        var files = new Dictionary<string, string>();

        foreach (var path in _resources.ContentFindFiles(new ResPath(Folder)))
        {
            foreach (Match match in ExamIdRegex.Matches(_resources.ContentFileReadAllText(path)))
            {
                files[match.Groups[1].Value] = $"Resources{path}";
            }
        }

        return files;
    }
}
