// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.Database;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Goobstation.Server._GraveShift.Merits;

/// <summary>
/// The exams: draws the questions of an attempt, marks a hand-in and stores the result on the account's
/// record of that exam. A job may ask for a passed exam as part of qualifying; one pass covers every job that
/// names the exam and is never retaken. Attempts, passes and the wait after a fail are kept per exam.
/// </summary>
/// <remarks>
/// An exam is offered once the account has the standing points for at least one job that needs it. It works
/// at any run level and needs no mind, so it can be sat in the lobby. The client gets the answers in a
/// shuffled order and sends back positions; marking happens here. The exams are an open-book reading check,
/// not a secret: every answer ships with the prototypes, so a modified client could work out the right
/// positions.
/// </remarks>
public sealed partial class MeritExamSystem : EntitySystem
{
    [Dependency] private MeritManager _manager = default!;
    [Dependency] private MeritSystem _merits = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;

    /// <summary>
    /// The note of a pass an administrator wrote.
    /// </summary>
    public const string AdminNote = "admin";

    /// <summary>
    /// The open attempt of each account at each exam. Kept across round restarts on purpose: an attempt begun
    /// in the lobby survives the round starting. An entry leaves when it is handed in. It holds everything
    /// needed to show and mark it, so changing the exam file does not break it.
    /// </summary>
    private readonly Dictionary<(NetUserId User, string Exam), Attempt> _attempts = new();

    /// <summary>
    /// The hand-ins that are on their way to the database. The result only reaches the cached record when the
    /// write returns, which is a later tick, so until then the retry wait cannot be read from it: no new
    /// attempt at that exam is given out meanwhile.
    /// </summary>
    private readonly HashSet<(NetUserId User, string Exam)> _storing = new();

    private sealed record Attempt(List<MeritExamQuestion> Questions, int PassMark);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<MeritExamStartRequestEvent>(OnStartRequest);
        SubscribeNetworkEvent<MeritExamSubmitEvent>(OnSubmit);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);

        ReportProblems();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs ev)
    {
        if (!ev.WasModified<MeritExamPrototype>() && !ev.WasModified<MeritRulesPrototype>())
            return;

        ReportProblems();
        _merits.SendStateToAll();
    }

    /// <summary>
    /// Says in the server log what is wrong in the exam files.
    /// </summary>
    private void ReportProblems()
    {
        foreach (var exam in ProtoMan.EnumeratePrototypes<MeritExamPrototype>())
        {
            foreach (var problem in exam.Problems())
            {
                Log.Warning(problem);
            }
        }
    }

    private void OnStartRequest(MeritExamStartRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        var exam = ev.Exam ?? string.Empty;

        if (TryStart(session.UserId, exam, out var questions, out var message))
            RaiseNetworkEvent(new MeritExamQuestionsEvent(exam, questions), session);
        else
            RaiseNetworkEvent(Refusal(exam, message), session);
    }

    private void OnSubmit(MeritExamSubmitEvent ev, EntitySessionEventArgs args)
    {
        TrySubmit(args.SenderSession.UserId,
            ev.Exam ?? string.Empty,
            ev.Chosen ?? Array.Empty<byte>(),
            out var result);
        _ = SendResult(args.SenderSession.UserId, result);
    }

    private async Task SendResult(NetUserId user, Task<MeritExamResultEvent> result)
    {
        try
        {
            var ev = await result;

            if (_player.TryGetSessionById(user, out var session))
                RaiseNetworkEvent(ev, session);
        }
        catch (Exception e)
        {
            Log.Error($"Could not finish an exam of {user}: {e}");
        }
    }

    private static MeritExamResultEvent Refusal(string exam, string message)
    {
        return new MeritExamResultEvent(exam, false, false, 0, 0, message);
    }

    /// <summary>
    /// The name of an exam, or its id when there is no such exam.
    /// </summary>
    public string ExamName(string exam)
    {
        return ProtoMan.TryIndex<MeritExamPrototype>(exam, out var proto) ? proto.DisplayName : exam;
    }

    private TimeSpan RetryWait => TimeSpan.FromMinutes(Math.Max(_cfg.GetCVar(MeritCVars.ExamRetryMinutes), 0));

    /// <summary>
    /// How long a user still has to wait after a failed attempt at an exam. Zero when they need not wait.
    /// </summary>
    private TimeSpan WaitLeft(NetUserId user, string exam)
    {
        var wait = RetryWait;
        if (wait <= TimeSpan.Zero || _manager.LastExamFail(user, exam) is not { } failed)
            return TimeSpan.Zero;

        return StandingMath.ExamRetryLeft(failed, DateTime.UtcNow, (int) wait.TotalMinutes);
    }

    private string WaitMessage(TimeSpan left)
    {
        return Loc.GetString("merits-exam-fail-wait", ("minutes", (int) Math.Ceiling(left.TotalMinutes)));
    }

    /// <summary>
    /// Starts an attempt, or returns the open one: a player cannot draw again for easier questions.
    /// </summary>
    /// <returns>False when there is no attempt to show; the message says why.</returns>
    public bool TryStart(NetUserId user, string exam, out List<MeritExamQuestion> questions, out string message)
    {
        questions = new List<MeritExamQuestion>();
        message = string.Empty;

        if (!_cfg.GetCVar(MeritCVars.Enabled) || !ProtoMan.TryIndex<MeritExamPrototype>(exam, out var proto))
        {
            message = Loc.GetString("merits-issue-fail-disabled");
            return false;
        }

        if (!_manager.IsLoaded(user) || _storing.Contains((user, exam)))
        {
            message = Loc.GetString("merits-exam-fail-loading");
            return false;
        }

        if (_manager.HasPassedExam(user, exam))
        {
            message = Loc.GetString("merits-exam-fail-passed");
            return false;
        }

        var left = WaitLeft(user, exam);
        if (left > TimeSpan.Zero)
        {
            message = WaitMessage(left);
            return false;
        }

        // An attempt that is open already may be finished, whatever has become of the points since.
        if (_attempts.TryGetValue((user, exam), out var open))
        {
            questions = open.Questions;
            return true;
        }

        // Offered only to an account that has the points for at least one job that needs the exam.
        if (!IsOffered(user, exam))
        {
            message = Loc.GetString("merits-exam-fail-points", ("exam", proto.DisplayName));
            return false;
        }

        // A partial shuffle: the first few of a shuffled list are distinct by construction.
        var pool = proto.Usable();
        var count = proto.Drawn;
        if (count == 0)
        {
            message = Loc.GetString("merits-exam-fail-empty", ("exam", proto.DisplayName));
            return false;
        }

        for (var i = 0; i < count; i++)
        {
            var pick = _random.Next(i, pool.Count);
            (pool[i], pool[pick]) = (pool[pick], pool[i]);

            var order = new byte[MeritExamPrototype.Answers];
            for (var answer = 0; answer < order.Length; answer++)
            {
                order[answer] = (byte) (answer + 1);
            }

            for (var answer = order.Length - 1; answer > 0; answer--)
            {
                var swap = _random.Next(answer + 1);
                (order[answer], order[swap]) = (order[swap], order[answer]);
            }

            var entry = pool[i];
            var texts = new string[order.Length];
            for (var position = 0; position < order.Length; position++)
            {
                texts[position] = order[position] == 1 ? entry.Right : entry.Wrong[order[position] - 2];
            }

            questions.Add(new MeritExamQuestion(entry.Id, order, entry.Question, texts));
        }

        _attempts[(user, exam)] = new Attempt(questions, proto.Needed(count));
        return true;
    }

    /// <summary>
    /// Hands in the open attempt at an exam. <paramref name="chosen"/> holds, per question, the position (0 to
    /// 3) of the answer picked.
    /// </summary>
    /// <returns>
    /// False when the hand-in was refused; the attempt then stays open and the result says why. True when the
    /// attempt ended; the result is there once it has been stored.
    /// </returns>
    public bool TrySubmit(NetUserId user, string exam, IReadOnlyList<byte> chosen, out Task<MeritExamResultEvent> result)
    {
        // An attempt opened before the feature was switched off stays open, and is not marked.
        if (!_cfg.GetCVar(MeritCVars.Enabled))
        {
            result = Task.FromResult(Refusal(exam, Loc.GetString("merits-issue-fail-disabled")));
            return false;
        }

        if (_storing.Contains((user, exam)))
        {
            result = Task.FromResult(Refusal(exam, Loc.GetString("merits-exam-fail-loading")));
            return false;
        }

        // Neither should be possible with an open attempt; checked again so that no path around TryStart
        // can hand in twice.
        if (_manager.HasPassedExam(user, exam))
        {
            _attempts.Remove((user, exam));
            result = Task.FromResult(Refusal(exam, Loc.GetString("merits-exam-fail-passed")));
            return false;
        }

        var left = WaitLeft(user, exam);
        if (left > TimeSpan.Zero)
        {
            result = Task.FromResult(Refusal(exam, WaitMessage(left)));
            return false;
        }

        if (!_attempts.TryGetValue((user, exam), out var attempt) || !IsComplete(attempt.Questions, chosen))
        {
            result = Task.FromResult(Refusal(exam, Loc.GetString("merits-exam-fail-incomplete")));
            return false;
        }

        _attempts.Remove((user, exam));
        _storing.Add((user, exam));

        var questions = attempt.Questions;
        var score = 0;
        for (var i = 0; i < questions.Count; i++)
        {
            // Answer number 1 of every question is the right one.
            if (questions[i].Order[chosen[i]] == 1)
                score++;
        }

        var passed = score >= attempt.PassMark;

        result = Finish(user, exam, passed, score, questions.Count);
        return true;
    }

    private static bool IsComplete(List<MeritExamQuestion> questions, IReadOnlyList<byte> chosen)
    {
        if (chosen.Count != questions.Count)
            return false;

        for (var i = 0; i < questions.Count; i++)
        {
            if (chosen[i] >= questions[i].Order.Length)
                return false;
        }

        return true;
    }

    private async Task<MeritExamResultEvent> Finish(NetUserId user, string exam, bool passed, int score, int total)
    {
        StandingExam? stored;
        try
        {
            stored = await _manager.RecordExam(user, exam, passed, $"{score}/{total}");
        }
        finally
        {
            // From here on the cached record says whether the account has passed or must wait.
            _storing.Remove((user, exam));
        }

        if (stored == null)
        {
            // Not stored (the account has no player row). The attempt is gone, and nothing counts.
            return new MeritExamResultEvent(exam, true, false, score, total, Loc.GetString("merits-exam-fail-storage"));
        }

        var name = ExamName(exam);

        _adminLog.Add(LogType.GraveShiftMerits,
            LogImpact.Low,
            $"{PlayerName(user)} {(passed ? "passed" : "failed")} the {name} ({exam}), {score}/{total} (attempt {stored.Attempts})");

        string message;
        if (passed)
        {
            message = Loc.GetString("merits-exam-passed", ("exam", name), ("score", score), ("total", total));
        }
        else
        {
            var minutes = (int) Math.Ceiling(RetryWait.TotalMinutes);
            message = minutes > 0
                ? Loc.GetString("merits-exam-failed",
                    ("exam", name),
                    ("score", score),
                    ("total", total),
                    ("minutes", minutes))
                : Loc.GetString("merits-exam-failed-now", ("exam", name), ("score", score), ("total", total));
        }

        if (_player.TryGetSessionById(user, out var session))
            _merits.SendState(session);

        return new MeritExamResultEvent(exam, true, passed, score, total, message);
    }

    private string PlayerName(NetUserId user)
    {
        return _player.TryGetSessionById(user, out var session) ? session.Name : user.ToString();
    }

    /// <summary>
    /// Whether an exam is offered to a connected account: it has the standing points for at least one job
    /// that needs this exam.
    /// </summary>
    public bool IsOffered(NetUserId user, string exam)
    {
        return ProtoMan.TryIndex(MeritMath.Rules, out var rules)
               && _manager.IsLoaded(user)
               && MeritMath.ExamOffered(rules, exam, _manager.GetStanding(user));
    }

    /// <summary>
    /// The exam part of a player's record: every exam a job asks for, then any other the player has passed.
    /// </summary>
    public List<MeritExamData> GetExamData(NetUserId user)
    {
        var ids = new List<string>();

        if (ProtoMan.TryIndex(MeritMath.Rules, out var rules))
            ids.AddRange(MeritMath.Exams(rules).Select(exam => exam.Id));

        ids.AddRange(_manager.GetPassedExams(user).Where(exam => !ids.Contains(exam)).ToList());

        var data = new List<MeritExamData>();

        foreach (var id in ids)
        {
            if (!ProtoMan.TryIndex<MeritExamPrototype>(id, out var proto))
                continue;

            var passed = _manager.HasPassedExam(user, id);
            var retry = passed ? 0 : (int) Math.Ceiling(WaitLeft(user, id).TotalSeconds);
            var questions = proto.Drawn;

            data.Add(new MeritExamData(
                id,
                _cfg.GetCVar(MeritCVars.ExamRequired) && questions > 0,
                passed,
                passed || HasOpenAttempt(user, id) || IsOffered(user, id),
                retry,
                questions,
                proto.Needed(questions)));
        }

        return data;
    }

    /// <summary>
    /// Whether an account has an attempt at an exam that was started and not yet handed in.
    /// </summary>
    public bool HasOpenAttempt(NetUserId user, string exam)
    {
        return _attempts.ContainsKey((user, exam));
    }

    #region Administration

    /// <summary>
    /// Marks an exam as passed for an account, connected or not, whatever its points. Nothing is written when
    /// it has already passed.
    /// </summary>
    /// <returns>False when the pass could not be stored (the account has no player row).</returns>
    public async Task<bool> AdminPass(NetUserId user, string exam, string adminName)
    {
        if (await _manager.GetExamOffline(user, exam) is { Passed: true })
            return true;

        if (await _manager.RecordExam(user, exam, true, AdminNote) == null)
            return false;

        _attempts.Remove((user, exam));

        _adminLog.Add(LogType.GraveShiftMerits,
            LogImpact.Medium,
            $"{adminName} marked the {ExamName(exam)} ({exam}) as passed for {PlayerName(user)}");

        AfterAdminChange(user);
        return true;
    }

    /// <summary>
    /// Removes the record of one exam of an account, a pass and the fails alike, so that it may sit that exam
    /// again at once.
    /// </summary>
    /// <returns>False when the account had no record of the exam.</returns>
    public async Task<bool> AdminReset(NetUserId user, string exam, string adminName = "An administrator")
    {
        var removed = await _manager.ResetExam(user, exam);

        _adminLog.Add(LogType.GraveShiftMerits,
            LogImpact.Medium,
            $"{adminName} cleared the {ExamName(exam)} ({exam}) record of {PlayerName(user)}{(removed ? string.Empty : " (there was none)")}");

        AfterAdminChange(user);
        return removed;
    }

    private void AfterAdminChange(NetUserId user)
    {
        if (_player.TryGetSessionById(user, out var session))
            _merits.SendState(session);
    }

    #endregion

    /// <summary>
    /// Test hook: drops every open attempt, as a server restart does.
    /// </summary>
    public void ForgetAttemptsForTest()
    {
        _attempts.Clear();
        _storing.Clear();
    }
}
