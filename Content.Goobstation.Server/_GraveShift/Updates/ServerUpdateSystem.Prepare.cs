// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Updates;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Discord;
using Content.Shared.Administration;

namespace Content.Goobstation.Server._GraveShift.Updates;

// From the approval to the order for the start script, and back when something is not right any more.
public sealed partial class ServerUpdateSystem
{
    private const string OrderPart = "order";

    // The words for UpdateApproval.Why that are ours. Those of the script are in not_installed there.
    private const string SwitchedOff = "switched-off";
    private const string ReleaseGone = "gone";
    private const string ReleaseChanged = "changed";
    private const string DownloadFailed = "download";
    private const string WrongFile = "wrong-file";
    private const string WrongContents = "wrong-contents";
    private const string OtherDotnet = "dotnet";
    private const string TryCopyFailed = "try-copy";
    private const string DatabaseFormat = "database-format";

    /// <summary>
    /// How often a download that broke off is repeated, after 1, 2, 4 ... minutes.
    /// </summary>
    private const int DownloadRepeats = 5;

    /// <summary>
    /// Kept free for logs and replays until the round ends, as in fetch-update.sh.
    /// </summary>
    private const long ReserveMb = 1024;

    /// <summary>
    /// After a download that had not enough space or could not write. It counts all files each time.
    /// </summary>
    private static readonly TimeSpan DiskInterval = TimeSpan.FromMinutes(10);

    /// <summary>
    /// What is under way for an active approval. Only in memory: after a restart everything is looked at again.
    /// </summary>
    private sealed class Work(UpdateVersion version, string sha256)
    {
        public readonly UpdateVersion Version = version;
        public readonly string Sha256 = sha256;
        public readonly CancellationTokenSource Cancel = new();

        public SignedRelease? Release;

        /// <summary>The version lies there completely.</summary>
        public bool Unpacked;

        /// <summary>What the trial copy has measured.</summary>
        public CopySize? Copy;

        public IReadOnlyList<string> NewSettings = [];
        public IReadOnlyList<UpdateHold> Holds = [];

        /// <summary>The last holds that there were. Unlike <see cref="Holds"/> they stay while everything is tried again.</summary>
        public IReadOnlyList<UpdateHold> LastHolds = [];

        /// <summary>Staff have heard of <see cref="LastHolds"/>.</summary>
        public bool HoldTold;

        public bool Fetching;
        public FetchProgress Progress;
        public int? ShownPercent;

        /// <summary>Its download was ended together with that of another version, which is no failure.</summary>
        public bool Disturbed;

        public int FetchFailures;
        public int ReadFailures;
        public DateTimeOffset Next;
    }

    /// <summary>
    /// What an update is checked for.
    /// </summary>
    private enum Need : byte
    {
        Download,
        Order,

        /// <summary>The order is there. Short interruptions that say nothing do no harm, or players would hear one thing after another.</summary>
        Waiting,
    }

    private readonly Dictionary<UpdateVersion, Work> _works = new();
    private int _cleaning;

    /// <summary>
    /// Trial copies that are running. They need update/db, and only one may run at a time.
    /// </summary>
    private int _copying;

    /// <summary>
    /// The order that was written and for which the server restarts.
    /// </summary>
    private UpdateOrder? _order;

    /// <summary>
    /// Whether update/ready may be there. Without <see cref="_order"/> it must go, and could not be deleted yet.
    /// </summary>
    private bool _orderThere;

    /// <summary>
    /// How the approval ends as soon as its order is gone. Null: it goes on hold.
    /// </summary>
    private (UpdateVersion Version, ApprovalStage Stage, string? Why)? _endWhenGone;

    private DateTimeOffset _nextOrderCheck;

    /// <summary>
    /// Whether update/db, with the password, may be there.
    /// </summary>
    private bool _databaseThere;

    /// <summary>
    /// The checksum of the [database] lines with which this server has started. An order for other ones could lead to a wrong database.
    /// </summary>
    private string? _configSum;

    /// <summary>
    /// It was read at the start. When the main switch is changed later, this still counts.
    /// </summary>
    private Task<string?>? _startSum;

    private Work GetWork(UpdateApproval approval)
    {
        if (!_works.TryGetValue(approval.Version, out var work))
            _works[approval.Version] = work = new Work(approval.Version, approval.Sha256);
        return work;
    }

    private void DropWork(UpdateVersion version)
    {
        if (_works.Remove(version, out var work))
            work.Cancel.Cancel();
    }

    /// <summary>
    /// Takes an approval as far as it can go now.
    /// </summary>
    private async Task Prepare(Work work)
    {
        if (Now < work.Next || _cleaning > 0)
            return;

        try
        {
            await PrepareInside(work);
        }
        finally
        {
            CleanDatabase();
        }
    }

    private async Task PrepareInside(Work work)
    {
        var version = work.Version;
        var cancel = work.Cancel.Token;
        if (EndIfOld(version) || work.Release == null && !await ReadAgain(work))
            return;

        // Nothing is downloaded for somebody who may not have it installed.
        if (await PutOnHold(work, Need.Download))
            return;

        if (Approval(work).Stage == ApprovalStage.Approved)
            SetBook(ApprovalRules.Prepare(_book, version));

        if (!work.Unpacked && !await Fetch(work))
            return;

        var steps = await ReadSteps(cancel);
        cancel.ThrowIfCancellationRequested();
        if (steps == null)
        {
            SetHolds(work, [UpdateHold.Database]);
            return;
        }

        var change = DatabaseChange.Compare(steps, work.Release!.Info, _info!);
        Known(version).Database = change;
        if (change is { CanInstall: true, NeedsCopy: true } && work.Copy == null && !await TryCopy(work, steps.PostgresMajor!.Value))
            return;

        // The release once more, then everything else. After the last answer nothing waits until the order is written.
        if (!await ReadAgain(work) || await PutOnHold(work, Need.Order))
            return;

        WriteOrder(work, change, steps.PostgresMajor);
    }

    /// <summary>
    /// The approval as it is now. Somebody else can have approved the version again in the meantime.
    /// </summary>
    private UpdateApproval Approval(Work work)
    {
        work.Cancel.Token.ThrowIfCancellationRequested();
        return _book.Get(work.Version) is { IsActive: true } approval ? approval : throw new OperationCanceledException();
    }

    private bool EndIfOld(UpdateVersion version)
    {
        if (_book.Get(version) is not { IsActive: true } approval || !ApprovalRules.IsTooOld(approval, Now))
            return false;

        Fail(version, ApprovalRules.TooOld);
        return true;
    }

    /// <summary>
    /// Reads the release again and compares it with what was approved.
    /// </summary>
    private async Task<bool> ReadAgain(Work work)
    {
        if (Now < _pausedUntil)
        {
            work.Next = _pausedUntil;
            return false;
        }

        var read = await ReadRelease(work.Version, work.Cancel.Token);
        if (read.Release is { } release && release.Sha256 == work.Sha256)
        {
            work.Release = release;
            work.ReadFailures = 0;
            return true;
        }

        if (read.Error is { Error: not ReleaseSourceError.Gone } error)
            work.Next = Now + PauseAfter(error, ++work.ReadFailures);
        else
            Fail(work.Version, read.Error != null ? ReleaseGone : ReleaseChanged);
        return false;
    }

    #region Download and trial copy

    private async Task<bool> Fetch(Work work)
    {
        var request = new FetchRequest(
            work.Release!,
            work.Copy?.Megabytes ?? 0,
            _cfg.GetCVar(UpdateCVars.DiskLimitMb),
            Math.Max(0, _cfg.GetCVar(UpdateCVars.DownloadKbPerSecond)),
            VersionsToKeep());
        if (request.LimitMb < 0)
        {
            SetHolds(work, [UpdateHold.DiskLimit]);
            return false;
        }

        FetchResult result;
        work.Disturbed = false;
        work.Fetching = true;
        work.Progress = default;
        work.ShownPercent = null;
        RaiseChanged(work.Version);
        try
        {
            result = await Host!.Fetch(request, work.Cancel.Token);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            result = FetchResult.Disk;
        }
        finally
        {
            work.Fetching = false;
        }

        work.Cancel.Token.ThrowIfCancellationRequested();
        Log.Info($"Download of {work.Version}: {result}");
        switch (result)
        {
            case FetchResult.Ready:
                work.Unpacked = true;
                work.FetchFailures = 0;
                work.NewSettings = Host!.GetNewSettings(work.Version);
                RaiseChanged(work.Version);
                return true;
            case FetchResult.NoSpace:
                SetHolds(work, [UpdateHold.Space]);
                work.Next = Now + DiskInterval;
                return false;
            case FetchResult.Disk:
                SetHolds(work, [UpdateHold.Disk]);
                work.Next = Now + DiskInterval;
                return false;
            case FetchResult.WrongFile:
                Fail(work.Version, WrongFile);
                return false;
            case FetchResult.WrongContents:
                Fail(work.Version, WrongContents);
                return false;
            case FetchResult.OtherDotnet:
                Fail(work.Version, OtherDotnet);
                return false;
            case FetchResult.AlreadyRunning:
                work.Next = Now + CheckInterval;
                break;
            default:
                if (work.Disturbed)
                    work.Next = Now;
                else if (++work.FetchFailures > DownloadRepeats)
                    Fail(work.Version, DownloadFailed);
                else
                    work.Next = Now + Doubled(work.FetchFailures, LongestPause);
                break;
        }

        RaiseChanged(work.Version);
        return false;
    }

    /// <summary>
    /// The folders that a download must not delete.
    /// </summary>
    private List<UpdateVersion> VersionsToKeep()
    {
        return _book.Approvals.Where(a => a.IsActive).Select(a => (UpdateVersion?) a.Version)
            .Append(_info!.Version).Append(_state!.Current).Append(_state.Previous)
            .OfType<UpdateVersion>().Distinct().ToList();
    }

    /// <summary>
    /// A whole copy of the database that is only counted. It shows now whether the real one will work, and how long it takes.
    /// </summary>
    private async Task<bool> TryCopy(Work work, int major)
    {
        if (_db.PostgresSettings is not { } settings)
        {
            SetHolds(work, [UpdateHold.Database]);
            return false;
        }

        if (_copying > 0)
        {
            work.Next = Now + CheckInterval;
            return false;
        }

        try
        {
            _databaseThere = true;
            Host!.WriteDatabase(settings, major);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SetHolds(work, [UpdateHold.Disk]);
            return false;
        }
        catch (ArgumentException)
        {
            Fail(work.Version, DatabaseFormat);
            return false;
        }

        _copying++;
        try
        {
            RaiseChanged(work.Version);
            work.Copy = await Host.TryCopy(work.Cancel.Token);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            work.Copy = null;
        }
        finally
        {
            _copying--;
        }

        work.Cancel.Token.ThrowIfCancellationRequested();
        if (work.Copy != null)
            return true;

        Fail(work.Version, TryCopyFailed);
        return false;
    }

    /// <summary>
    /// The file with the password only stays as long as the script needs it.
    /// </summary>
    private void CleanDatabase()
    {
        if (_databaseThere && _copying == 0 && _order?.Copy == null && !_manager.Leaving && Host is { } host)
            _databaseThere = !TryWrite(host.DeleteDatabase, "database");
    }

    /// <summary>
    /// Ends all downloads and deletes what was made of a version. Another download goes on afterwards.
    /// </summary>
    private async Task<bool> Clean(UpdateVersion version)
    {
        _cleaning++;
        foreach (var other in _works.Values.Where(w => w.Fetching))
        {
            other.Disturbed = true;
        }

        try
        {
            return await Host!.CancelFetch(version);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            return false;
        }
        finally
        {
            _cleaning--;
        }
    }

    private void ShowProgress()
    {
        foreach (var work in _works.Values.Where(w => w.Fetching).ToList())
        {
            work.Progress = Host!.GetProgress(work.Version);
            // Below 0: it is being unpacked.
            var percent = work.Progress.Unpacking ? -1 : Percent(work);
            if (percent == work.ShownPercent)
                continue;

            work.ShownPercent = percent;
            RaiseChanged(work.Version);
        }
    }

    private static int? Percent(Work work)
    {
        return work.Progress.Bytes is { } bytes && work.Release is { } release ? (int) Math.Clamp(bytes * 100 / release.Size, 0, 100) : null;
    }

    #endregion

    #region Checks

    /// <summary>
    /// Looks whether something is not right, and notes it.
    /// </summary>
    /// <returns>True if the update has to wait.</returns>
    private async Task<bool> PutOnHold(Work work, Need need)
    {
        var holds = await FindHolds(work, need);
        // If only the first checks are fine, the others can still say no.
        if (holds.Count > 0 || need == Need.Order || !work.Unpacked)
            SetHolds(work, holds);
        return holds.Count > 0;
    }

    /// <summary>
    /// Everything that has to be right now. What needs no waiting comes last, so that it counts at the very moment.
    /// </summary>
    private async Task<List<UpdateHold>> FindHolds(Work work, Need need)
    {
        var cancel = work.Cancel.Token;
        var holds = new HashSet<UpdateHold>();
        if (!await MayApprove(Approval(work).By))
            holds.Add(UpdateHold.Approver);
        await Once(WebhookPart, () => AskWebhook(false));
        if (_webhook != WebhookState.Works)
            holds.Add(UpdateHold.Webhook);
        cancel.ThrowIfCancellationRequested();
        if (need != Need.Download)
        {
            if (!await DatabaseFits(work, need))
                holds.Add(UpdateHold.Database);
            cancel.ThrowIfCancellationRequested();
            if (!await HasSpace(work, need))
                holds.Add(UpdateHold.Space);
            cancel.ThrowIfCancellationRequested();
        }

        var approval = Approval(work);
        if (_onTrial && approval.OverTrial != _info!.Version)
            holds.Add(UpdateHold.Trial);
        if (_filesDirty)
            holds.Add(UpdateHold.Disk);
        if (_cfg.GetCVar(UpdateCVars.DiskLimitMb) < 0)
        {
            holds.Remove(UpdateHold.Space);
            holds.Add(UpdateHold.DiskLimit);
        }

        if (approval.By.Kind == ApproverKind.Discord)
        {
            if (!_clerk.StaffActionsAllowed)
                holds.Add(UpdateHold.StaffActions);
            // The bot loses its connection for a few seconds now and then.
            if (!_clerk.StaffLog.Works && (need != Need.Waiting || _clerk.State == ClerkState.Ready || _clerk.IsAway))
                holds.Add(UpdateHold.StaffLog);
        }

        return holds.Order().ToList();
    }

    /// <summary>
    /// Whether somebody has the right "Server" now. No if that can't be read.
    /// </summary>
    private async Task<bool> MayApprove(UpdateApprover by)
    {
        try
        {
            switch (by)
            {
                case { Kind: ApproverKind.Console }:
                    return true;
                case { Kind: ApproverKind.Discord, Discord: { } discord }:
                    // This also looks for a confirmed link and for bans.
                    return await _clerk.Rights.Get(discord) is { } actor && actor.Account == by.Account && actor.Has(AdminFlags.Server);
                case { Kind: ApproverKind.Game, Account: { } account }:
                    // Somebody who has stepped down keeps the right, as on Discord.
                    var data = _players.TryGetSessionById(account, out var session) ? _admins.GetAdminData(session, includeDeAdmin: true) : null;
                    data ??= (await _admins.GetAdminDataOffline(account))?.Data;
                    return data?.HasFlag(AdminFlags.Server, includeDeAdmin: true) == true
                        && (await _db.GetBansAsync(null, account, null, null, includeUnbanned: false)).Count == 0;
                default:
                    return false;
            }
        }
        catch (Exception e)
        {
            Log.Warning($"It could not be read whether somebody still has the right to update the server: {e.GetType().Name}");
            return false;
        }
    }

    /// <summary>
    /// Whether the database and its settings are still those for which the update was prepared.
    /// </summary>
    private async Task<bool> DatabaseFits(Work work, Need need)
    {
        var cancel = work.Cancel.Token;
        var sum = await Host!.GetConfigSum(cancel);
        cancel.ThrowIfCancellationRequested();
        // Without the one from the start it is not known whether somebody has changed them since. Then only a restart helps.
        if (sum == null || sum != _configSum)
            return false;

        if (await ReadSteps(cancel) is not { } steps)
            return false;

        cancel.ThrowIfCancellationRequested();
        var change = DatabaseChange.Compare(steps, work.Release!.Info, _info!);
        Known(work.Version).Database = change;
        if (!change.CanInstall)
            return false;

        return need == Need.Waiting ? change.NeedsCopy == (_order?.Copy != null) : !change.NeedsCopy || work.Copy != null;
    }

    /// <summary>
    /// Whether the script will have room for the copy. It counts in the same way right before it.
    /// </summary>
    private async Task<bool> HasSpace(Work work, Need need)
    {
        if (await Host!.MeasureSpace(work.Cancel.Token) is not { } space)
            return false;

        _space = space;
        // While the order waits, logs and replays may use up what was kept for them.
        var needed = (work.Copy is { } copy ? copy.Megabytes * 12 / 10 + 50 : 0) + (need == Need.Waiting ? 0 : ReserveMb);
        var limit = _cfg.GetCVar(UpdateCVars.DiskLimitMb);
        return space.FreeMb >= needed && (limit == 0 || space.UsedMb + needed <= limit);
    }

    /// <param name="orderTaken">The order was there and was taken away for this.</param>
    private void SetHolds(Work work, IReadOnlyList<UpdateHold> holds, bool orderTaken = false)
    {
        var changed = !work.Holds.SequenceEqual(holds);
        work.Holds = holds;
        if (holds.Count > 0)
        {
            work.Next = Now + CheckInterval;
            var same = work.LastHolds.SequenceEqual(holds);
            work.LastHolds = holds;
            if (!same)
                work.HoldTold = false;

            // Right after the start the bot is not ready yet, and other things can be over in a moment too. So it is only told if it lasts.
            if (!work.HoldTold && (same || orderTaken))
            {
                work.HoldTold = true;
                Tell(Loc.GetString("server-update-notice-hold", ("version", work.Version.ToString()), ("why", HoldsText(holds))));
            }
        }

        if (changed || orderTaken)
            RaiseChanged(work.Version);
    }

    #endregion

    #region The order. Nothing in here waits for anything.

    private void WriteOrder(Work work, DatabaseChange change, int? major)
    {
        var approval = Approval(work);
        if (_manager.Leaving)
            return;

        // An order that could not be deleted yet belongs to nobody. It is replaced here.
        var before = _book.Spent;
        var book = ApprovalRules.Spend(_book, work.Version);
        if (!TryWrite(() => Host!.WriteApprovals(ApprovalRules.Write(book)), "approvals"))
        {
            SetHolds(work, [UpdateHold.Disk]);
            return;
        }

        var replaced = _book.Approvals.Where(a => a.IsActive && a.Version != work.Version && book.Get(a.Version) is { IsActive: false }).ToList();
        _book = book;
        _bookDirty = false;
        _endWhenGone = null;
        foreach (var old in replaced)
        {
            DropWork(old.Version);
        }

        var order = new UpdateOrder(
            work.Version,
            approval.Sha256,
            _configSum!,
            _db.DatabaseIdentity,
            _cfg.GetCVar(UpdateCVars.DiskLimitMb),
            approval.At,
            change.NeedsCopy ? work.Copy : null);
        var written = false;
        try
        {
            written = TryWrite(() =>
            {
                if (order.Copy != null)
                {
                    _databaseThere = true;
                    Host!.WriteDatabase(_db.PostgresSettings!, major!.Value);
                }

                _orderThere = true;
                Host!.WriteOrder(order);
            }, "order");
        }
        finally
        {
            _order = order;
            var delay = TimeSpan.FromMinutes(Math.Max(0, _cfg.GetCVar(UpdateCVars.EmptyMinutes)));
            if (!written || !_manager.SetUpdate(work.Version.ToString(), delay))
                TakeOrder(work, [UpdateHold.Disk]);
        }

        foreach (var old in replaced)
        {
            RaiseChanged(old.Version);
        }

        if (_order == null)
            return;

        work.LastHolds = [];
        work.HoldTold = false;
        _nextOrderCheck = Now + CheckInterval;
        CleanDatabase();
        Tell(Loc.GetString(before != null ? "server-update-notice-ready-instead" : "server-update-notice-ready",
            ("version", work.Version.ToString()), ("name", approval.By.Name), ("before", before?.Version.ToString() ?? string.Empty)));
        TellReady(work.Version, order.Copy is { } copy ? TimeSpan.FromSeconds(copy.Seconds) : null);
        RaiseChanged(work.Version);
    }

    /// <summary>
    /// Looks every minute whether the order may stay.
    /// </summary>
    private async Task CheckOrder()
    {
        if (_order is not { } order || Now < _nextOrderCheck || !_works.TryGetValue(order.Version, out var work) || EndIfOld(order.Version))
            return;

        _nextOrderCheck = Now + CheckInterval;
        var holds = await FindHolds(work, Need.Waiting);
        if (_order == order && holds.Count > 0)
            TakeOrder(work, holds);
    }

    /// <summary>
    /// The stop switch is meant for a stolen account, so it does not wait for the next check. The other way round the next check does it.
    /// </summary>
    private void OnStaffActions()
    {
        if (!_clerk.StaffActionsAllowed
            && _order is { } order
            && _book.Get(order.Version)?.By.Kind == ApproverKind.Discord
            && _works.TryGetValue(order.Version, out var work))
            TakeOrder(work, [UpdateHold.StaffActions]);
    }

    /// <summary>
    /// Takes the order and the restart back, until the reason is gone.
    /// </summary>
    private void TakeOrder(Work work, IReadOnlyList<UpdateHold> holds)
    {
        if (_manager.Leaving)
            return;

        _order = null;
        var gone = RemoveOrder();
        _manager.ClearUpdate();
        CleanDatabase();
        SetHolds(work, gone ? holds : holds.Append(UpdateHold.Disk).Distinct().Order().ToList(), orderTaken: true);
        TellPutOff();
    }

    /// <summary>
    /// Deletes update/ready. As long as that does not work, every beat tries it again, and the approval stays spent.
    /// </summary>
    private bool RemoveOrder()
    {
        if (!TryWrite(() => Host!.DeleteOrder(), "order"))
            return false;

        _orderThere = false;
        if (_book.Spent is not { } spent)
            return true;

        var end = _endWhenGone;
        _endWhenGone = null;
        if (end is { } how && how.Version == spent.Version)
        {
            SetBook(ApprovalRules.End(_book, spent.Version, how.Stage, how.Why));
            DropWork(spent.Version);
        }
        else
        {
            SetBook(ApprovalRules.Hold(_book, spent.Version));
        }

        RaiseChanged(spent.Version);
        return true;
    }

    private void OnLeavingFailed(string release)
    {
        if (_order is { } order && order.Version.ToString() == release && _works.TryGetValue(order.Version, out var work))
            TakeOrder(work, [UpdateHold.Disk]);
    }

    /// <summary>
    /// Ends an active approval, and takes its order away if there is one.
    /// </summary>
    /// <returns>False if the order could not be deleted yet, so that it can still be carried out.</returns>
    private bool End(UpdateVersion version, ApprovalStage stage, string? why = null)
    {
        if (_manager.Leaving || _book.Get(version) is not { IsActive: true } approval)
            return true;

        if (approval.Stage != ApprovalStage.Spent)
        {
            SetBook(ApprovalRules.End(_book, version, stage, why));
            DropWork(version);
            CleanDatabase();
            RaiseChanged(version);
            return true;
        }

        _order = null;
        _endWhenGone = (version, stage, why);
        var gone = RemoveOrder();
        _manager.ClearUpdate();
        CleanDatabase();
        if (!gone)
            SetHolds(GetWork(approval), [UpdateHold.Disk]);
        TellPutOff();
        return gone;
    }

    /// <returns>All that were active.</returns>
    private List<UpdateVersion> EndAll(ApprovalStage stage, string why)
    {
        var active = _book.Approvals.Where(a => a.IsActive).Select(a => a.Version).ToList();
        foreach (var version in active)
        {
            End(version, stage, why);
        }

        return active;
    }

    private void Fail(UpdateVersion version, string why)
    {
        End(version, ApprovalStage.NotInstalled, why);
        Tell(Loc.GetString("server-update-notice-failed", ("version", version.ToString()), ("why", WhyText(why))));
    }

    #endregion
}
