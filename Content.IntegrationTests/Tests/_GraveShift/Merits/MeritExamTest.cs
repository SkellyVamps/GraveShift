// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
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

    private MeritExamPrototype Exam => SProtoMan.Index(MeritMath.Exam);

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
    /// The job with the lowest threshold among those that need the exam: its points are what makes the exam
    /// available.
    /// </summary>
    private const string CheapestExamJob = "Quartermaster";

    /// <summary>
    /// Gives an account the points from which the exam is offered, unless it has them.
    /// </summary>
    private async Task Offer(NetUserId user)
    {
        var offered = false;
        await Server.WaitPost(() => offered = _exam.IsOffered(user));
        if (!offered)
            await GivePointsFor(user, CheapestExamJob);
    }

    /// <summary>
    /// The exam record of an account as the database has it. Null when it never handed in.
    /// </summary>
    private Task<StandingExam> Record(NetUserId user)
    {
        return RunOnServer(() => Db.GetStandingExamAsync(user));
    }

    /// <summary>
    /// How many attempts an account has handed in.
    /// </summary>
    private async Task<int> Attempts(NetUserId user)
    {
        return (await Record(user))?.Attempts ?? 0;
    }

    /// <summary>
    /// Asks for an attempt.
    /// </summary>
    /// <param name="offer">
    /// Whether to give the account the points from which the exam is offered first. Every test but the one
    /// about that rule wants an attempt, not the rule.
    /// </param>
    private async Task<(bool Started, List<MeritExamQuestion> Questions, string Message)> Start(NetUserId user, bool offer = true)
    {
        if (offer)
            await Offer(user);


        var started = false;
        List<MeritExamQuestion> questions = null!;
        var message = string.Empty;
        await Server.WaitPost(() => started = _exam.TryStart(user, out questions, out message));
        return (started, questions, message);
    }

    private async Task<(bool Accepted, MeritExamResultEvent Result)> Submit(NetUserId user, byte[] chosen)
    {
        var accepted = false;
        Task<MeritExamResultEvent> task = null!;
        await Server.WaitPost(() => accepted = _exam.TrySubmit(user, chosen, out task));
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

    private async Task<MeritExamResultEvent> Pass(NetUserId user)
    {
        var (started, questions, message) = await Start(user);
        Assert.That(started, Is.True, message);

        var (accepted, result) = await Submit(user, RightAnswers(questions));
        Assert.That(accepted, Is.True, result.Message);
        Assert.That(result.Passed, Is.True, result.Message);
        return result;
    }

    private async Task<bool> Passed(NetUserId user)
    {
        var passed = false;
        await Server.WaitPost(() => passed = Manager.HasPassedExam(user));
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
            Assert.That(questions.Select(question => question.Id), Is.SubsetOf(exam.Questions));

            foreach (var question in questions)
            {
                Assert.That(question.Order, Is.EquivalentTo(new byte[] { 1, 2, 3, 4 }), question.Id);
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
            Assert.That(result.Message, Is.EqualTo(SLoc.GetString("merits-exam-passed", ("score", total), ("total", total))));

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
            Assert.That(state!.Exam.Passed, Is.True);
            Assert.That(state.Exam.Required, Is.True);
            Assert.That(state.Exam.RetrySeconds, Is.Zero);
            Assert.That(state.Exam.Questions, Is.EqualTo(total));
            Assert.That(state.Exam.PassMark, Is.EqualTo(Exam.PassMark));
            Assert.That(state.Exam.Offered, Is.True);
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

            Assert.That(_clientMerits.State!.Exam.Passed, Is.False);
            Assert.That(_clientMerits.State.Exam.RetrySeconds, Is.InRange(29 * 60, 30 * 60));
        }

        var refused = await Start(PlayerUser);
        Assert.That(refused.Started, Is.False);
        Assert.That(refused.Message, Is.EqualTo(SLoc.GetString("merits-exam-fail-wait", ("minutes", 30))));

        await OverrideCVar(Side.Server, MeritCVars.ExamRetryMinutes, 0);
        await RunTicksSync(5);
        Assert.That(_clientMerits.State!.Exam.RetrySeconds, Is.Zero);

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

                Assert.That(_exam.TrySubmit(PlayerUser, WrongAnswers(questions), out first), Is.True);
                Assert.That(first.IsCompleted, Is.False, "The write was not held open, so this test proves nothing.");

                // In the same tick, as a modified client would send it.
                Assert.That(_exam.TryStart(PlayerUser, out var again, out var refusal), Is.False);
                Assert.That(refusal, Is.EqualTo(SLoc.GetString("merits-exam-fail-loading")));
                Assert.That(again, Is.Empty);
                Assert.That(_exam.HasOpenAttempt(PlayerUser), Is.False);

                Assert.That(_exam.TrySubmit(PlayerUser, RightAnswers(questions), out var second), Is.False);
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
        Assert.That(await RunOnServer(() => Manager.RecordExam(PlayerUser, false, "0/10")), Is.Not.Null);

        var (accepted, result) = await Submit(PlayerUser, RightAnswers(questions));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(accepted, Is.False);
            Assert.That(result.Finished, Is.False);
            Assert.That(result.Message, Is.EqualTo(SLoc.GetString("merits-exam-fail-wait", ("minutes", 30))));
            Assert.That(await Attempts(PlayerUser), Is.EqualTo(1));
        }

        await Server.WaitAssertion(() => Assert.That(_exam.HasOpenAttempt(PlayerUser), Is.True));

        // And a pass.
        Assert.That(await RunOnServer(() => Manager.RecordExam(PlayerUser, true, "test")), Is.Not.Null);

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
        await Server.WaitAssertion(() => Assert.That(_exam.HasOpenAttempt(PlayerUser), Is.True));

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
            Assert.That(refused.Message, Is.EqualTo(Text("merits-exam-fail-points")));
            Assert.That(_clientMerits.State!.Exam.Offered, Is.False);
            Assert.That(_clientMerits.State.Exam.Required, Is.True);
        }

        // The points for a job that needs no exam do not offer it.
        await GivePointsFor(PlayerUser, Warden);
        refused = await Start(PlayerUser, offer: false);
        Assert.That(refused.Started, Is.False);
        Assert.That(refused.Message, Is.EqualTo(Text("merits-exam-fail-points")));

        // One point short of the cheapest command job.
        await SetPoints(PlayerUser, Cargo, 99);
        Assert.That((await Start(PlayerUser, offer: false)).Started, Is.False);

        await SetPoints(PlayerUser, Cargo, 100);
        await RunTicksSync(5);
        Assert.That(_clientMerits.State!.Exam.Offered, Is.True);

        var (started, questions, message) = await Start(PlayerUser, offer: false);
        Assert.That(started, Is.True, message);

        // An attempt that is open may be finished, whatever happens to the points meanwhile.
        await SetPoints(PlayerUser, Cargo, 0);
        var open = await Start(PlayerUser, offer: false);
        Assert.That(open.Started, Is.True, open.Message);
        Assert.That(open.Questions, Is.SameAs(questions));

        var (accepted, result) = await Submit(PlayerUser, RightAnswers(questions));
        Assert.That(accepted, Is.True, result.Message);
        Assert.That(result.Passed, Is.True);

        // One pass covers every job that asks for the exam: only the points are missing now.
        await Server.WaitAssertion(() =>
        {
            foreach (var gate in Gate.Gates.Where(gate => gate.Exam))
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
            foreach (var job in new[] { Captain, HeadOfPersonnel, StationAi, ChiefEngineer })
            {
                Assert.That(Gate.TryGetGate(job, out var gate), Is.True);
                Assert.That(Gate.Qualifies(PlayerUser, gate), Is.True, job);
            }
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
        Assert.That(await RunOnServer(() => _exam.AdminPass(holder.User, "Test Admin")), Is.True);

        await SetPoints(PlayerUser, Engineering, 200);
        // One ready player counts for one job only, so each job has a holder of its own.
        var second = await MakeCrew(Passenger);
        var third = await MakeCrew(Passenger);
        await SetPoints(second.User, Security, 200);
        await SetPoints(third.User, Security, 200);
        Assert.That(await RunOnServer(() => _exam.AdminPass(second.User, "Test Admin")), Is.True);

        await Decide((holder.User, new[] { ChiefEngineer }), (second.User, new[] { HeadOfSecurity }),
            (third.User, new[] { Warden }), (PlayerUser, new[] { ChiefEngineer }));
        await RunTicksSync(5);

        var examLine = Text("merits-lock-exam");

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
            Assert.That(reason, Does.EndWith("\n" + examLine));
            Assert.That(reason, Does.Contain("0 / 200"));
            Assert.That(reason, Does.Not.Contain("{"));
        }

        // A senior job never names the exam.
        (allowed, reason) = await ClientAllowed(Warden);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(allowed, Is.False);
            Assert.That(reason, Does.Contain("0 / 150"));
            Assert.That(reason, Does.Not.Contain(examLine));
        }

        // Nobody ready qualified for Quartermaster: open to everyone, without points and without the exam.
        await Server.WaitAssertion(() => Assert.That(Gate.IsOpen("Quartermaster"), Is.True));
        await Client.WaitAssertion(() =>
        {
            var ev = new MeritJobLockQueryEvent("Quartermaster");
            CEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            Assert.That(ev.Reason, Is.Null, "A job that is open to everyone must not be locked by the service record.");
        });

        await Pass(PlayerUser);
        using (Assert.EnterMultipleScope())
        {
            Assert.That((await ClientAllowed(ChiefEngineer)).Allowed, Is.True);

            (allowed, reason) = await ClientAllowed(HeadOfSecurity);
            Assert.That(allowed, Is.False);
            Assert.That(reason, Does.Not.Contain(examLine));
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
        void OnQuestions(List<MeritExamQuestion> questions) => received = questions;
        void OnResult(MeritExamResultEvent ev) => result = ev;

        await Client.WaitPost(() =>
        {
            _clientMerits.ExamQuestions += OnQuestions;
            _clientMerits.ExamResult += OnResult;
            _clientMerits.StartExam();
        });
        await RunTicksSync(10);

        Assert.That(received, Is.Not.Null, "The client got no questions.");
        Assert.That(received, Has.Count.EqualTo(Exam.QuestionsPerAttempt));

        // The key is on the server only: the open attempt as the server holds it.
        var open = await Start(PlayerUser);
        Assert.That(open.Questions.Select(q => q.Id), Is.EqualTo(received!.Select(q => q.Id)));
        Assert.That(open.Questions.Select(q => q.Order), Is.EqualTo(received.Select(q => q.Order)));

        // An incomplete hand-in is refused and the attempt stays.
        await Client.WaitPost(() => _clientMerits.SubmitExam(new byte[] { 0 }));
        await RunTicksSync(10);
        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Finished, Is.False);
        result = null;

        await Client.WaitPost(() => _clientMerits.SubmitExam(RightAnswers(open.Questions)));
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
            Assert.That(_clientMerits.State!.Exam.Passed, Is.True);
            Assert.That(await Passed(PlayerUser), Is.True);
        }

        // A further start is refused, and the refusal reaches the client as a result that ended nothing.
        result = null;
        await Client.WaitPost(() =>
        {
            _clientMerits.ExamResult += OnResult;
            _clientMerits.StartExam();
        });
        await RunTicksSync(10);
        await Client.WaitPost(() => _clientMerits.ExamResult -= OnResult);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Finished, Is.False);
        Assert.That(result.Message, Is.EqualTo(Text("merits-exam-fail-passed")));
    }

    [Test]
    [Description("The exam's entry point is on the record only once the exam is on offer. The questions, four answers each, take the place of the page; the page comes back with the result and stays marked as passed.")]
    public async Task ExamTabShowsAttempt()
    {
        await RunTicksSync(5);

        StandingRecordControl control = null!;
        await Client.WaitAssertion(() =>
        {
            control = new StandingRecordControl();
            _ui.WindowRoot.AddChild(control);

            // Without the points for a command job the exam is not on offer, and the page says nothing about it.
            Assert.That(_clientMerits.State!.Exam.Offered, Is.False);
            Assert.That(control.ExamBox.Visible, Is.False);
            Assert.That(control.ExamScreen.Visible, Is.False);
            Assert.That(control.PageScroll.Visible, Is.True);
        });

        await Offer(PlayerUser);
        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            Assert.That(control.ExamBox.Visible, Is.True);
            Assert.That(control.ExamStartButton.Visible, Is.True);
            Assert.That(control.ExamStatusLabel.Visible, Is.False);
            Assert.That(control.ExamIntroLabel.Visible, Is.True);
            Assert.That(control.ExamIntroLabel.Text,
                Is.EqualTo(_cLoc.GetString("merits-exam-intro",
                    ("questions", _clientMerits.State!.Exam.Questions),
                    ("pass", _clientMerits.State.Exam.PassMark))));
            Assert.That(control.ExamRunning, Is.False);
            Assert.That(control.ExamScreen.Visible, Is.False);

            _clientMerits.StartExam();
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
                Assert.That(control.ExamScreen.Visible, Is.True);
                Assert.That(control.PageScroll.Visible, Is.False);
                Assert.That(container.ChildCount, Is.EqualTo(open.Questions.Count));
                Assert.That(container.GetChild(0).ChildCount, Is.EqualTo(1 + MeritExamPrototype.Answers));
                Assert.That(submit.Visible, Is.True);
                Assert.That(submit.Disabled, Is.True, "Nothing is answered yet.");
                Assert.That(control.ExamScreenResultLabel.Visible, Is.False);

                _clientMerits.SubmitExam(RightAnswers(open.Questions));
            });
            await RunTicksSync(10);

            await Client.WaitAssertion(() =>
            {
                // Back on the page, with the result; the entry point stays, marked as passed.
                Assert.That(control.ExamRunning, Is.False);
                Assert.That(control.ExamScreen.Visible, Is.False);
                Assert.That(control.PageScroll.Visible, Is.True);
                Assert.That(control.ExamBox.Visible, Is.True);
                Assert.That(control.ExamStartButton.Visible, Is.False);
                Assert.That(control.ExamIntroLabel.Visible, Is.False);
                Assert.That(control.ExamResultLabel.Visible, Is.True);
                Assert.That(control.ExamStatusLabel.Visible, Is.True);
                Assert.That(control.ExamStatusLabel.Text, Is.EqualTo(_cLoc.GetString("merits-exam-status-passed")));
                Assert.That(control.ExamQuestionContainer.ChildCount, Is.Zero);
            });

            // The points go, the pass stays: so does the entry point.
            foreach (var department in new[] { Command, Security, Engineering, Medical, Science, Silicon, Cargo, Service })
            {
                await SetPoints(PlayerUser, department, 0);
            }
            await RunTicksSync(5);
            await Client.WaitAssertion(() =>
            {
                Assert.That(_clientMerits.State!.Exam.Passed, Is.True);
                Assert.That(control.ExamBox.Visible, Is.True);
                Assert.That(control.ExamStartButton.Visible, Is.False);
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
        Assert.That(shell.Lines, Does.Contain(Text("cmd-merits-exam-passed")));
        Assert.That(await Passed(PlayerUser), Is.True);

        var record = await Record(PlayerUser);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(record!.Passed, Is.True);
            Assert.That(record.PassedNote, Is.EqualTo(MeritExamSystem.AdminNote));
            Assert.That(record.Attempts, Is.EqualTo(2));
            Assert.That(_clientMerits.State!.Exam.Passed, Is.True);
        }

        // A second pass writes nothing.
        shell = await Run("merits_exam", name, "pass");
        Assert.That(shell.Lines, Does.Contain(Text("cmd-merits-exam-already")));
        Assert.That(await Attempts(PlayerUser), Is.EqualTo(2));

        // merits_show says how the exam stands.
        shell = await Run("merits_show", name);
        Assert.That(shell.Lines, Does.Contain($"Command exam: passed ({MeritExamSystem.AdminNote}), 2 attempts"));

        shell = await Run("merits_exam", name, "reset");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Does.Contain(Text("cmd-merits-exam-reset")));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Record(PlayerUser), Is.Null);
            Assert.That(await Passed(PlayerUser), Is.False);
            Assert.That(_clientMerits.State!.Exam.Passed, Is.False);
            Assert.That(_clientMerits.State.Exam.RetrySeconds, Is.Zero, "A cleared fail has no wait.");
        }

        shell = await Run("merits_exam", name, "reset");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Does.Contain(Text("cmd-merits-exam-reset-none")));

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

        var unknown = await Start(stranger, offer: false);
        Assert.That(unknown.Started, Is.False);
        Assert.That(unknown.Message, Is.EqualTo(Text("merits-exam-fail-loading")));

        // Connected and with the points, but without a player row: nothing can be stored for it.
        await Server.WaitPost(() => Manager.LoadEmptyForTest(stranger, new Dictionary<string, int> { [Cargo] = 100 }));

        var (started, questions, message) = await Start(stranger, offer: false);
        Assert.That(started, Is.True, message);

        var (accepted, result) = await Submit(stranger, RightAnswers(questions));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(accepted, Is.True);
            Assert.That(result.Passed, Is.False);
            Assert.That(result.Message, Is.EqualTo(Text("merits-exam-fail-storage")));
            Assert.That(await Attempts(stranger), Is.Zero);
            Assert.That(await Passed(stranger), Is.False);
        }

        // Nothing stands in the way of sitting it again.
        var again = await Start(stranger, offer: false);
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

        await Server.WaitAssertion(() => Assert.That(_exam.HasOpenAttempt(PlayerUser), Is.True));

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
        Assert.That(shell.Lines, Does.Contain(Text("cmd-merits-exam-passed")));

        var record = await Record(gone.User);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(record, Is.Not.Null);
            Assert.That(record!.Passed, Is.True, "An admin's pass needs no points.");
            Assert.That(record.PassedNote, Is.EqualTo(MeritExamSystem.AdminNote));
            Assert.That(await Rows(gone.User), Is.Empty, "An exam result is no history entry.");
        }

        shell = await Run("merits_exam", name, "pass");
        Assert.That(shell.Lines, Does.Contain(Text("cmd-merits-exam-already")));
        Assert.That(await Attempts(gone.User), Is.EqualTo(1));

        shell = await Run("merits_exam", name, "reset");
        Assert.That(shell.Errors, Is.Empty);
        Assert.That(shell.Lines, Does.Contain(Text("cmd-merits-exam-reset")));
        Assert.That(await Record(gone.User), Is.Null);
    }
}
