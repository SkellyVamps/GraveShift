// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Content.Client.Players.PlayTimeTracking;
using Content.Goobstation.Client._GraveShift.Merits;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Database;
using Content.Shared.Roles;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

[TestOf(typeof(MeritExamSystem))]
public sealed class MeritExamTest : MeritGameTest
{
    [SidedDependency(Side.Server)] private MeritExamSystem _exam = default!;
    [SidedDependency(Side.Server)] private IConsoleHost _console = default!;
    [SidedDependency(Side.Client)] private MeritClientSystem _clientMerits = default!;
    [SidedDependency(Side.Client)] private JobRequirementsManager _requirements = default!;
    [SidedDependency(Side.Client)] private IUserInterfaceManager _ui = default!;
    [SidedDependency(Side.Client)] private ILocalizationManager _cLoc = default!;

    [SidedDependency(Side.Server)] private ISerializationManager _serialization = default!;

    private const string CommandExam = MeritMath.ExamId;
    private const string SecurityExam = "Security";
    private const string EngineeringExam = "Engineering";
    private const string CargoExam = "Cargo";
    private const string EmptyLineExam = "TestEmptyLineExam";
    private const string BadExam = "TestBadExam";

    private static readonly string[] AllExams = { CommandExam, "Security", "Engineering", "Medical", "Science", "Cargo" };

    private static readonly string[] Departments =
    {
        "Command", "Security", "Engineering", "Medical", "Science", "Silicon", "Cargo", "Service",
    };

    private MeritExamPrototype Exam => SProtoMan.Index(MeritMath.Exam);

    /// <summary>
    /// The heading of the list of exams, with none of them passed.
    /// </summary>
    private string Heading(int ready) => _cLoc.GetString("merits-exam-heading", ("passed", 0), ("total", AllExams.Length), ("ready", ready));

    private string Name(string exam) => SProtoMan.Index<MeritExamPrototype>(exam).DisplayName;

    /// <summary>
    /// A server text that names an exam.
    /// </summary>
    private string Named(string key, string exam = CommandExam) => SLoc.GetString(key, ("exam", Name(exam)));

    private string Scored(string key, int score, int total, string exam = CommandExam) =>
        SLoc.GetString(key, ("exam", Name(exam)), ("score", score), ("total", total));

    private MeritExamData Data(string exam = CommandExam) => _clientMerits.State!.Exams.Single(data => data.Exam == exam);

    /// <summary>
    /// A console that keeps what a command printed.
    /// </summary>
    private sealed class RecordingShell(IConsoleHost host) : IConsoleShell
    {
        public readonly List<string> Lines = new();
        public readonly List<string> Errors = new();

        public IConsoleHost ConsoleHost => host;
        public bool IsLocal => true;
        public bool IsServer => true;
        public ICommonSession Player => null;

        public void ExecuteCommand(string command) => host.ExecuteCommand(null, command);
        public void RemoteExecuteCommand(string command) { }
        public void WriteLine(string text) => Lines.Add(text);
        public void WriteLine(FormattedMessage message) => Lines.Add(message.ToString());
        public void WriteError(string text) => Errors.Add(text);
        public void Clear() { }
    }

    private async Task<RecordingShell> Run(string command, params string[] args)
    {
        var shell = new RecordingShell(_console);
        await Server.WaitPost(() =>
        {
            Assert.That(_console.AvailableCommands, Does.ContainKey(command));
            _console.AvailableCommands[command].Execute(shell, $"{command} {string.Join(' ', args)}", args);
        });
        await RunTicksSync(5);
        return shell;
    }

    /// <summary>
    /// A job whose points make the exam available. For the command exam the one that asks for least.
    /// </summary>
    private static string JobFor(string exam) => exam switch
    {
        CommandExam => "HeadOfPersonnel",
        SecurityExam => "HeadOfSecurity",
        EngineeringExam => "ChiefEngineer",
        "Medical" => "ChiefMedicalOfficer",
        "Science" => "ResearchDirector",
        CargoExam => "Quartermaster",
        _ => throw new ArgumentException($"No job for the exam {exam}."),
    };

    /// <summary>
    /// Gives an account the points from which an exam is offered, unless it has them.
    /// </summary>
    private async Task Offer(NetUserId user, string exam = CommandExam)
    {
        var offered = false;
        await Server.WaitPost(() => offered = _exam.IsOffered(user, exam));
        if (!offered)
            await GivePointsFor(user, JobFor(exam));
    }

    /// <summary>
    /// The record of one exam of an account as the database has it. Null when it never handed that one in.
    /// </summary>
    private async Task<StandingExam> Record(NetUserId user, string exam = CommandExam)
    {
        var records = await RunOnServer(() => Db.GetStandingExamsAsync(user));
        return records.SingleOrDefault(record => record.Exam == exam);
    }

    /// <summary>
    /// How many attempts at an exam an account has handed in.
    /// </summary>
    private async Task<int> Attempts(NetUserId user, string exam = CommandExam)
    {
        return (await Record(user, exam))?.Attempts ?? 0;
    }

    /// <summary>
    /// Asks for an attempt.
    /// </summary>
    /// <param name="offer">
    /// Whether to give the account the points from which the exam is offered first. Every test but the one
    /// about that rule wants an attempt, not the rule.
    /// </param>
    private async Task<(bool Started, List<MeritExamQuestion> Questions, string Message)> Start(
        NetUserId user,
        bool offer = true,
        string exam = CommandExam)
    {
        if (offer)
            await Offer(user, exam);

        var started = false;
        List<MeritExamQuestion> questions = null!;
        var message = string.Empty;
        await Server.WaitPost(() => started = _exam.TryStart(user, exam, out questions, out message));
        return (started, questions, message);
    }

    private async Task<(bool Accepted, MeritExamResultEvent Result)> Submit(NetUserId user, byte[] chosen, string exam = CommandExam)
    {
        var accepted = false;
        Task<MeritExamResultEvent> task = null!;
        await Server.WaitPost(() => accepted = _exam.TrySubmit(user, exam, chosen, out task));
        var result = await task;
        await RunTicksSync(5);
        return (accepted, result);
    }

    /// <summary>
    /// For each question the position that shows the right answer, which is always answer number 1.
    /// </summary>
    private static byte[] RightAnswers(List<MeritExamQuestion> questions)
    {
        return questions.Select(question => (byte) Array.IndexOf(question.Order, (byte) 1)).ToArray();
    }

    /// <summary>
    /// For each question a position that shows a wrong answer.
    /// </summary>
    private static byte[] WrongAnswers(List<MeritExamQuestion> questions)
    {
        return questions.Select(question => (byte) Array.FindIndex(question.Order, answer => answer != 1)).ToArray();
    }

    /// <summary>
    /// Right answers for the first questions, wrong ones for the rest.
    /// </summary>
    private static byte[] Answers(List<MeritExamQuestion> questions, int right)
    {
        var chosen = WrongAnswers(questions);
        Array.Copy(RightAnswers(questions), chosen, right);
        return chosen;
    }

    private async Task<MeritExamResultEvent> Pass(NetUserId user, string exam = CommandExam)
    {
        var (started, questions, message) = await Start(user, exam: exam);
        Assert.That(started, Is.True, message);

        var (accepted, result) = await Submit(user, RightAnswers(questions), exam);
        Assert.That(accepted, Is.True, result.Message);
        Assert.That(result.Passed, Is.True, result.Message);
        return result;
    }

    private async Task<bool> Passed(NetUserId user, string exam = CommandExam)
    {
        var passed = false;
        await Server.WaitPost(() => passed = Manager.HasPassedExam(user, exam));
        return passed;
    }

    private async Task<bool> Locked(NetUserId user, string job)
    {
        var locked = false;
        await Server.WaitPost(() => locked = Gate.IsLocked(user, job));
        return locked;
    }

    private async Task<(bool Allowed, string Reason)> ClientAllowed(string job)
    {
        var allowed = false;
        var text = string.Empty;
        await Client.WaitPost(() =>
        {
            allowed = _requirements.IsAllowed(CProtoMan.Index<JobPrototype>(job), null, out var reason);
            text = reason?.ToString() ?? string.Empty;
        });

        return (allowed, text);
    }

    [Test]
    public async Task StartDrawsDistinctQuestions()
    {
        var (started, questions, message) = await Start(PlayerUser);
        Assert.That(started, Is.True, message);

        var exam = Exam;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(questions, Has.Count.EqualTo(exam.QuestionsPerAttempt));
            Assert.That(questions.Select(question => question.Id), Is.Unique);
            Assert.That(questions.Select(question => question.Id), Is.SubsetOf(exam.Questions.Select(entry => entry.Id).ToList()));

            foreach (var question in questions)
            {
                Assert.That(question.Order, Is.EquivalentTo(new byte[] { 1, 2, 3, 4 }), question.Id);

                // The texts travel with the attempt, in the order of the numbers.
                var entry = exam.Questions.Single(other => other.Id == question.Id);
                Assert.That(question.Question, Is.EqualTo(entry.Question), question.Id);
                Assert.That(question.Answers,
                    Is.EqualTo(question.Order.Select(number => number == 1 ? entry.Right : entry.Wrong[number - 2])),
                    question.Id);
            }
        }
    }

    [Test]
    [Description("Nobody draws again for easier questions: the open attempt comes back, also after a round restart.")]
    public async Task OpenAttemptIsStable()
    {
        var first = await Start(PlayerUser);
        Assert.That(first.Started, Is.True, first.Message);

        var second = await Start(PlayerUser);
        Assert.That(second.Started, Is.True, second.Message);
        Assert.That(second.Questions.Select(q => q.Id), Is.EqualTo(first.Questions.Select(q => q.Id)));
        Assert.That(second.Questions.Select(q => q.Order), Is.EqualTo(first.Questions.Select(q => q.Order)));

        await Server.WaitPost(() => Ticker.RestartRound());
        await RunTicksSync(30);

        var third = await Start(PlayerUser);
        Assert.That(third.Started, Is.True, third.Message);
        Assert.That(third.Questions.Select(q => q.Id), Is.EqualTo(first.Questions.Select(q => q.Id)));
        Assert.That(third.Questions.Select(q => q.Order), Is.EqualTo(first.Questions.Select(q => q.Order)));
    }

    [Test]
    [Description("A pass is stored on the exam record, not as a history entry; it reaches the client and never moves points.")]
    public async Task PassStoresRecordAndState()
    {
        Assert.That(await Grant(PlayerUser, Engineering, 2), Is.True);
        await Offer(PlayerUser);
        var entries = (await Rows(PlayerUser)).Count;

        Dictionary<string, int> before = null!;
        await Server.WaitPost(() => before = Manager.GetStanding(PlayerUser));

        var result = await Pass(PlayerUser);
        var total = Exam.QuestionsPerAttempt;

        var record = await Record(PlayerUser);
        Dictionary<string, int> after = null!;
        await Server.WaitPost(() => after = Manager.GetStanding(PlayerUser));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Finished, Is.True);
            Assert.That(result.Score, Is.EqualTo(total));
            Assert.That(result.Total, Is.EqualTo(total));
            Assert.That(result.Message, Is.EqualTo(Scored("merits-exam-passed", total, total)));

            Assert.That(record, Is.Not.Null);
            Assert.That(record!.Passed, Is.True);
            Assert.That(record.PassedAt, Is.Not.Null);
            Assert.That(record.PassedNote, Is.EqualTo($"{total}/{total}"));
            Assert.That(record.Attempts, Is.EqualTo(1));
            Assert.That(await Rows(PlayerUser), Has.Count.EqualTo(entries), "An exam result is no history entry.");

            Assert.That(await Passed(PlayerUser), Is.True);
            Assert.That(after, Is.EqualTo(before), "A pass must not move points.");

            var state = _clientMerits.State;
            Assert.That(state, Is.Not.Null);
            Assert.That(Data().Passed, Is.True);
            Assert.That(Data().Required, Is.True);
            Assert.That(Data().RetrySeconds, Is.Zero);
            Assert.That(Data().Questions, Is.EqualTo(total));
            Assert.That(Data().PassMark, Is.EqualTo(Exam.PassMark));
            Assert.That(Data().Offered, Is.True);
            Assert.That(state!.Exams.Where(data => data.Passed).Select(data => data.Exam), Is.EqualTo(new[] { CommandExam }));
            Assert.That(state.History, Has.Count.EqualTo(entries));
        }

        var again = await Start(PlayerUser);
        Assert.That(again.Started, Is.False);
        Assert.That(again.Message, Is.EqualTo(Text("merits-exam-fail-passed")));
    }

    [Test]
    public async Task PassMarkIsTheBoundary()
    {
        var exam = Exam;

        var (started, questions, message) = await Start(PlayerUser);
        Assert.That(started, Is.True, message);
        var (accepted, result) = await Submit(PlayerUser, Answers(questions, exam.PassMark));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(accepted, Is.True);
            Assert.That(result.Passed, Is.True);
            Assert.That(result.Score, Is.EqualTo(exam.PassMark));
            Assert.That(await Passed(PlayerUser), Is.True);
        }

        var other = await MakeCrew(Passenger);
        (started, questions, message) = await Start(other.User);
        Assert.That(started, Is.True, message);
        (accepted, result) = await Submit(other.User, Answers(questions, exam.PassMark - 1));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(accepted, Is.True);
            Assert.That(result.Finished, Is.True);
            Assert.That(result.Passed, Is.False);
            Assert.That(result.Score, Is.EqualTo(exam.PassMark - 1));
            Assert.That(await Passed(other.User), Is.False);
            Assert.That((await Record(other.User))?.Passed, Is.False);
            Assert.That((await Record(other.User))?.LastFailedAt, Is.Not.Null);
        }
    }

    [Test]
    [Description("After a fail the next attempt has to wait, and is then drawn anew.")]
    public async Task FailBlocksRetry()
    {
        var (started, questions, message) = await Start(PlayerUser);
        Assert.That(started, Is.True, message);

        var (accepted, result) = await Submit(PlayerUser, WrongAnswers(questions));
        var record = await Record(PlayerUser);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(accepted, Is.True);
            Assert.That(result.Finished, Is.True);
            Assert.That(result.Passed, Is.False);
            Assert.That(result.Score, Is.Zero);
            Assert.That(result.Message, Does.Contain("30"));
            Assert.That(record, Is.Not.Null);
            Assert.That(record!.Passed, Is.False);
            Assert.That(record.LastFailedAt, Is.Not.Null);
            Assert.That(record.Attempts, Is.EqualTo(1));
            Assert.That(await Passed(PlayerUser), Is.False);

            Assert.That(Data().Passed, Is.False);
            Assert.That(Data().RetrySeconds, Is.InRange(29 * 60, 30 * 60));
        }

        var refused = await Start(PlayerUser);
        Assert.That(refused.Started, Is.False);
        Assert.That(refused.Message, Is.EqualTo(SLoc.GetString("merits-exam-fail-wait", ("minutes", 30))));

        await OverrideCVar(Side.Server, MeritCVars.ExamRetryMinutes, 0);
        await RunTicksSync(5);
        Assert.That(Data().RetrySeconds, Is.Zero);

        var retry = await Start(PlayerUser);
        Assert.That(retry.Started, Is.True, retry.Message);
        Assert.That(retry.Questions, Has.Count.EqualTo(Exam.QuestionsPerAttempt));
        Assert.That(retry.Questions, Is.Not.SameAs(questions), "The handed-in attempt must not come back.");
    }

    [Test]
    [Description("While a hand-in is on its way to the database no new attempt is given out: the wait cannot be dodged by asking again at once.")]
    public async Task HandInBeingStoredBlocksNewAttempt()
    {
        var (started, questions, message) = await Start(PlayerUser);
        Assert.That(started, Is.True, message);

        // The test database answers within the call. This holds the write open, as a real database does.
        var gate = new TaskCompletionSource();
        Task<MeritExamResultEvent> first = null!;

        try
        {
            await Server.WaitAssertion(() =>
            {
                Manager.BeforeExamStoreForTest = () => gate.Task;

                Assert.That(_exam.TrySubmit(PlayerUser, CommandExam, WrongAnswers(questions), out first), Is.True);
                Assert.That(first.IsCompleted, Is.False, "The write was not held open, so this test proves nothing.");

                // In the same tick, as a modified client would send it.
                Assert.That(_exam.TryStart(PlayerUser, CommandExam, out var again, out var refusal), Is.False);
                Assert.That(refusal, Is.EqualTo(SLoc.GetString("merits-exam-fail-loading")));
                Assert.That(again, Is.Empty);
                Assert.That(_exam.HasOpenAttempt(PlayerUser, CommandExam), Is.False);

                Assert.That(_exam.TrySubmit(PlayerUser, CommandExam, RightAnswers(questions), out var second), Is.False);
                Assert.That(second.IsCompleted, Is.True, "A refusal is answered at once.");
            });

            // And for as long as the write takes.
            await RunTicksSync(5);
            var during = await Start(PlayerUser);
            Assert.That(during.Started, Is.False);
            Assert.That(during.Message, Is.EqualTo(Text("merits-exam-fail-loading")));
            Assert.That(await Attempts(PlayerUser), Is.Zero);

            await Server.WaitPost(() => gate.SetResult());
            await RunTicksSync(5);
        }
        finally
        {
            gate.TrySetResult();
            await Server.WaitPost(() => Manager.BeforeExamStoreForTest = null);
        }

        var result = await first;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Finished, Is.True);
            Assert.That(result.Passed, Is.False);
            Assert.That(await Attempts(PlayerUser), Is.EqualTo(1));
        }

        // Stored: from here on the fail row itself blocks.
        var after = await Start(PlayerUser);
        Assert.That(after.Started, Is.False);
        Assert.That(after.Message, Is.EqualTo(SLoc.GetString("merits-exam-fail-wait", ("minutes", 30))));

        // With the wait switched off the account is free again: nothing is left behind.
        await OverrideCVar(Side.Server, MeritCVars.ExamRetryMinutes, 0);
        var retry = await Start(PlayerUser);
        Assert.That(retry.Started, Is.True, retry.Message);
    }

    [Test]
    [Description("A hand-in is checked against the record again: no second result after a pass, none during the wait.")]
    public async Task HandInIsCheckedAgain()
    {
        var (started, questions, message) = await Start(PlayerUser);
        Assert.That(started, Is.True, message);

        // A fail lands on the record while the attempt is open (not possible through the exam itself).
        Assert.That(await RunOnServer(() => Manager.RecordExam(PlayerUser, CommandExam, false, "0/10")), Is.Not.Null);

        var (accepted, result) = await Submit(PlayerUser, RightAnswers(questions));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(accepted, Is.False);
            Assert.That(result.Finished, Is.False);
            Assert.That(result.Message, Is.EqualTo(SLoc.GetString("merits-exam-fail-wait", ("minutes", 30))));
            Assert.That(await Attempts(PlayerUser), Is.EqualTo(1));
        }

        await Server.WaitAssertion(() => Assert.That(_exam.HasOpenAttempt(PlayerUser, CommandExam), Is.True));

        // And a pass.
        Assert.That(await RunOnServer(() => Manager.RecordExam(PlayerUser, CommandExam, true, "test")), Is.Not.Null);

        (accepted, result) = await Submit(PlayerUser, RightAnswers(questions));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(accepted, Is.False);
            Assert.That(result.Message, Is.EqualTo(Text("merits-exam-fail-passed")));
            Assert.That(await Attempts(PlayerUser), Is.EqualTo(2));
        }
    }

    [Test]
    public async Task IncompleteHandInKeepsAttempt()
    {
        var (started, questions, message) = await Start(PlayerUser);
        Assert.That(started, Is.True, message);

        var right = RightAnswers(questions);
        var outOfRange = (byte[]) right.Clone();
        outOfRange[^1] = 4;

        foreach (var chosen in new[] { right[..^1], Array.Empty<byte>(), right.Append((byte) 0).ToArray(), outOfRange })
        {
            var (accepted, result) = await Submit(PlayerUser, chosen);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(accepted, Is.False);
                Assert.That(result.Finished, Is.False);
                Assert.That(result.Message, Is.EqualTo(Text("merits-exam-fail-incomplete")));
            }
        }

        Assert.That(await Attempts(PlayerUser), Is.Zero);
        await Server.WaitAssertion(() => Assert.That(_exam.HasOpenAttempt(PlayerUser, CommandExam), Is.True));

        var again = await Start(PlayerUser);
        Assert.That(again.Questions, Is.SameAs(questions));

        // A hand-in without an open attempt is refused the same way.
        var stranger = await MakeCrew(Passenger);
        var (strangerAccepted, _) = await Submit(stranger.User, right);
        Assert.That(strangerAccepted, Is.False);
        Assert.That(await Attempts(stranger.User), Is.Zero);
    }

    [Test]
    [Description("Owner answer 17: the exam is offered once the account has the points for at least one job that needs it, and one pass covers all of them.")]
    public async Task OfferedWithThePointsForACommandJob()
    {
        // Nothing yet.
        var refused = await Start(PlayerUser, offer: false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(refused.Started, Is.False);
            Assert.That(refused.Message, Is.EqualTo(Named("merits-exam-fail-points")));
            Assert.That(Data().Offered, Is.False);
            Assert.That(Data().Required, Is.True);
        }

        // The points for a job that needs no exam do not offer it.
        await GivePointsFor(PlayerUser, Warden);
        refused = await Start(PlayerUser, offer: false);
        Assert.That(refused.Started, Is.False);
        Assert.That(refused.Message, Is.EqualTo(Named("merits-exam-fail-points")));

        // One point short of the cheapest command job.
        await GivePointsFor(PlayerUser, HeadOfPersonnel);
        await SetPoints(PlayerUser, Command, 149);
        Assert.That((await Start(PlayerUser, offer: false)).Started, Is.False);

        await SetPoints(PlayerUser, Command, 150);
        await RunTicksSync(5);
        Assert.That(Data().Offered, Is.True);

        var (started, questions, message) = await Start(PlayerUser, offer: false);
        Assert.That(started, Is.True, message);

        // An attempt that is open may be finished, whatever happens to the points meanwhile.
        await SetPoints(PlayerUser, Command, 0);
        var open = await Start(PlayerUser, offer: false);
        Assert.That(open.Started, Is.True, open.Message);
        Assert.That(open.Questions, Is.SameAs(questions));

        var (accepted, result) = await Submit(PlayerUser, RightAnswers(questions));
        Assert.That(accepted, Is.True, result.Message);
        Assert.That(result.Passed, Is.True);

        // One pass covers every job that asks for the exam: only the points are missing now.
        await Server.WaitAssertion(() =>
        {
            foreach (var gate in Gate.Gates.Where(gate => gate.Exam != null))
            {
                Assert.That(Gate.Qualifies(PlayerUser, gate), Is.False, gate.Job.Id);
            }
        });

        foreach (var job in new[] { Captain, StationAi, ChiefEngineer })
        {
            await GivePointsFor(PlayerUser, job);
        }

        await Server.WaitAssertion(() =>
        {
            foreach (var job in new[] { Captain, HeadOfPersonnel, StationAi })
            {
                Assert.That(Gate.TryGetGate(job, out var gate), Is.True);
                Assert.That(Gate.Qualifies(PlayerUser, gate), Is.True, job);
            }

            // It is no pass of a department's exam.
            Assert.That(Gate.TryGetGate(ChiefEngineer, out var chief), Is.True);
            Assert.That(Gate.Qualifies(PlayerUser, chief), Is.False);
        });
    }

    [Test]
    [Description("The lobby's job list says that the exam is what is missing, for a job that is on points this round; a job that is open to everyone asks for nothing.")]
    public async Task LobbyLockReasonNamesExam()
    {
        // Another player has the points and the exam and wants these jobs: they are on points this round.
        var holder = await MakeCrew(Passenger);
        await SetPoints(holder.User, Engineering, 200);
        await SetPoints(holder.User, Security, 200);
        Assert.That(await RunOnServer(() => _exam.AdminPass(holder.User, EngineeringExam, "Test Admin")), Is.True);

        await SetPoints(PlayerUser, Engineering, 200);
        // One ready player counts for one job only, so each job has a holder of its own.
        var second = await MakeCrew(Passenger);
        var third = await MakeCrew(Passenger);
        await SetPoints(second.User, Security, 200);
        await SetPoints(third.User, Security, 200);
        Assert.That(await RunOnServer(() => _exam.AdminPass(second.User, SecurityExam, "Test Admin")), Is.True);

        await Decide((holder.User, new[] { ChiefEngineer }), (second.User, new[] { HeadOfSecurity }),
            (third.User, new[] { Warden }), (PlayerUser, new[] { ChiefEngineer }));
        await RunTicksSync(5);

        var examLine = Named("merits-lock-exam", EngineeringExam);
        var securityLine = Named("merits-lock-exam", SecurityExam);

        var (allowed, reason) = await ClientAllowed(ChiefEngineer);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(allowed, Is.False);
            Assert.That(reason, Is.EqualTo(examLine));
        }

        // No points and no exam: both lines.
        (allowed, reason) = await ClientAllowed(HeadOfSecurity);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(allowed, Is.False);
            Assert.That(reason, Does.EndWith("\n" + securityLine));
            Assert.That(reason, Does.Not.Contain(examLine));
            Assert.That(reason, Does.Contain("0 / 200"));
            Assert.That(reason, Does.Not.Contain("{"));
        }

        // A senior job never names the exam.
        (allowed, reason) = await ClientAllowed(Warden);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(allowed, Is.False);
            Assert.That(reason, Does.Contain("0 / 150"));
            Assert.That(reason, Does.Not.Contain(examLine).And.Not.Contain(securityLine));
        }

        // Nobody ready qualified for Quartermaster: open to everyone, without points and without the exam.
        await Server.WaitAssertion(() => Assert.That(Gate.IsOpen("Quartermaster"), Is.True));
        await Client.WaitAssertion(() =>
        {
            var ev = new MeritJobLockQueryEvent("Quartermaster");
            CEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            Assert.That(ev.Reason, Is.Null, "A job that is open to everyone must not be locked by the service record.");
        });

        // The command exam is not the engineering exam.
        await Pass(PlayerUser);
        // Being offered the command exam set the points to what Captain needs, which is less engineering.
        await SetPoints(PlayerUser, Engineering, 200);
        await RunTicksSync(5);
        Assert.That((await ClientAllowed(ChiefEngineer)).Reason, Is.EqualTo(examLine));

        await Pass(PlayerUser, EngineeringExam);
        using (Assert.EnterMultipleScope())
        {
            Assert.That((await ClientAllowed(ChiefEngineer)).Allowed, Is.True);

            // Nor is either of them the security exam.
            (allowed, reason) = await ClientAllowed(HeadOfSecurity);
            Assert.That(allowed, Is.False);
            Assert.That(reason, Does.EndWith("\n" + securityLine));
        }
    }

    [Test]
    [Description("The requests the exam tab sends: start, then hand in positions.")]
    public async Task ClientRoundTrip()
    {
        await Offer(PlayerUser);
        await RunTicksSync(5);

        List<MeritExamQuestion> received = null;
        MeritExamResultEvent result = null;
        string receivedExam = null;
        void OnQuestions(string exam, List<MeritExamQuestion> questions)
        {
            receivedExam = exam;
            received = questions;
        }

        void OnResult(MeritExamResultEvent ev) => result = ev;

        await Client.WaitPost(() =>
        {
            _clientMerits.ExamQuestions += OnQuestions;
            _clientMerits.ExamResult += OnResult;
            _clientMerits.StartExam(CommandExam);
        });
        await RunTicksSync(10);

        Assert.That(receivedExam, Is.EqualTo(CommandExam));
        Assert.That(received, Is.Not.Null, "The client got no questions.");
        Assert.That(received, Has.Count.EqualTo(Exam.QuestionsPerAttempt));

        // The key is on the server only: the open attempt as the server holds it.
        var open = await Start(PlayerUser);
        Assert.That(open.Questions.Select(q => q.Id), Is.EqualTo(received!.Select(q => q.Id)));
        Assert.That(open.Questions.Select(q => q.Order), Is.EqualTo(received.Select(q => q.Order)));

        // An incomplete hand-in is refused and the attempt stays.
        await Client.WaitPost(() => _clientMerits.SubmitExam(CommandExam, new byte[] { 0 }));
        await RunTicksSync(10);
        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Finished, Is.False);
        result = null;

        await Client.WaitPost(() => _clientMerits.SubmitExam(CommandExam, RightAnswers(open.Questions)));
        await RunTicksSync(10);

        await Client.WaitPost(() =>
        {
            _clientMerits.ExamQuestions -= OnQuestions;
            _clientMerits.ExamResult -= OnResult;
        });

        Assert.That(result, Is.Not.Null, "The client got no result.");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result!.Finished, Is.True);
            Assert.That(result.Passed, Is.True);
            Assert.That(result.Score, Is.EqualTo(Exam.QuestionsPerAttempt));
            Assert.That(result.Exam, Is.EqualTo(CommandExam));
            Assert.That(Data().Passed, Is.True);
            Assert.That(await Passed(PlayerUser), Is.True);
        }

        // A further start is refused, and the refusal reaches the client as a result that ended nothing.
        result = null;
        await Client.WaitPost(() =>
        {
            _clientMerits.ExamResult += OnResult;
            _clientMerits.StartExam(CommandExam);
        });
        await RunTicksSync(10);
        await Client.WaitPost(() => _clientMerits.ExamResult -= OnResult);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Finished, Is.False);
        Assert.That(result.Message, Is.EqualTo(Text("merits-exam-fail-passed")));
    }

    [Test]
    [Description("Every exam a job asks for is on the record from the start, with what is missing and a start button that cannot be pressed until the exam is on offer. The questions, four answers each, take the place of the page; the page comes back with the result and stays marked as passed.")]
    public async Task ExamTabShowsAttempt()
    {
        await RunTicksSync(5);

        StandingRecordControl control = null!;
        await Client.WaitAssertion(() =>
        {
            control = new StandingRecordControl();
            _ui.WindowRoot.AddChild(control);

            // Without the points for a job that needs an exam none is on offer. Owner decision: they are listed
            // all the same, each with its jobs, what is missing and a start button that is switched off.
            Assert.That(_clientMerits.State!.Exams.Select(data => data.Offered), Is.All.False);
            Assert.That(control.ExamBox.Visible, Is.True);

            // The list starts closed, and its heading says what is inside.
            Assert.That(control.ExamList.VisibleInTree, Is.False, "The list of exams is open.");
            Assert.That(control.ExamHeading.Title, Is.EqualTo(Heading(0)));
            control.ExamSection.BodyVisible = true;
            Assert.That(control.ExamList.VisibleInTree, Is.True, "The list of exams did not open.");
            Assert.That(control.ExamRows.Select(row => row.Exam), Is.EquivalentTo(AllExams));

            foreach (var row in control.ExamRows)
            {
                Assert.That(row.NameLabel.Text, Is.EqualTo(Name(row.Exam)));
                Assert.That(row.StartButton.Visible, Is.True, row.Exam);
                Assert.That(row.StartButton.Disabled, Is.True, row.Exam);
                Assert.That(row.StatusLabel.Text, Is.EqualTo(_cLoc.GetString("merits-exam-status-points")), row.Exam);
                Assert.That(row.MissingLabel.Visible, Is.True, row.Exam);
                Assert.That(row.MissingLabel.GetMessage(), Is.EqualTo(_clientMerits.ExamPointsMissing(row.Exam)), row.Exam);
                Assert.That(row.StartButton.ToolTip,
                    Is.EqualTo($"{row.StatusLabel.Text}\n{_clientMerits.ExamPointsMissing(row.Exam)}"),
                    row.Exam);
                Assert.That(row.NeedLabel.GetMessage(),
                    Is.EqualTo(_cLoc.GetString("merits-exam-status-need",
                        ("jobs", string.Join(", ", _clientMerits.ExamJobs(row.Exam))))),
                    row.Exam);
            }

            // Exactly what is missing, for the closest job of the exam.
            var command = _clientMerits.ExamPointsMissing(CommandExam);
            Assert.That(command, Does.Contain(_clientMerits.JobName(NanotrasenRepresentative)));
            Assert.That(command, Does.Contain($"{_clientMerits.DepartmentName(Command)} 0 / 150"));
            Assert.That(_clientMerits.ExamPointsMissing(CargoExam),
                Does.Contain($"{_clientMerits.DepartmentName(Cargo)} 0 / 100"));
            Assert.That(control.ExamScreen.Visible, Is.False);
            Assert.That(control.PageScroll.Visible, Is.True);
        });

        await Offer(PlayerUser);
        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            Assert.That(control.ExamBox.Visible, Is.True);
            Assert.That(control.ExamRows.Where(other => !other.StartButton.Disabled).Select(other => other.Exam),
                Is.EqualTo(new[] { CommandExam }));
            Assert.That(control.ExamHeading.Title, Is.EqualTo(Heading(1)));
            Assert.That(control.ExamList.VisibleInTree, Is.True, "News from the server closed the list.");

            var row = control.ExamRows.Single(other => other.Exam == CommandExam);
            Assert.That(row.NameLabel.Text, Is.EqualTo(Name(CommandExam)));
            Assert.That(row.StartButton.Visible, Is.True);
            Assert.That(row.StartButton.ToolTip, Is.Null);
            Assert.That(row.MissingLabel.Visible, Is.False);
            Assert.That(row.StatusLabel.Text, Is.EqualTo(_cLoc.GetString("merits-exam-status-ready")));
            Assert.That(row.IntroLabel.Visible, Is.True);
            Assert.That(row.IntroLabel.GetMessage(),
                Is.EqualTo(_cLoc.GetString("merits-exam-intro",
                    ("questions", Data().Questions),
                    ("pass", Data().PassMark))));
            Assert.That(row.NeedLabel.GetMessage(),
                Is.EqualTo(_cLoc.GetString("merits-exam-status-need",
                    ("jobs", string.Join(", ", _clientMerits.ExamJobs(CommandExam))))));
            Assert.That(_clientMerits.ExamJobs(CommandExam),
                Is.EquivalentTo(new[] { Captain, HeadOfPersonnel, StationAi, NanotrasenRepresentative }.Select(job => _clientMerits.JobName(job))));
            Assert.That(control.ExamRunning, Is.False);
            Assert.That(control.ExamScreen.Visible, Is.False);

            _clientMerits.StartExam(row.Exam);
        });
        await RunTicksSync(10);

        var open = await Start(PlayerUser);

        try
        {
            await Client.WaitAssertion(() =>
            {
                var container = control.ExamQuestionContainer;
                var submit = control.ExamSubmitButton;

                // The question screen takes the place of the page.
                Assert.That(control.ExamRunning, Is.True);
                Assert.That(control.ExamScreenTitle.Text, Is.EqualTo(Name(CommandExam)));
                Assert.That(control.ExamScreen.Visible, Is.True);
                Assert.That(control.PageScroll.Visible, Is.False);
                Assert.That(container.ChildCount, Is.EqualTo(open.Questions.Count));
                Assert.That(container.GetChild(0).ChildCount, Is.EqualTo(1 + MeritExamPrototype.Answers));
                Assert.That(submit.Visible, Is.True);
                Assert.That(submit.Disabled, Is.True, "Nothing is answered yet.");
                Assert.That(control.ExamScreenResultLabel.Visible, Is.False);

                _clientMerits.SubmitExam(CommandExam, RightAnswers(open.Questions));
            });
            await RunTicksSync(10);

            await Client.WaitAssertion(() =>
            {
                // Back on the page, with the result; the entry point stays, marked as passed.
                Assert.That(control.ExamRunning, Is.False);
                Assert.That(control.ExamScreen.Visible, Is.False);
                Assert.That(control.PageScroll.Visible, Is.True);
                Assert.That(control.ExamBox.Visible, Is.True);
                var row = control.ExamRows.Single(other => other.Exam == CommandExam);
                Assert.That(row.StartButton.Visible, Is.False);
                Assert.That(row.IntroLabel.Visible, Is.False);
                Assert.That(control.ExamResultLabel.Visible, Is.True);
                Assert.That(row.StatusLabel.Text, Is.EqualTo(_cLoc.GetString("merits-exam-status-passed")));
                Assert.That(control.ExamQuestionContainer.ChildCount, Is.Zero);
            });

            // The points go, the pass stays: so does the entry point.
            foreach (var department in Departments)
            {
                await SetPoints(PlayerUser, department, 0);
            }
            await RunTicksSync(5);
            await Client.WaitAssertion(() =>
            {
                Assert.That(Data().Passed, Is.True);
                Assert.That(control.ExamBox.Visible, Is.True);
                Assert.That(control.ExamRows.Single(other => other.Exam == CommandExam).StartButton.Visible, Is.False);
                Assert.That(control.ExamRows.Where(other => other.Exam != CommandExam).Select(other => other.StartButton.Disabled),
                    Is.All.True);
            });
        }
        finally
        {
            await Client.WaitPost(() => _ui.WindowRoot.RemoveChild(control));
        }
    }

    [Test]
    [Description("merits_exam passes a player, with or without the points, or clears their exam record.")]
    public async Task AdminPassAndReset()
    {
        var name = ServerSession!.Name;

        // A fail first, so that the reset has something to clear besides the pass.
        var (_, questions, _) = await Start(PlayerUser);
        var (accepted, _) = await Submit(PlayerUser, WrongAnswers(questions));
        Assert.That(accepted, Is.True);

        var shell = await Run("merits_exam", name, "pass");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Does.Contain(Named("cmd-merits-exam-passed")));
        Assert.That(await Passed(PlayerUser), Is.True);

        var record = await Record(PlayerUser);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(record!.Passed, Is.True);
            Assert.That(record.PassedNote, Is.EqualTo(MeritExamSystem.AdminNote));
            Assert.That(record.Attempts, Is.EqualTo(2));
            Assert.That(Data().Passed, Is.True);
        }

        // A second pass writes nothing.
        shell = await Run("merits_exam", name, "pass");
        Assert.That(shell.Lines, Does.Contain(Named("cmd-merits-exam-already")));
        Assert.That(await Attempts(PlayerUser), Is.EqualTo(2));

        // merits_show says how the exam stands.
        shell = await Run("merits_show", name);
        Assert.That(shell.Lines, Does.Contain($"{Name(CommandExam)}: passed ({MeritExamSystem.AdminNote}), 2 attempts"));

        shell = await Run("merits_exam", name, "reset");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Does.Contain(Named("cmd-merits-exam-reset")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Record(PlayerUser), Is.Null);
            Assert.That(await Passed(PlayerUser), Is.False);
            Assert.That(Data().Passed, Is.False);
            Assert.That(Data().RetrySeconds, Is.Zero, "A cleared fail has no wait.");
        }

        shell = await Run("merits_exam", name, "reset");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Does.Contain(Named("cmd-merits-exam-reset-none")));

        // At once: the cleared fail no longer blocks.
        await Pass(PlayerUser);
        Assert.That(await Passed(PlayerUser), Is.True);

        shell = await Run("merits_exam", name, "fail");
        Assert.That(shell.Errors, Is.EqualTo(new[] { Text("cmd-merits-exam-bad-action") }));

        shell = await Run("merits_exam", name);
        Assert.That(shell.Errors, Has.Count.EqualTo(1));
    }

    [Test]
    [Description("An account the database does not know is told that its result could not be stored.")]
    public async Task NoPlayerRowIsTold()
    {
        var stranger = new NetUserId(Guid.NewGuid());

        var unknown = await Start(stranger, offer: false, exam: CargoExam);
        Assert.That(unknown.Started, Is.False);
        Assert.That(unknown.Message, Is.EqualTo(Text("merits-exam-fail-loading")));

        // Connected and with the points, but without a player row: nothing can be stored for it.
        await Server.WaitPost(() => Manager.LoadEmptyForTest(stranger, new Dictionary<string, int> { [Cargo] = 100 }));

        var (started, questions, message) = await Start(stranger, offer: false, exam: CargoExam);
        Assert.That(started, Is.True, message);

        var (accepted, result) = await Submit(stranger, RightAnswers(questions), CargoExam);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(accepted, Is.True);
            Assert.That(result.Passed, Is.False);
            Assert.That(result.Message, Is.EqualTo(Text("merits-exam-fail-storage")));
            Assert.That(await Attempts(stranger, CargoExam), Is.Zero);
            Assert.That(await Passed(stranger, CargoExam), Is.False);
        }

        // Nothing stands in the way of sitting it again.
        var again = await Start(stranger, offer: false, exam: CargoExam);
        Assert.That(again.Started, Is.True, again.Message);
    }

    [Test]
    [Description("With the feature switched off there is no exam to sit.")]
    public async Task DisabledFeatureRefuses()
    {
        await OverrideCVar(Side.Server, MeritCVars.Enabled, false);

        var refused = await Start(PlayerUser);
        Assert.That(refused.Started, Is.False);
        Assert.That(refused.Message, Is.EqualTo(Text("merits-issue-fail-disabled")));
    }

    [Test]
    [Description("An attempt opened before the feature was switched off cannot be handed in, and is still there afterwards.")]
    public async Task DisabledFeatureRefusesHandIn()
    {
        var (started, questions, message) = await Start(PlayerUser);
        Assert.That(started, Is.True, message);

        await OverrideCVar(Side.Server, MeritCVars.Enabled, false);

        var (accepted, result) = await Submit(PlayerUser, RightAnswers(questions));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(accepted, Is.False);
            Assert.That(result.Finished, Is.False);
            Assert.That(result.Message, Is.EqualTo(Text("merits-issue-fail-disabled")));
            Assert.That(await Attempts(PlayerUser), Is.Zero);
            Assert.That(await Passed(PlayerUser), Is.False);
        }

        await Server.WaitAssertion(() => Assert.That(_exam.HasOpenAttempt(PlayerUser, CommandExam), Is.True));

        await OverrideCVar(Side.Server, MeritCVars.Enabled, true);

        var again = await Start(PlayerUser);
        Assert.That(again.Questions, Is.SameAs(questions));

        (accepted, result) = await Submit(PlayerUser, RightAnswers(questions));
        Assert.That(accepted, Is.True, result.Message);
        Assert.That(result.Passed, Is.True);
    }

    [Test]
    [Description("merits_exam works on an account that is not connected.")]
    public async Task AdminPassAndResetOffline()
    {
        var gone = await MakeCrew(Passenger);
        var name = gone.Session.Name;

        await Server.RemoveDummySession(gone.Session);
        await RunTicksSync(5);
        await Server.WaitAssertion(() => Assert.That(Manager.IsLoaded(gone.User), Is.False, "The account is still connected."));

        var shell = await Run("merits_exam", name, "pass");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Does.Contain(Named("cmd-merits-exam-passed")));

        var record = await Record(gone.User);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(record, Is.Not.Null);
            Assert.That(record!.Passed, Is.True, "An admin's pass needs no points.");
            Assert.That(record.PassedNote, Is.EqualTo(MeritExamSystem.AdminNote));
            Assert.That(await Rows(gone.User), Is.Empty, "An exam result is no history entry.");
        }

        shell = await Run("merits_exam", name, "pass");
        Assert.That(shell.Lines, Does.Contain(Named("cmd-merits-exam-already")));
        Assert.That(await Attempts(gone.User), Is.EqualTo(1));

        shell = await Run("merits_exam", name, "reset");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Does.Contain(Named("cmd-merits-exam-reset")));
        Assert.That(await Record(gone.User), Is.Null);
    }

    #region One exam per job

    [Test]
    [Description("Each department head needs exactly their own department's exam; the Captain, the Head of Personnel, the station AI and the Nanotrasen Representative the command exam. No pass counts for another exam.")]
    public async Task EachJobNeedsExactlyItsOwnExam()
    {
        foreach (var department in Departments)
        {
            await SetPoints(PlayerUser, department, 230);
        }

        var needs = new Dictionary<string, string[]>
        {
            [CommandExam] = new[] { Captain, HeadOfPersonnel, StationAi, NanotrasenRepresentative },
            ["Security"] = new[] { HeadOfSecurity },
            ["Engineering"] = new[] { ChiefEngineer },
            ["Medical"] = new[] { ChiefMedicalOfficer },
            ["Science"] = new[] { ResearchDirector },
            ["Cargo"] = new[] { Quartermaster },
        };

        foreach (var (exam, jobs) in needs)
        {
            Assert.That(await RunOnServer(() => _exam.AdminPass(PlayerUser, exam, "Test Admin")), Is.True);

            await Server.WaitAssertion(() =>
            {
                var qualified = Gate.Gates
                    .Where(gate => gate.Exam != null && Gate.Qualifies(PlayerUser, gate))
                    .Select(gate => gate.Job.Id);
                Assert.That(qualified, Is.EquivalentTo(jobs), $"With only the {exam} exam passed.");

                // The jobs without an exam stay points only.
                Assert.That(Gate.Gates.Where(gate => gate.Exam == null).Select(gate => Gate.Qualifies(PlayerUser, gate)),
                    Is.All.True);
            });

            Assert.That(await RunOnServer(() => _exam.AdminReset(PlayerUser, exam)), Is.True);
        }
    }

    [Test]
    [Description("Each exam is offered from the points of the jobs that need that exam, and of no other job.")]
    public async Task EachExamIsOfferedByItsOwnJobs()
    {
        foreach (var exam in AllExams)
        {
            foreach (var department in Departments)
            {
                await SetPoints(PlayerUser, department, 0);
            }

            await GivePointsFor(PlayerUser, JobFor(exam));
            await RunTicksSync(5);

            Assert.That(_clientMerits.State!.Exams.Where(data => data.Offered).Select(data => data.Exam),
                Is.EqualTo(new[] { exam }),
                $"With the points of {JobFor(exam)}.");

            foreach (var other in AllExams.Where(other => other != exam))
            {
                var refused = await Start(PlayerUser, offer: false, exam: other);
                Assert.That(refused.Started, Is.False, $"{other} with the points of {JobFor(exam)}");
                Assert.That(refused.Message, Is.EqualTo(Named("merits-exam-fail-points", other)));
            }
        }
    }

    [Test]
    [Description("Attempts, fails and the wait after a fail are kept per exam.")]
    public async Task WaitAndAttemptsArePerExam()
    {
        var security = await Start(PlayerUser, exam: SecurityExam);
        Assert.That(security.Started, Is.True, security.Message);
        var (accepted, result) = await Submit(PlayerUser, WrongAnswers(security.Questions), SecurityExam);
        Assert.That(accepted, Is.True, result.Message);
        Assert.That(result.Message, Is.EqualTo(SLoc.GetString("merits-exam-failed",
            ("exam", Name(SecurityExam)), ("score", 0), ("total", security.Questions.Count), ("minutes", 30))));

        var refused = await Start(PlayerUser, exam: SecurityExam);
        Assert.That(refused.Started, Is.False);
        Assert.That(refused.Message, Is.EqualTo(SLoc.GetString("merits-exam-fail-wait", ("minutes", 30))));

        // The wait holds no other exam back.
        await Pass(PlayerUser, EngineeringExam);
        await RunTicksSync(5);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Data(SecurityExam).RetrySeconds, Is.InRange(29 * 60, 30 * 60));
            Assert.That(Data(EngineeringExam).RetrySeconds, Is.Zero);
            Assert.That(Data(CommandExam).RetrySeconds, Is.Zero);
            Assert.That(_clientMerits.ExamRetryMinutes(SecurityExam), Is.EqualTo(30));
            Assert.That(_clientMerits.ExamRetryMinutes(EngineeringExam), Is.Zero);
            Assert.That(await Attempts(PlayerUser, SecurityExam), Is.EqualTo(1));
            Assert.That(await Attempts(PlayerUser, EngineeringExam), Is.EqualTo(1));
            Assert.That(await Attempts(PlayerUser), Is.Zero);
            Assert.That(await Passed(PlayerUser, EngineeringExam), Is.True);
            Assert.That(await Passed(PlayerUser, SecurityExam), Is.False);
            Assert.That(await Passed(PlayerUser), Is.False);
        }
    }

    [Test]
    [Description("Two exams can be open at once; each is handed in by itself.")]
    public async Task TwoOpenAttempts()
    {
        var security = await Start(PlayerUser, exam: SecurityExam);
        var engineering = await Start(PlayerUser, exam: EngineeringExam);
        Assert.That(security.Started, Is.True, security.Message);
        Assert.That(engineering.Started, Is.True, engineering.Message);

        var again = await Start(PlayerUser, offer: false, exam: SecurityExam);
        Assert.That(again.Questions, Is.SameAs(security.Questions));

        var (accepted, result) = await Submit(PlayerUser, RightAnswers(engineering.Questions), EngineeringExam);
        Assert.That(accepted, Is.True, result.Message);
        Assert.That(result.Exam, Is.EqualTo(EngineeringExam));
        Assert.That(result.Passed, Is.True);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_exam.HasOpenAttempt(PlayerUser, SecurityExam), Is.True);
            Assert.That(_exam.HasOpenAttempt(PlayerUser, EngineeringExam), Is.False);
        });

        (accepted, result) = await Submit(PlayerUser, RightAnswers(security.Questions), SecurityExam);
        Assert.That(accepted, Is.True, result.Message);
        Assert.That(result.Passed, Is.True);
    }

    [Test]
    [Description("merits_exam means the command exam unless one is named, and touches no other exam.")]
    public async Task CommandsTakeAnExam()
    {
        var name = ServerSession!.Name;

        var shell = await Run("merits_exam", name, "pass", "security");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Does.Contain(Named("cmd-merits-exam-passed", SecurityExam)));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Passed(PlayerUser, SecurityExam), Is.True);
            Assert.That(await Passed(PlayerUser), Is.False);
        }

        shell = await Run("merits_exam", name, "pass");
        Assert.That(shell.Lines, Does.Contain(Named("cmd-merits-exam-passed")));

        shell = await Run("merits_exam", name, "reset", SecurityExam);
        Assert.That(shell.Lines, Does.Contain(Named("cmd-merits-exam-reset", SecurityExam)));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Passed(PlayerUser, SecurityExam), Is.False);
            Assert.That(await Passed(PlayerUser), Is.True);
        }

        shell = await Run("merits_exam", name, "pass", "Nonsense");
        Assert.That(shell.Errors, Is.EqualTo(new[]
        {
            SLoc.GetString("cmd-merits-exam-bad-exam",
                ("exam", "Nonsense"),
                ("exams", "Cargo, Default, Engineering, Medical, Science, Security")),
        }));

        shell = await Run("merits_exam", name, "pass", SecurityExam, "extra");
        Assert.That(shell.Errors, Has.Count.EqualTo(1));
        Assert.That(await Passed(PlayerUser, SecurityExam), Is.False);
    }

    [Test]
    [Description("The exam tab lists every exam, each with its own name, jobs and attempt; those on offer can be started, and one that was failed shows the wait.")]
    public async Task ExamTabListsEachExam()
    {
        await Offer(PlayerUser, SecurityExam);
        await Offer(PlayerUser, EngineeringExam);
        await RunTicksSync(5);

        StandingRecordControl control = null!;
        await Client.WaitAssertion(() =>
        {
            control = new StandingRecordControl();
            _ui.WindowRoot.AddChild(control);
        });
        await RunTicksSync(5);

        try
        {
            await Client.WaitAssertion(() =>
            {
                Assert.That(control.ExamRows.Select(row => row.Exam), Is.EquivalentTo(AllExams));

                var open = control.ExamRows.Where(row => !row.StartButton.Disabled).ToList();
                Assert.That(open.Select(row => row.Exam), Is.EqualTo(new[] { SecurityExam, EngineeringExam }));
                Assert.That(open.Select(row => row.NameLabel.Text),
                    Is.EqualTo(new[] { Name(SecurityExam), Name(EngineeringExam) }));
                Assert.That(control.ExamRows.Select(row => row.StartButton.Visible), Is.All.True);
                Assert.That(open[0].NeedLabel.GetMessage(),
                    Is.EqualTo(_cLoc.GetString("merits-exam-status-need", ("jobs", _clientMerits.JobName(HeadOfSecurity)))));

                _clientMerits.StartExam(EngineeringExam);
            });
            await RunTicksSync(10);

            await Client.WaitAssertion(() =>
            {
                Assert.That(control.ExamRunning, Is.True);
                Assert.That(control.ExamScreenTitle.Text, Is.EqualTo(Name(EngineeringExam)));
            });

            // A failed exam: the wait is shown and the button stays, switched off with the same reason.
            var attempt = await Start(PlayerUser, offer: false, exam: SecurityExam);
            Assert.That(attempt.Started, Is.True, attempt.Message);
            Assert.That((await Submit(PlayerUser, WrongAnswers(attempt.Questions), SecurityExam)).Accepted, Is.True);
            await RunTicksSync(5);

            await Client.WaitAssertion(() =>
            {
                var row = control.ExamRows.Single(other => other.Exam == SecurityExam);
                var minutes = _clientMerits.ExamRetryMinutes(SecurityExam);
                Assert.That(minutes, Is.GreaterThan(0));
                Assert.That(row.StatusLabel.Text, Is.EqualTo(_cLoc.GetString("merits-exam-status-wait", ("minutes", row.MinutesShown))));
                Assert.That(row.MinutesShown, Is.EqualTo(minutes));
                Assert.That(row.StartButton.Visible, Is.True);
                Assert.That(row.StartButton.Disabled, Is.True);
                Assert.That(row.StartButton.ToolTip, Is.EqualTo(row.StatusLabel.Text));
                Assert.That(row.MissingLabel.Visible, Is.False);
            });

            // Short of points as well: the row and the tooltip say both.
            await SetPoints(PlayerUser, Security, 150);
            await RunTicksSync(5);

            await Client.WaitAssertion(() =>
            {
                var row = control.ExamRows.Single(other => other.Exam == SecurityExam);
                var missing = _clientMerits.ExamPointsMissing(SecurityExam);
                Assert.That(missing, Does.Contain("150 / 200"));
                Assert.That(row.MinutesShown, Is.GreaterThan(0));
                Assert.That(row.StatusLabel.Text,
                    Is.EqualTo(_cLoc.GetString("merits-exam-status-wait-points", ("minutes", row.MinutesShown))));
                Assert.That(row.MissingLabel.Visible, Is.True);
                Assert.That(row.MissingLabel.GetMessage(), Is.EqualTo(missing));
                Assert.That(row.StartButton.Disabled, Is.True);
                Assert.That(row.StartButton.ToolTip, Is.EqualTo($"{row.StatusLabel.Text}\n{missing}"));
            });
        }
        finally
        {
            await Client.WaitPost(() => _ui.WindowRoot.RemoveChild(control));
        }
    }

    #endregion

    #region Edited exam files

    private static string ExamYaml(string exam, int questions, int perAttempt, int passMark, string text = "Question")
    {
        var yaml = new StringBuilder();
        yaml.Append($"- type: meritExam\n  id: {exam}\n  name: Edited exam\n");
        yaml.Append($"  questionsPerAttempt: {perAttempt}\n  passMark: {passMark}\n  questions:");
        yaml.Append(questions == 0 ? " []\n" : "\n");

        for (var i = 0; i < questions; i++)
        {
            yaml.Append($"  - id: edited{i}\n    question: '{text} {i}'\n    right: '{text} right'\n");
            yaml.Append($"    wrong: [ '{text} one', '{text} two', '{text} three' ]\n");
        }

        return yaml.ToString();
    }

    /// <summary>
    /// Changes an exam on the server as a prototype reload does.
    /// </summary>
    private async Task Reload(string yaml)
    {
        await Server.WaitPost(() =>
        {
            var changed = new Dictionary<Type, HashSet<string>>();
            SProtoMan.LoadString(yaml, true, changed);
            SProtoMan.ReloadPrototypes(changed);
        });
        await RunTicksSync(5);
    }

    [Test]
    [PairConfig(nameof(PsOwnServer))]
    [Description("An attempt that is open when its questions are removed from the file is still shown and marked.")]
    public async Task RemovedQuestionsKeepTheOpenAttempt()
    {
        var (started, questions, message) = await Start(PlayerUser);
        Assert.That(started, Is.True, message);

        await Reload(ExamYaml(CommandExam, 12, 10, 8));

        var open = await Start(PlayerUser);
        Assert.That(open.Started, Is.True, open.Message);
        Assert.That(open.Questions, Is.SameAs(questions));

        var (accepted, result) = await Submit(PlayerUser, RightAnswers(questions));
        Assert.That(accepted, Is.True, result.Message);
        Assert.That(result.Passed, Is.True);
    }

    [Test]
    [PairConfig(nameof(PsOwnServer))]
    [Description("With fewer questions than an attempt asks for, all are asked and the pass mark is held to their number.")]
    public async Task TooFewQuestions()
    {
        await Reload(ExamYaml(CommandExam, 3, 10, 8));
        await Offer(PlayerUser);
        await RunTicksSync(5);

        await Server.WaitAssertion(() => Assert.That(Exam.Problems(), Is.EqualTo(new[]
        {
            "Exam 'Default': questionsPerAttempt is 10 but only 3 questions can be asked.",
            "Exam 'Default': passMark is 8 but an attempt has only 3 questions.",
        })));
        Assert.That((Data().Questions, Data().PassMark), Is.EqualTo((3, 3)));

        var (started, questions, message) = await Start(PlayerUser);
        Assert.That(started, Is.True, message);
        Assert.That(questions, Has.Count.EqualTo(3));

        var (_, result) = await Submit(PlayerUser, Answers(questions, 2));
        Assert.That(result.Passed, Is.False);

        await OverrideCVar(Side.Server, MeritCVars.ExamRetryMinutes, 0);
        await Pass(PlayerUser);
    }

    [Test]
    [PairConfig(nameof(PsOwnServer))]
    [Description("A pass mark above the number of questions asked means all of them.")]
    public async Task PassMarkTooHigh()
    {
        await Reload(ExamYaml(CommandExam, 10, 10, 15));
        await Offer(PlayerUser);
        await RunTicksSync(5);

        await Server.WaitAssertion(() => Assert.That(Exam.Problems(), Is.EqualTo(new[]
        {
            "Exam 'Default': passMark is 15 but an attempt has only 10 questions.",
        })));
        Assert.That(Data().PassMark, Is.EqualTo(10));

        var (started, questions, message) = await Start(PlayerUser);
        Assert.That(started, Is.True, message);
        var (_, result) = await Submit(PlayerUser, Answers(questions, 9));
        Assert.That(result.Passed, Is.False);

        await OverrideCVar(Side.Server, MeritCVars.ExamRetryMinutes, 0);
        await Pass(PlayerUser);
    }

    [Test]
    [PairConfig(nameof(PsOwnServer))]
    [Description("An exam without any question cannot be sat, and no job asks for it; the other exams are still asked for.")]
    public async Task ExamWithoutQuestions()
    {
        await Reload(ExamYaml(CommandExam, 0, 10, 8));
        await GivePointsFor(PlayerUser, Captain);

        var refused = await Start(PlayerUser);
        Assert.That(refused.Started, Is.False);
        Assert.That(refused.Message, Is.EqualTo(Named("merits-exam-fail-empty")));

        await Server.WaitAssertion(() =>
        {
            Assert.That(Gate.TryGetGate(Captain, out var captain), Is.True);
            Assert.That(Gate.NeedsExam(captain), Is.False);
            Assert.That(Gate.Qualifies(PlayerUser, captain), Is.True);

            Assert.That(Gate.TryGetGate(HeadOfSecurity, out var security), Is.True);
            Assert.That(Gate.NeedsExam(security), Is.True);
        });
    }

    [Test]
    [PairConfig(nameof(PsOwnServer))]
    [Description("A line left empty in an exam file costs that question only, never the whole exam.")]
    public async Task AnEmptyLineLosesOneQuestionOnly()
    {
        await Reload("""
            - type: meritExam
              id: TestEmptyLineExam
              name: Empty line exam
              questionsPerAttempt: 1
              passMark: 1
              questions:
              - id: good
                question: "A question"
                right: "Yes"
                wrong: [ "No", "Maybe", "Later" ]
              - id: empty
                question:
                right: "Yes"
                wrong: [ "No", "Maybe", "Later" ]
              -
            """);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SProtoMan.TryIndex<MeritExamPrototype>(EmptyLineExam, out var exam), "the exam still loads");
            Assert.That(exam!.Usable().Select(entry => entry.Id), Is.EqualTo(new[] { "good" }));
            Assert.That(exam.Problems(), Has.Count.EqualTo(2));
        });
    }

    [Test]
    [PairConfig(nameof(PsOwnServer))]
    [Description("The YAML linter's check reports a question that cannot be asked, naming it; the game leaves it out.")]
    public async Task BadQuestionsAreReported()
    {
        const string yaml = """
            - type: meritExam
              id: TestBadExam
              name: Bad exam
              questionsPerAttempt: 1
              passMark: 1
              questions:
              - id: good
                question: "A question"
                right: "Yes"
                wrong: [ "No", "Maybe", "Later" ]
              - id: short
                question: "A question"
                right: "Yes"
                wrong: [ "No", "Maybe" ]
              - id: same
                question: "A question"
                right: "Yes"
                wrong: [ "Yes", "Maybe", "Later" ]
              - id: good
                question: "Another question"
                right: "Yes"
                wrong: [ "No", "Maybe", "Later" ]
            """;

        await Server.WaitAssertion(() =>
        {
            var root = (SequenceDataNode) DataNodeParser.ParseYamlStream(new StringReader(yaml)).Single().Root;
            var node = (MappingDataNode) root[0];
            node.Remove("type");

            var errors = _serialization.ValidateNode<MeritExamPrototype>(node)
                .GetErrors()
                .Select(error => error.ErrorReason);

            Assert.That(errors, Is.EqualTo(new[]
            {
                "Exam question 'short': it needs exactly 3 wrong answers and has 2.",
                "Exam question 'same': two of its answers are the same.",
                "Exam question 'good': another question has the same id.",
            }));
        });

        await Reload(yaml);
        await Server.WaitAssertion(() =>
        {
            var exam = SProtoMan.Index<MeritExamPrototype>(BadExam);
            Assert.That(exam.Usable().Select(entry => entry.Question), Is.EqualTo(new[] { "A question" }));
            Assert.That(exam.Problems(), Has.Count.EqualTo(3));
        });
    }

    [Test]
    [PairConfig(nameof(PsOwnServer))]
    [Description("Markup characters in a question or an answer are shown as written and do not break the window.")]
    public async Task MarkupInQuestionsIsPlainText()
    {
        const string text = "[color=red]red[/bold] \\ [";
        await Reload(ExamYaml(CommandExam, 10, 10, 8, text));
        await Offer(PlayerUser);
        await RunTicksSync(5);

        StandingRecordControl control = null!;
        await Client.WaitAssertion(() =>
        {
            control = new StandingRecordControl();
            _ui.WindowRoot.AddChild(control);
            _clientMerits.StartExam(CommandExam);
        });
        await RunTicksSync(10);

        try
        {
            await Client.WaitAssertion(() =>
            {
                Assert.That(control.ExamRunning, Is.True);
                Assert.That(control.ExamQuestionContainer.ChildCount, Is.EqualTo(10));

                var box = control.ExamQuestionContainer.GetChild(0);
                var title = (RichTextLabel) box.GetChild(0);
                var answer = (RichTextLabel) box.GetChild(1).GetChild(1);

                // GetMessage gives the markup, in which plain text is escaped.
                Assert.That(title.GetMessage(), Does.Contain(FormattedMessage.EscapeText(text)));
                Assert.That(answer.GetMessage(), Does.StartWith(FormattedMessage.EscapeText(text)));
            });
        }
        finally
        {
            await Client.WaitPost(() => _ui.WindowRoot.RemoveChild(control));
        }
    }

    #endregion
}
