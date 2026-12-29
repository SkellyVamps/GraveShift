// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Common._GraveShift.Updates;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.Rounds;
using Content.Server._GraveShift.Database;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.ServerUpdates;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Robust.Server.Player;
using Robust.Shared.Asynchronous;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server._GraveShift.Updates;

/// <summary>
/// Watches the releases of our repository, lets staff approve one, prepares it during the round, and leaves an order for the start script.
/// The command "serverupdate" and the card on Discord only show what is here and call the same methods.
/// See Docs/Designs/auto-update.md and auto-update-technical.md.
/// </summary>
/// <remarks>
/// <para>Main thread only, also while an empty server is paused. So it has a timer of its own: never use Update or Timer.Spawn here, both stand
/// still then.</para>
/// <para>Switched off or without the start script, there is no timer and nothing behaves differently. Only the trial of a new version
/// (<see cref="UpdateMarks"/>) goes on whenever the start script is there, whatever the main switch says. Otherwise the script would end a
/// healthy version.</para>
/// <para>The order and the flag for the restart belong together. Whoever changes one of them, for Cancel or for a hold, does both without
/// an await in between: first <see cref="IUpdateHost.DeleteOrder"/>, then <see cref="ServerUpdateManager.ClearUpdate"/>. The other way round
/// the order is written first and <see cref="ServerUpdateManager.SetUpdate"/> comes last. After <see cref="ServerUpdateManager.Leaving"/>
/// nothing is changed any more.</para>
/// </remarks>
public sealed partial class ServerUpdateSystem : EntitySystem
{
    private static readonly TimeSpan BeatInterval = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How often everything about an approved update is checked again.
    /// </summary>
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(1);

    /// <summary>
    /// So long a notice waits for the staff log after the start. Then it only goes into the admin log.
    /// </summary>
    private static readonly TimeSpan NoticeWait = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Copies of the database that are older are deleted by the script.
    /// </summary>
    private const int CopyDays = 90;

    [Dependency] private ServerUpdateManager _manager = default!;
    [Dependency] private ClerkSystem _clerk = default!;
    [Dependency] private ClerkRoundSystem _rounds = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private ITaskManager _tasks = default!;

    /// <summary>
    /// Ends with the next <see cref="Start"/>. Null before the first one.
    /// </summary>
    private CancellationTokenSource? _life;

    private ITimer? _timer;
    private IDisposable? _stopHandler;
    private long _startedAt;
    private UpdateOff? _off = UpdateOff.SwitchedOff;
    private ReleaseInfo? _info;
    private ScriptState? _state;

    /// <summary>
    /// What is under way, by name. Nothing runs twice at the same time.
    /// </summary>
    private Dictionary<string, Task> _running = new();
    private int _busy;

    private ApprovalBook _book = ApprovalBook.Empty;
    private bool _bookDirty;
    private bool _filesDirty;
    private bool _filesFailed;

    private readonly Queue<(string Text, long Since)> _notices = new();

    private DateTimeOffset Now => Clock.GetUtcNow();

    #region For the command and the card

    /// <summary>
    /// Something that <see cref="GetReport"/> shows for this version is different now. Comes often during a download.
    /// </summary>
    public event Action<UpdateVersion>? Changed;

    /// <summary>
    /// A new release with a right signature was found, once for each since the start. Its report says whether it can be installed. Never comes
    /// for one that is not accepted: somebody without our key could make any number of those.
    /// </summary>
    public event Action<UpdateReport>? Found;

    /// <summary>
    /// Asks GitHub now.
    /// </summary>
    public Task<UpdateAnswer> CheckNow() => Answer(async () =>
    {
        if (_off is { } off)
            return No(OffText(off));

        if (_pausedUntil > Now)
            return No(Loc.GetString("server-update-check-paused", ("minutes", Minutes(_pausedUntil - Now))));

        _nextWatch = DateTimeOffset.MinValue;
        await Once(WatchPart, Watch);
        if (_lastError is { } error)
            return No(ErrorText(error));

        var found = _known.Where(k => k.Value.Problem == null && k.Value.Release != null).Select(k => k.Key).OrderDescending().ToList();
        var refused = _known.Where(k => k.Value.Problem != null).Select(k => k.Key).OrderDescending().ToList();
        var text = found.Count == 0
            ? Loc.GetString("server-update-check-none")
            : Loc.GetString("server-update-check-found", ("versions", string.Join(", ", found)));
        if (refused.Count > 0)
            text += " " + Loc.GetString("server-update-check-refused", ("versions", string.Join(", ", refused)));
        return Yes(text);
    });

    /// <summary>
    /// Reads the release again and says what has to be confirmed. Changes nothing.
    /// </summary>
    public async Task<UpdateQuestion> Ask(UpdateVersion version)
    {
        UpdateQuestion? question = null;
        var answer = await Answer(async () =>
        {
            question = await AskInside(version);
            return Yes(string.Empty);
        });
        return question ?? new UpdateQuestion(GetReport(version), answer.Text, null);
    }

    private async Task<UpdateQuestion> AskInside(UpdateVersion version)
    {
        if (FindRefusal(version) is { } early)
            return new UpdateQuestion(GetReport(version), early, null);

        // The files say that a release is ours. Only the list says whether it is also published and no prerelease.
        var life = _life!.Token;
        if (!_listed.Contains(version))
        {
            _nextWatch = DateTimeOffset.MinValue;
            await Once(WatchPart, Watch);
            life.ThrowIfCancellationRequested();
            if (!_listed.Contains(version))
                return new UpdateQuestion(GetReport(version), ErrorText(_lastError ?? ReleaseSourceError.Gone), null);
        }

        var read = await ReadRelease(version, life);
        if (read.Release is not { } release)
            return new UpdateQuestion(GetReport(version), read.Problem is { } problem ? ProblemText(problem) : ErrorText(read.Error!.Error), null);

        var webhook = await AskWebhook(true);
        var steps = await ReadSteps(life);
        life.ThrowIfCancellationRequested();
        if (steps != null && _known.TryGetValue(version, out var known))
            known.Database = DatabaseChange.Compare(steps, release.Info, _info!);

        var refused = FindRefusal(version);
        if (refused == null && webhook != WebhookState.Works)
            refused = Loc.GetString("server-update-refused-webhook", ("why", WebhookText(webhook)));
        if (refused == null && _cfg.GetCVar(UpdateCVars.DiskLimitMb) < 0)
            refused = Loc.GetString("server-update-refused-limit");
        if (refused == null && steps == null)
            refused = Loc.GetString("server-update-refused-database");
        if (refused == null && steps != null && DatabaseChange.Compare(steps, release.Info, _info!) is { CanInstall: false } change)
            refused = DatabaseText(change);

        return new UpdateQuestion(GetReport(version), refused, refused == null ? FindWarning(version) : null);
    }

    /// <summary>
    /// Why a version can't be approved, as far as that is known without asking anybody. Null: nothing speaks against it.
    /// </summary>
    private string? FindRefusal(UpdateVersion version)
    {
        if (_off is { } off)
            return OffText(off);
        if (_manager.Leaving)
            return Loc.GetString("server-update-too-late");
        if (version <= _info!.Version)
            return Loc.GetString("server-update-refused-older", ("running", _info.Version.ToString()));

        foreach (var active in _book.Approvals.Where(a => a.IsActive))
        {
            if (active.Version > version)
                return Loc.GetString("server-update-refused-newer", ("version", active.Version.ToString()));

            // Somebody else can put their name to an update that waits because of the one who approved it, or go over a trial.
            if (active.Version == version && !CanApproveAgain(version))
                return Loc.GetString("server-update-refused-already", ("name", active.By.Name));
        }

        return _onTrial && Clock.GetElapsedTime(_startedAt) < TrialTime ? Loc.GetString("server-update-refused-trial") : null;
    }

    private bool CanApproveAgain(UpdateVersion version)
    {
        return _order?.Version != version && !_orderThere && _works.TryGetValue(version, out var work)
            && work.Holds.Any(h => h is UpdateHold.Approver or UpdateHold.StaffActions or UpdateHold.StaffLog or UpdateHold.Trial);
    }

    private string? FindWarning(UpdateVersion version)
    {
        var warnings = new List<string>();
        if (BlockedBefore(version) is { } blocked)
            warnings.Add(Loc.GetString(blocked.TakenBack ? "server-update-warning-taken-back" : "server-update-warning-failed", ("version", version.ToString())));
        if (_onTrial)
            warnings.Add(Loc.GetString("server-update-warning-trial", ("version", _info!.Version.ToString())));
        // Only GitHub says whether a release is meant for everybody, and that is not signed. The branch is.
        if (_known.GetValueOrDefault(version)?.Release?.Info is { } release && release.Branch != _info!.Branch)
        {
            warnings.Add(Loc.GetString("server-update-warning-branch",
                ("version", version.ToString()), ("branch", release.Branch), ("running", _info.Branch)));
        }

        return warnings.Count > 0 ? string.Join(' ', warnings) : null;
    }

    private BlockedVersion? BlockedBefore(UpdateVersion version) => _state?.Blocked.LastOrDefault(b => b.Version == version);

    /// <summary>
    /// Approves a version after somebody has confirmed it. Everything is checked again first. It returns when the approval is written down;
    /// the preparation goes on by itself.
    /// </summary>
    /// <param name="sha256">See <see cref="UpdateQuestion.Sha256"/>.</param>
    /// <param name="by">The caller has checked that they have the right "Server" now.</param>
    /// <param name="sure">Whether they have also confirmed <see cref="UpdateQuestion.Warning"/>.</param>
    /// <param name="shown">The warning that they have seen and confirmed. If there is another one by now, it is refused. Null: not looked at.</param>
    public Task<UpdateAnswer> Install(UpdateVersion version, string sha256, UpdateApprover by, bool sure, string? shown = null) => Answer(async () =>
    {
        var question = await AskInside(version);
        if (question.Refused is { } refused)
            return No(refused);
        if (question.Sha256 != sha256)
            return No(Loc.GetString("server-update-refused-changed"));

        // This is what would hold the update a moment later, so it is better said now.
        var life = _life!.Token;
        var may = await MayApprove(by);
        life.ThrowIfCancellationRequested();
        if (!may)
            return No(HoldText(UpdateHold.Approver));
        if (by.Kind == ApproverKind.Discord && !_clerk.StaffActionsAllowed)
            return No(HoldText(UpdateHold.StaffActions));
        if (by.Kind == ApproverKind.Discord && !_clerk.StaffLog.Works)
            return No(HoldText(UpdateHold.StaffLog));

        // From here to the written approval nothing waits. Whatever has changed since the question counts.
        if (FindRefusal(version) is { } late)
            return No(late);
        if (FindWarning(version) is { } warning && (!sure || shown != null && shown != warning))
            return No(warning);

        var book = ApprovalRules.Approve(_book, version, sha256, by, Now, _onTrial ? _info!.Version : null);
        if (!TryWrite(() => Host!.WriteApprovals(ApprovalRules.Write(book)), "approvals"))
            return No(Loc.GetString("server-update-refused-disk"));

        var dropped = _book.Approvals.Where(a => a.IsActive && a.Version != version && book.Get(a.Version) is { IsActive: false }).ToList();
        _book = book;
        _bookDirty = false;
        foreach (var old in dropped)
        {
            DropWork(old.Version);
            RaiseChanged(old.Version);
        }

        if (_works.TryGetValue(version, out var work) && work.Sha256 != sha256)
            DropWork(version);
        work = GetWork(book.Get(version)!);
        work.Next = DateTimeOffset.MinValue;
        work.Holds = [];
        work.LastHolds = [];
        work.HoldTold = false;

        Tell(Loc.GetString("server-update-notice-approved", ("version", version.ToString()), ("name", by.Name), ("kind", by.Kind.ToString())));
        RaiseChanged(version);
        foreach (var old in dropped)
        {
            _ = Once($"clean {old.Version}", () => Clean(old.Version));
        }

        _ = Beat();
        return Yes(Loc.GetString("server-update-approved", ("version", version.ToString())));
    });

    /// <summary>
    /// Takes an approval back and deletes what was prepared. Works whatever else is broken, until the server ends for the update.
    /// </summary>
    /// <param name="version">Null: every active approval.</param>
    public Task<UpdateAnswer> Cancel(UpdateVersion? version, UpdateApprover by) => Answer(async () =>
    {
        var targets = _book.Approvals.Where(a => a.IsActive && (version == null || a.Version == version)).Select(a => a.Version).ToList();
        if (targets.Count == 0)
            return No(Loc.GetString("server-update-cancel-none"));
        if (_manager.Leaving)
            return No(Loc.GetString("server-update-too-late"));

        var stuck = false;
        foreach (var target in targets)
        {
            Tell(Loc.GetString("server-update-notice-cancelled", ("version", target.ToString()), ("name", by.Name)));
            stuck |= !End(target, ApprovalStage.Cancelled);
        }

        var written = !_bookDirty;
        var clean = true;
        foreach (var target in targets)
        {
            clean &= await Clean(target);
        }

        var names = string.Join(", ", targets);
        if (stuck)
            return No(Loc.GetString("server-update-cancel-stuck", ("version", names)));
        if (!written)
            return Yes(Loc.GetString("server-update-cancel-not-written", ("version", names)));
        return Yes(Loc.GetString(clean ? "server-update-cancel-done" : "server-update-cancel-files", ("version", names)));
    });

    /// <summary>
    /// Sends a line to the webhook to try it.
    /// </summary>
    public Task<UpdateAnswer> TestWebhook(UpdateApprover by) => Answer(async () =>
    {
        var text = _cfg.GetCVar(UpdateCVars.Webhook);
        if (WebhookAddress.Read(text) is not { } address)
            return No(WebhookText(string.IsNullOrWhiteSpace(text) ? WebhookState.Missing : WebhookState.WrongAddress));

        _adminLog.Add(LogType.AdminCommands, LogImpact.Low, $"Server updates: {by.Name} sent a test to the webhook.");
        var state = await Webhook.Send(address, Loc.GetString("server-update-webhook-test", ("name", ClerkText.ToDiscord(ClerkText.OneLine(by.Name)))));
        NoteWebhook(address, state);
        return new UpdateAnswer(state == WebhookState.Works, WebhookText(state));
    });

    private static UpdateAnswer Yes(string text) => new(true, text);

    private static UpdateAnswer No(string text) => new(false, text);

    /// <summary>
    /// Runs what somebody asked for. They get an answer even if something breaks.
    /// </summary>
    private async Task<UpdateAnswer> Answer(Func<Task<UpdateAnswer>> work)
    {
        _busy++;
        try
        {
            return await work();
        }
        catch (OperationCanceledException)
        {
            return No(Loc.GetString("server-update-interrupted"));
        }
        catch (Exception e)
        {
            Log.Error($"Error in the updates of the server:\n{e}");
            return No(Loc.GetString("server-update-error"));
        }
        finally
        {
            _busy--;
        }
    }

    #endregion

    #region For tests

    /// <summary>
    /// Tests replace all of these before <see cref="Start"/>.
    /// </summary>
    public TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <inheritdoc cref="Clock"/>
    public IReleaseSource Source { get; set; } = new GitHubReleases();

    /// <inheritdoc cref="Clock"/>
    public IUpdateWebhook Webhook { get; set; } = new DiscordUpdateWebhook();

    /// <summary>
    /// Null if the server was not started by the start script.
    /// </summary>
    public IUpdateHost? Host { get; set; }

    /// <summary>
    /// The public keys. Null if those in this build are damaged.
    /// </summary>
    public ReleaseKeys? Keys { get; set; }

    /// <summary>
    /// Forgets everything, reads the settings and the files, and goes on from there, as after a start of the server. Called at the first
    /// <see cref="ServerUpdateManager.Update"/>.
    /// </summary>
    public Task Start()
    {
        _startSum = Host?.GetConfigSum();
        return StartAgain();
    }

    private async Task StartAgain()
    {
        Stop();
        var life = _life = new CancellationTokenSource();
        _startedAt = Clock.GetTimestamp();
        _state = Host?.ReadState();
        _info = Host?.ReadRunning();
        _off = FindOff();
        if (_off is { } off && (Host != null || off != UpdateOff.SwitchedOff))
            Log.Info($"The server does not look for updates. {OffText(off)}");
        if (Host == null)
            return;

        // The trial of a new version goes on whatever the main switch says, and the script needs its webhook for that.
        StartTrial();
        _filesDirty = true;
        LoadApprovals();
        _timer = Clock.CreateTimer(_ => _tasks.RunOnMainThread(OnTimer), null, BeatInterval, BeatInterval);
        if (_off == null && _startSum != null)
        {
            _configSum = await _startSum.WaitAsync(life.Token);
            life.Token.ThrowIfCancellationRequested();
        }

        await Beat();
    }

    /// <summary>
    /// Does everything that is due by the clock, to its end. The timer calls it every few seconds.
    /// </summary>
    public Task Beat()
    {
        // While the server ends, the files belong to the script.
        if (_life == null || Host == null || _manager.Leaving)
            return Task.CompletedTask;

        BeatTrial();
        WriteFiles();
        SendNotices();
        if (_orderThere && _order == null)
            RemoveOrder();
        if (_bookDirty)
            SetBook(_book);
        CleanDatabase();
        if (_off != null)
            return Task.CompletedTask;

        ShowProgress();
        var parts = new List<Task>
        {
            Once(WatchPart, Watch),
            Once(WebhookPart, () => AskWebhook(false)),
            Once(OrderPart, CheckOrder),
        };
        foreach (var approval in _book.Approvals.Where(a => a.Stage is ApprovalStage.Approved or ApprovalStage.Preparing))
        {
            var work = GetWork(approval);
            parts.Add(Once($"prepare {approval.Version}", () => Prepare(work)));
        }

        return Task.WhenAll(parts);
    }

    /// <summary>
    /// Whether nothing is under way until the clock moves on.
    /// </summary>
    public bool IsIdle => _busy == 0;

    #endregion

    public override void Initialize()
    {
        base.Initialize();

        if (_manager.Marks is { } marks)
        {
            // Stop in the panel also ends the programs beside the game, and nothing that they say then may be believed.
            var stop = new CancellationTokenSource();
            _stopHandler = new DatabaseGateHost().OnStop(stop.Cancel);
            Host = new UpdateHost(marks, Log, stop: stop.Token);
        }

        try
        {
            Keys = ReleaseKeys.BuiltIn();
        }
        catch (FormatException e)
        {
            Log.Error($"No update can be checked: {e.Message}");
        }

        _manager.FirstUpdate += OnFirstUpdate;
        _manager.LeavingFailed += OnLeavingFailed;
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevel);
        Subs.CVar(_cfg, UpdateCVars.Watch, OnWatchChanged);
        Subs.CVar(_cfg, UpdateCVars.Webhook, _ => OnFilesChanged());
        Subs.CVar(_cfg, CCVars.DiscordAhelpMention, _ => OnFilesChanged());
        Subs.CVar(_cfg, ClerkCVars.StaffActions, _ => OnStaffActions());
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _manager.FirstUpdate -= OnFirstUpdate;
        _manager.LeavingFailed -= OnLeavingFailed;
        _stopHandler?.Dispose();
        _stopHandler = null;
        Stop();
    }

    private void Stop()
    {
        _timer?.Dispose();
        _timer = null;
        _life?.Cancel();
        _life = null;
        foreach (var work in _works.Values)
        {
            work.Cancel.Cancel();
        }

        _works.Clear();
        _running = new Dictionary<string, Task>();
        _book = ApprovalBook.Empty;
        _bookDirty = false;
        _order = null;
        _orderThere = false;
        _endWhenGone = null;
        _nextOrderCheck = DateTimeOffset.MinValue;
        _configSum = null;
        _playersKnow = false;
        _onTrial = false;
        ForgetReleases();
        ForgetWebhook();
    }

    private UpdateOff? FindOff()
    {
        if (!_cfg.GetCVar(UpdateCVars.Watch))
            return UpdateOff.SwitchedOff;
        if (Host == null)
            return UpdateOff.NoStartScript;
        // The second: somebody has changed one of the two by hand.
        if (_info == null || _state?.Current != _info.Version)
            return UpdateOff.NoReleaseInfo;
        return Keys is not { IsEmpty: false } ? UpdateOff.NoKey : null;
    }

    private void OnFirstUpdate() => Begin(Start);

    private void Begin(Func<Task> start)
    {
        _ = Answer(async () =>
        {
            await start();
            return Yes(string.Empty);
        });
    }

    private void OnTimer()
    {
        // The last call of the timer can arrive after the shutdown.
        if (_timer != null)
            _ = Beat();
    }

    private void OnWatchChanged(bool watch)
    {
        // At the start the settings are read later.
        if (_life == null || _manager.Leaving)
            return;

        if (!watch)
        {
            foreach (var version in EndAll(ApprovalStage.Cancelled, SwitchedOff))
            {
                Tell(ResultText(_book.Get(version)!));
            }
        }

        Begin(StartAgain);
    }

    private void OnFilesChanged()
    {
        _filesDirty = true;
        ForgetWebhook();
    }

    /// <summary>
    /// Runs a part of the work, unless it is running already. An error in it is logged and goes no further.
    /// </summary>
    private Task Once(string part, Func<Task> work)
    {
        var running = _running;
        if (running.TryGetValue(part, out var old))
            return old;

        var done = new TaskCompletionSource();
        running[part] = done.Task;
        return Finish();

        async Task Finish()
        {
            _busy++;
            try
            {
                await work();
            }
            catch (OperationCanceledException)
            {
                // Cancelled, or everything has begun anew.
            }
            catch (Exception e)
            {
                Log.Error($"Error in the updates of the server, \"{part}\":\n{e}");
            }
            finally
            {
                _busy--;
                running.Remove(part);
                done.SetResult();
            }
        }
    }

    #region Files

    private void LoadApprovals()
    {
        var text = Host!.ReadApprovals();
        var old = text == null ? ApprovalBook.Empty : ApprovalRules.Read(text);
        if (old == null)
        {
            old = ApprovalBook.Empty;
            Tell(Loc.GetString("server-update-notice-damaged"));
        }

        // Without release information it is not known what runs, so nothing can be said about the approvals. They wait.
        _book = _off is UpdateOff.NoReleaseInfo ? old : ApprovalRules.AfterStart(old, _state!, Now);

        // The script carries out an order or deletes it before the game starts. One that is still there has no approval that was checked now.
        _orderThere = _state!.Ordered != null;
        if (_orderThere)
            RemoveOrder();
        if (_off == UpdateOff.SwitchedOff)
            EndAll(ApprovalStage.Cancelled, SwitchedOff);

        if (text != null && ApprovalRules.Write(_book) != text)
            SetBook(_book);

        // Only the last approval of a version. An earlier one that was cancelled has nothing to do with it.
        foreach (var approval in _book.Approvals.Where(a => ReferenceEquals(a, _book.Get(a.Version)) && old.Get(a.Version)?.Stage != a.Stage))
        {
            Tell(ResultText(approval));
            RaiseChanged(approval.Version);
        }

        if (_off == null)
        {
            var approved = _book.Get(_info!.Version) is { Stage: ApprovalStage.Installed } running ? running.By.Name : null;
            Tell(approved == null
                ? Loc.GetString("server-update-notice-running-unknown", ("version", _info.Version.ToString()))
                : Loc.GetString("server-update-notice-running", ("version", _info.Version.ToString()), ("name", approved)));
        }
    }

    /// <summary>
    /// The new state counts even if it could not be written. Then it is tried again.
    /// </summary>
    private void SetBook(ApprovalBook book)
    {
        _book = book;
        _bookDirty = !TryWrite(() => Host!.WriteApprovals(ApprovalRules.Write(book)), "approvals");
    }

    /// <summary>
    /// What the script needs to tell staff something while the game is off.
    /// </summary>
    private void WriteFiles()
    {
        if (!_filesDirty)
            return;

        var worked = TryWrite(() =>
        {
            Host!.WriteWebhook(WebhookAddress.Read(_cfg.GetCVar(UpdateCVars.Webhook)));
            Host.WriteSettings(_clerk.Number(CCVars.DiscordAhelpMention), CopyDays);
        }, "webhook and settings", quiet: _filesFailed);
        _filesDirty = _filesFailed = !worked;
    }

    /// <returns>False if the disk is full or can't be written.</returns>
    private bool TryWrite(Action write, string what, bool quiet = false)
    {
        try
        {
            write();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not the text of the error: it is not ours.
            if (!quiet)
                Log.Warning($"A file for the start script could not be changed ({what}): {e.GetType().Name}");
            return false;
        }
    }

    #endregion

    #region Notices to staff

    /// <summary>
    /// Tells staff something: admins in the game now, the staff log on Discord as soon as it works, and the admin log.
    /// </summary>
    /// <param name="text">Our own text. Names in it stay as they are, they are cleaned for Discord later.</param>
    private void Tell(string text)
    {
        Log.Info(text);
        _notices.Enqueue((text, Clock.GetTimestamp()));
        _chat.SendAdminAnnouncement(text, null, AdminFlags.Server);
        SendNotices();
    }

    private void SendNotices()
    {
        while (_notices.TryPeek(out var notice))
        {
            // This writes into the admin log too.
            if (_clerk.StaffLog.Works)
                _clerk.StaffLog.Notice(notice.Text);
            else if (!_clerk.IsUsed || Clock.GetElapsedTime(notice.Since) > NoticeWait)
                _adminLog.Add(LogType.AdminCommands, LogImpact.High, $"Server updates: {notice.Text}");
            else
                return;

            _notices.Dequeue();
        }
    }

    #endregion

    private void RaiseChanged(UpdateVersion version) => Changed?.Invoke(version);

    private void RaiseFound(UpdateReport report) => Found?.Invoke(report);
}
