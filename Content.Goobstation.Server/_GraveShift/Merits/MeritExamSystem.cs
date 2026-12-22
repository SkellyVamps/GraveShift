// SPDX-License-Identifier: AGPL-3.0-or-later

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
using Robust.Shared.Random;

namespace Content.Goobstation.Server._GraveShift.Merits;

/// <summary>
/// The command exam: draws the questions of an attempt, marks a hand-in and stores the result as a row of the
/// service record ledger. A pass is part of qualifying for the command jobs.
/// </summary>
/// <remarks>
/// It works at any run level and needs no mind, so it can be sat in the lobby. The client gets the answers in a
/// shuffled order and sends back positions; marking happens here. The exam is an open-book reading check, not
/// a secret: the answer texts and their order ship in the locale files, so a modified client could work out
/// the right positions.
/// </remarks>
public sealed partial class MeritExamSystem : EntitySystem
{
    [Dependency] private MeritManager _manager = default!;
    [Dependency] private MeritSystem _merits = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;

    private const int MaxNameLength = 64;

    /// <summary>
    /// The note of a pass an administrator wrote.
    /// </summary>
    public const string AdminNote = "admin";

    /// <summary>
    /// The open attempt of each account. Kept across round restarts on purpose: an attempt begun in the
    /// lobby survives the round starting. An entry leaves when it is handed in.
    /// </summary>
    private readonly Dictionary<NetUserId, List<MeritExamQuestion>> _attempts = new();

    /// <summary>
    /// The accounts whose hand-in is on its way to the database. The result only reaches the cached rows when
    /// the write returns, which is a later tick, so until then the retry wait cannot be read from the rows:
    /// no new attempt is given out meanwhile.
    /// </summary>
    private readonly HashSet<NetUserId> _storing = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<MeritExamStartRequestEvent>(OnStartRequest);
        SubscribeNetworkEvent<MeritExamSubmitEvent>(OnSubmit);
    }

    private void OnStartRequest(MeritExamStartRequestEvent ev, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;

        if (TryStart(session.UserId, out var questions, out var message))
            RaiseNetworkEvent(new MeritExamQuestionsEvent(questions), session);
        else
            RaiseNetworkEvent(Refusal(message), session);
    }

    private void OnSubmit(MeritExamSubmitEvent ev, EntitySessionEventArgs args)
    {
        TrySubmit(args.SenderSession.UserId, ev.Chosen ?? Array.Empty<byte>(), out var result);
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
            Log.Error($"Could not finish the command exam of {user}: {e}");
        }
    }

    private static MeritExamResultEvent Refusal(string message)
    {
        return new MeritExamResultEvent(false, false, 0, 0, message);
    }

    private TimeSpan RetryWait => TimeSpan.FromMinutes(Math.Max(_cfg.GetCVar(MeritCVars.ExamRetryMinutes), 0));

    /// <summary>
    /// How long a user still has to wait after a failed attempt. Zero when they need not wait.
    /// </summary>
    private TimeSpan WaitLeft(NetUserId user)
    {
        var wait = RetryWait;
        if (wait <= TimeSpan.Zero || _manager.LastExamFail(user) is not { } failed)
            return TimeSpan.Zero;

        var left = failed + wait - DateTime.UtcNow;
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    /// <summary>
    /// Starts an attempt, or returns the open one: a player cannot draw again for easier questions.
    /// </summary>
    /// <returns>False when there is no attempt to show; the message says why.</returns>
    public bool TryStart(NetUserId user, out List<MeritExamQuestion> questions, out string message)
    {
        questions = new List<MeritExamQuestion>();
        message = string.Empty;

        if (!_cfg.GetCVar(MeritCVars.Enabled) || !ProtoMan.TryIndex(MeritMath.Exam, out var exam))
        {
            message = Loc.GetString("merits-issue-fail-disabled");
            return false;
        }

        if (!_manager.IsLoaded(user) || _storing.Contains(user))
        {
            message = Loc.GetString("merits-exam-fail-loading");
            return false;
        }

        if (_manager.HasPassedExam(user))
        {
            message = Loc.GetString("merits-exam-fail-passed");
            return false;
        }

        var left = WaitLeft(user);
        if (left > TimeSpan.Zero)
        {
            message = Loc.GetString("merits-exam-fail-wait", ("minutes", (int) Math.Ceiling(left.TotalMinutes)));
            return false;
        }

        if (_attempts.TryGetValue(user, out var open))
        {
            questions = open;
            return true;
        }

        // A partial shuffle: the first few of a shuffled copy are distinct by construction.
        var pool = new List<string>(exam.Questions);
        var count = Math.Min(exam.QuestionsPerAttempt, pool.Count);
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

            questions.Add(new MeritExamQuestion(pool[i], order));
        }

        _attempts[user] = questions;
        return true;
    }

    /// <summary>
    /// Hands in the open attempt. <paramref name="chosen"/> holds, per question, the position (0 to 3) of
    /// the answer picked.
    /// </summary>
    /// <returns>
    /// False when the hand-in was refused; the attempt then stays open and the result says why. True when the
    /// attempt ended; the result is there once the row has been stored.
    /// </returns>
    public bool TrySubmit(NetUserId user, IReadOnlyList<byte> chosen, out Task<MeritExamResultEvent> result)
    {
        // An attempt opened before the feature was switched off stays open, and is not marked.
        if (!_cfg.GetCVar(MeritCVars.Enabled))
        {
            result = Task.FromResult(Refusal(Loc.GetString("merits-issue-fail-disabled")));
            return false;
        }

        if (_storing.Contains(user))
        {
            result = Task.FromResult(Refusal(Loc.GetString("merits-exam-fail-loading")));
            return false;
        }

        // Neither should be possible with an open attempt; checked again so that no path around TryStart
        // can hand in twice.
        if (_manager.HasPassedExam(user))
        {
            _attempts.Remove(user);
            result = Task.FromResult(Refusal(Loc.GetString("merits-exam-fail-passed")));
            return false;
        }

        var left = WaitLeft(user);
        if (left > TimeSpan.Zero)
        {
            result = Task.FromResult(Refusal(
                Loc.GetString("merits-exam-fail-wait", ("minutes", (int) Math.Ceiling(left.TotalMinutes)))));
            return false;
        }

        if (!_attempts.TryGetValue(user, out var questions) || !IsComplete(questions, chosen))
        {
            result = Task.FromResult(Refusal(Loc.GetString("merits-exam-fail-incomplete")));
            return false;
        }

        _attempts.Remove(user);
        _storing.Add(user);

        var score = 0;
        for (var i = 0; i < questions.Count; i++)
        {
            // The first answer of every question is the right one.
            if (questions[i].Order[chosen[i]] == 1)
                score++;
        }

        var passMark = ProtoMan.TryIndex(MeritMath.Exam, out var exam) ? exam.PassMark : questions.Count;
        var passed = score >= passMark;

        var row = BuildRow(user, passed, $"{score}/{questions.Count}", null);
        result = Finish(user, row, passed, score, questions.Count);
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

    private MeritEntry BuildRow(NetUserId user, bool passed, string note, string? adminName)
    {
        return new MeritEntry
        {
            ReceiverUserId = user.UserId,
            GiverUserId = null,
            Department = MeritMath.ExamDepartment,
            Amount = 0,
            Kind = (int) MeritEntryKind.Exam,
            Status = (int) MeritEntryStatus.Filed,
            ReasonId = passed ? MeritMath.ExamPassedReason : MeritMath.ExamFailedReason,
            Note = note,
            GiverName = adminName == null ? null : Truncate(adminName),
            GiverJob = null,
            ReceiverName = _player.TryGetSessionById(user, out var session) ? Truncate(session.Name) : null,
            RoundId = _ticker.RoundId,
            IssuedAt = DateTime.UtcNow,
        };
    }

    private static string Truncate(string text)
    {
        return text.Length <= MaxNameLength ? text : text[..MaxNameLength];
    }

    private async Task<MeritExamResultEvent> Finish(NetUserId user, MeritEntry row, bool passed, int score, int total)
    {
        int? stored;
        try
        {
            stored = await _manager.AddEntry(row);
        }
        finally
        {
            // From here on the cached rows say whether the account has passed or must wait.
            _storing.Remove(user);
        }

        if (stored == null)
        {
            // Not stored (the account has no player row). The attempt is gone, and nothing counts.
            return new MeritExamResultEvent(true, false, score, total, Loc.GetString("merits-exam-fail-storage"));
        }

        _adminLog.Add(LogType.GraveShiftMerits,
            LogImpact.Low,
            $"{PlayerName(user)} {(passed ? "passed" : "failed")} the command exam, {score}/{total} (entry {row.Id})");

        string message;
        if (passed)
        {
            message = Loc.GetString("merits-exam-passed", ("score", score), ("total", total));

            // One more account may now qualify for the command jobs.
            await _merits.RecountAndPush();
        }
        else
        {
            var minutes = (int) Math.Ceiling(RetryWait.TotalMinutes);
            message = minutes > 0
                ? Loc.GetString("merits-exam-failed", ("score", score), ("total", total), ("minutes", minutes))
                : Loc.GetString("merits-exam-failed-now", ("score", score), ("total", total));
        }

        if (_player.TryGetSessionById(user, out var session))
            _merits.SendState(session);

        return new MeritExamResultEvent(true, passed, score, total, message);
    }

    private string PlayerName(NetUserId user)
    {
        return _player.TryGetSessionById(user, out var session) ? session.Name : user.ToString();
    }

    /// <summary>
    /// The exam part of a player's record.
    /// </summary>
    public MeritExamData GetExamData(NetUserId user)
    {
        var passed = _manager.HasPassedExam(user);
        var retry = passed ? 0 : (int) Math.Ceiling(WaitLeft(user).TotalSeconds);

        ProtoMan.TryIndex(MeritMath.Exam, out var exam);

        return new MeritExamData(
            _cfg.GetCVar(MeritCVars.ExamRequired),
            passed,
            retry,
            exam == null ? 0 : Math.Min(exam.QuestionsPerAttempt, exam.Questions.Count),
            exam?.PassMark ?? 0);
    }

    /// <summary>
    /// Whether an account has an attempt that was started and not yet handed in.
    /// </summary>
    public bool HasOpenAttempt(NetUserId user)
    {
        return _attempts.ContainsKey(user);
    }

    #region Administration

    /// <summary>
    /// Marks the exam as passed for an account, connected or not. Nothing is written when it has already
    /// passed.
    /// </summary>
    /// <returns>False when the pass could not be stored (the account has no player row).</returns>
    public async Task<bool> AdminPass(NetUserId user, string adminName)
    {
        if (MeritManager.HasPassedExam(await _manager.GetEntriesOffline(user)))
            return true;

        var row = BuildRow(user, true, AdminNote, adminName);
        if (await _manager.AddEntry(row) == null)
            return false;

        _attempts.Remove(user);

        _adminLog.Add(LogType.GraveShiftMerits,
            LogImpact.Medium,
            $"{adminName} marked the command exam as passed for {PlayerName(user)} (entry {row.Id})");

        await AfterAdminChange(user);
        return true;
    }

    /// <summary>
    /// Voids every exam result of an account, passes and fails alike, so that it may sit the exam again at
    /// once.
    /// </summary>
    /// <returns>How many rows were voided.</returns>
    public async Task<int> AdminReset(NetUserId user, string adminName = "An administrator")
    {
        var voided = 0;
        foreach (var row in await _manager.GetEntriesOffline(user))
        {
            if (row.Kind != (int) MeritEntryKind.Exam || row.Status == (int) MeritEntryStatus.Voided)
                continue;

            if (await _manager.SetStatus(row.Id, MeritEntryStatus.Voided))
                voided++;
        }

        _adminLog.Add(LogType.GraveShiftMerits,
            LogImpact.Medium,
            $"{adminName} cleared the command exam results of {PlayerName(user)} ({voided} entries)");

        await AfterAdminChange(user);
        return voided;
    }

    private async Task AfterAdminChange(NetUserId user)
    {
        await _merits.RecountAndPush();

        if (_player.TryGetSessionById(user, out var session))
            _merits.SendState(session);
    }

    #endregion
}
