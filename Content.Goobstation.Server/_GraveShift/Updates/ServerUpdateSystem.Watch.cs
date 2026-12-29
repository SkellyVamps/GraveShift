// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Updates;
using Content.Server.Database;

namespace Content.Goobstation.Server._GraveShift.Updates;

// Looks for new releases and at the webhook. Nothing that comes from GitHub is used before its signature was checked.
public sealed partial class ServerUpdateSystem
{
    private const string WatchPart = "watch";
    private const string WebhookPart = "webhook";

    private static readonly TimeSpan WatchInterval = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan WebhookInterval = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The longest pause after failures, unless GitHub names a later time.
    /// </summary>
    private static readonly TimeSpan LongestPause = TimeSpan.FromHours(1);

    /// <summary>
    /// GitHub's limit counts by the hour. A later time than this is a mistake.
    /// </summary>
    private static readonly TimeSpan LongestLimit = TimeSpan.FromHours(2);

    /// <summary>
    /// Anybody who controls the page on GitHub can make releases that are not accepted, as many as they want. Staff hear of them so often.
    /// </summary>
    private static readonly TimeSpan RejectedInterval = TimeSpan.FromDays(1);

    /// <summary>
    /// What is known about a release that is newer than the running version, or approved.
    /// </summary>
    private sealed class KnownRelease
    {
        /// <summary>Null as long as it could not be read, and when it was rejected or is gone.</summary>
        public SignedRelease? Release;
        public ReleaseProblem? Problem;
        public DatabaseChange? Database;

        /// <summary>Staff have heard that it can be installed.</summary>
        public bool Announced;

        /// <summary>Staff have heard that it is not accepted.</summary>
        public bool RejectionTold;
    }

    private readonly record struct ReadResult(SignedRelease? Release, ReleaseProblem? Problem, ReleaseSourceException? Error);

    private readonly Dictionary<UpdateVersion, KnownRelease> _known = new();

    /// <summary>
    /// What GitHub has listed last. Only from there something can be approved.
    /// </summary>
    private HashSet<UpdateVersion> _listed = new();
    private DateTimeOffset _nextWatch;
    private DateTimeOffset _nextRejectedNotice;

    /// <summary>
    /// GitHub has asked us to wait until then.
    /// </summary>
    private DateTimeOffset _pausedUntil;
    private int _watchFailures;
    private DateTimeOffset? _lastCheck;
    private ReleaseSourceError? _lastError;

    private WebhookAddress? _webhookAddress;
    private WebhookState _webhook = WebhookState.NoAnswer;
    private DateTimeOffset _nextWebhook;

    private void ForgetReleases()
    {
        _known.Clear();
        _listed.Clear();
        _nextWatch = DateTimeOffset.MinValue;
        _nextRejectedNotice = DateTimeOffset.MinValue;
        _pausedUntil = DateTimeOffset.MinValue;
        _watchFailures = 0;
        _lastCheck = null;
        _lastError = null;
    }

    private void ForgetWebhook()
    {
        _webhookAddress = null;
        _webhook = WebhookState.NoAnswer;
        _nextWebhook = DateTimeOffset.MinValue;
    }

    private async Task Watch()
    {
        if (Now < _nextWatch || Now < _pausedUntil)
            return;

        var life = _life!.Token;
        IReadOnlyList<UpdateVersion> list;
        try
        {
            list = await Source.List(life);
        }
        catch (ReleaseSourceException e)
        {
            life.ThrowIfCancellationRequested();
            NoteFailure(e);
            return;
        }

        life.ThrowIfCancellationRequested();
        _listed = list.ToHashSet();
        var steps = await ReadSteps(life);
        life.ThrowIfCancellationRequested();

        // Oldest first, so that staff see them in the right order.
        var newer = list.Where(v => v > _info!.Version).Distinct().Order().ToList();
        foreach (var version in newer)
        {
            var known = Known(version);
            if (known.Release == null)
            {
                var read = await ReadRelease(version, life);
                if (read.Error is { Error: not ReleaseSourceError.Gone } error)
                {
                    NoteFailure(error);
                    return;
                }

                if (read.Error != null)
                    continue;
            }

            // Rejected ones are told together, see TellRejected.
            if (known.Release is not { } release)
                continue;

            if (steps != null)
                known.Database = DatabaseChange.Compare(steps, release.Info, _info!);
            if (known.Announced)
                continue;

            known.Announced = true;
            Tell(Loc.GetString("server-update-notice-found", ("version", version.ToString()), ("built", BuiltFromText(release.Info))));
            if (GetReport(version) is { } report)
                RaiseFound(report);
        }

        // Taken from GitHub, or no longer among the newest. An approved one is read again before anything is done with it.
        foreach (var version in _known.Keys.Except(newer).ToList())
        {
            var old = _known[version];
            if (_book.Get(version) is { IsActive: true })
                continue;

            // Remembered, so that it does not count as new if it comes back. Not if it was never signed: of those there can be any number.
            if (old.Announced)
                _known[version] = new KnownRelease { Announced = true };
            else
                _known.Remove(version);
            if (old.Release != null || old.Problem != null)
                RaiseChanged(version);
        }

        TellRejected();
        _nextWatch = Now + WatchInterval;
        _watchFailures = 0;
        _lastCheck = Now;
        _lastError = null;
    }

    /// <summary>
    /// One notice for all releases that are not accepted, and at most one a day. The command shows them at any time.
    /// </summary>
    private void TellRejected()
    {
        var rejected = _known.Where(k => k.Value is { Problem: not null, RejectionTold: false }).OrderBy(k => k.Key).ToList();
        if (rejected.Count == 0 || Now < _nextRejectedNotice)
            return;

        _nextRejectedNotice = Now + RejectedInterval;
        foreach (var (_, known) in rejected)
        {
            known.RejectionTold = true;
        }

        var (version, first) = rejected[0];
        var why = ProblemText(first.Problem!.Value);
        Tell(rejected.Count == 1
            ? Loc.GetString("server-update-notice-rejected", ("version", version.ToString()), ("why", why))
            : Loc.GetString("server-update-notice-rejected-many", ("count", rejected.Count), ("version", version.ToString()), ("why", why)));
    }

    private void NoteFailure(ReleaseSourceException error)
    {
        _lastError = error.Error;
        _nextWatch = Now + PauseAfter(error, ++_watchFailures);
        Log.Info($"The releases could not be read ({error.Error}). Next try in {Minutes(_nextWatch - Now)} minutes.");
    }

    /// <summary>
    /// How long to wait after a failure: until GitHub allows it again, or 1, 2, 4 ... minutes.
    /// </summary>
    private TimeSpan PauseAfter(ReleaseSourceException error, int failures)
    {
        if (error.Error != ReleaseSourceError.RateLimited)
            return Doubled(failures, LongestPause);

        var pause = error.RetryAt is { } at ? at - Now : LongestPause;
        pause = pause < CheckInterval ? CheckInterval : pause > LongestLimit ? LongestLimit : pause;
        _pausedUntil = Now + pause;
        return pause;
    }

    private static TimeSpan Doubled(int failures, TimeSpan longest)
    {
        var pause = TimeSpan.FromMinutes(1 << Math.Clamp(failures - 1, 0, 10));
        return pause < longest ? pause : longest;
    }

    private KnownRelease Known(UpdateVersion version)
    {
        if (!_known.TryGetValue(version, out var known))
            _known[version] = known = new KnownRelease();
        return known;
    }

    /// <summary>
    /// Downloads the two small files of a release and checks them. Every time anew, because somebody could exchange them.
    /// </summary>
    private async Task<ReadResult> ReadRelease(UpdateVersion version, CancellationToken cancel)
    {
        ReadResult result;
        try
        {
            var files = await Source.Read(version, cancel);
            result = new ReadResult(SignedRelease.Open(version, files.Info, files.Signature, Keys!), null, null);
        }
        catch (ReleaseRejectedException e)
        {
            result = new ReadResult(null, e.Problem, null);
        }
        catch (ReleaseSourceException e) when (e.Error == ReleaseSourceError.Unreadable)
        {
            result = new ReadResult(null, ReleaseProblem.Unreadable, null);
        }
        catch (ReleaseSourceException e)
        {
            result = new ReadResult(null, null, e);
        }

        cancel.ThrowIfCancellationRequested();
        if (result.Error is { Error: not ReleaseSourceError.Gone })
            return result;

        var known = Known(version);
        var changed = known.Release?.Sha256 != result.Release?.Sha256 || known.Problem != result.Problem;
        known.Release = result.Release;
        known.Problem = result.Problem;
        if (changed)
        {
            known.Database = null;
            RaiseChanged(version);
        }

        return result;
    }

    /// <summary>
    /// Null if the database does not answer.
    /// </summary>
    private async Task<DatabaseSteps?> ReadSteps(CancellationToken cancel)
    {
        try
        {
            return await _db.GetDatabaseStepsAsync(cancel);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            // Only the kind of the error: its text can name the user of the database.
            Log.Warning($"The database could not be asked for its steps: {e.GetType().Name}");
            return null;
        }
    }

    /// <summary>
    /// Asks whether the webhook works, if that is due. The start script can only tell staff something through it.
    /// </summary>
    /// <param name="now">Ask in any case.</param>
    /// <returns>What is known now. If Discord does not answer, what it said before still counts, but not for <paramref name="now"/>.</returns>
    private async Task<WebhookState> AskWebhook(bool now)
    {
        var life = _life!.Token;
        var text = _cfg.GetCVar(UpdateCVars.Webhook);
        if (WebhookAddress.Read(text) is not { } address)
        {
            _webhookAddress = null;
            _nextWebhook = DateTimeOffset.MinValue;
            return _webhook = string.IsNullOrWhiteSpace(text) ? WebhookState.Missing : WebhookState.WrongAddress;
        }

        if (!now && address == _webhookAddress && Now < _nextWebhook)
            return _webhook;

        var answer = await Webhook.Check(address, life);
        life.ThrowIfCancellationRequested();
        NoteWebhook(address, answer);
        return now ? answer : _webhook;
    }

    private void NoteWebhook(WebhookAddress address, WebhookState answer)
    {
        // The setting was changed while Discord thought about the old one.
        if (address != WebhookAddress.Read(_cfg.GetCVar(UpdateCVars.Webhook)))
            return;

        if (address != _webhookAddress)
            _webhook = WebhookState.NoAnswer;
        _webhookAddress = address;
        if (answer == WebhookState.NoAnswer)
        {
            _nextWebhook = Now + CheckInterval;
            return;
        }

        if (answer == WebhookState.Gone && _webhook != WebhookState.Gone)
            Tell(Loc.GetString("server-update-notice-webhook"));
        _webhook = answer;
        _nextWebhook = Now + WebhookInterval;
    }
}
