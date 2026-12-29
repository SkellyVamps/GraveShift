// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Common._GraveShift.Updates;

namespace Content.Goobstation.Server._GraveShift.Updates;

// What staff see: the state of everything, in values for the card and in words.
public sealed partial class ServerUpdateSystem
{
    private DiskSpace? _space;

    public UpdateOverview GetOverview()
    {
        var versions = _known.Keys.Concat(_book.Approvals.Where(a => a.IsActive).Select(a => a.Version))
            .Where(v => _info == null || v > _info.Version)
            .Distinct().OrderDescending();
        return new UpdateOverview
        {
            Off = _off,
            Running = _info?.Version,
            RunningInfo = _info,
            OnTrial = _onTrial,
            LastCheck = _lastCheck,
            LastError = _lastError,
            Webhook = _webhook,
            DiskLimitMb = _cfg.GetCVar(UpdateCVars.DiskLimitMb),
            Space = _space,
            Releases = versions.Select(GetReport).OfType<UpdateReport>().ToList(),
        };
    }

    /// <summary>
    /// Null for a version that this server knows nothing about.
    /// </summary>
    public UpdateReport? GetReport(UpdateVersion version)
    {
        var known = _known.GetValueOrDefault(version);
        var approval = _book.Get(version);
        var work = _works.GetValueOrDefault(version);
        var running = version == _info?.Version;
        if (known is not ({ Release: not null } or { Problem: not null }) && approval == null && !running)
            return null;

        var step = FindStep(version, known, approval, work);
        var active = approval?.IsActive == true;
        var canInstall = known?.Release != null && known.Database?.CanInstall != false && FindRefusal(version) == null;
        return new UpdateReport
        {
            Version = version,
            Step = step,
            Release = known?.Release,
            Problem = known?.Problem,
            Database = known?.Database,
            Changes = known?.Release is { } release ? NewChanges(release.Info) : [],
            NewSettings = work?.NewSettings ?? [],
            Approval = approval,
            Percent = step == UpdateStep.Downloading && work != null ? Percent(work) : null,
            Holds = active ? work?.Holds ?? [] : [],
            Blocked = BlockedBefore(version),
            Text = StepText(version, step, known, approval, work),
            Warning = canInstall ? FindWarning(version) : null,
            CanInstall = canInstall,
            CanCancel = active && !_manager.Leaving,
        };
    }

    private UpdateStep FindStep(UpdateVersion version, KnownRelease? known, UpdateApproval? approval, Work? work)
    {
        if (version == _info?.Version)
            return _onTrial ? UpdateStep.OnTrial : UpdateStep.Installed;

        if (approval is { IsActive: true })
        {
            if (_manager.Leaving && _order?.Version == version)
                return UpdateStep.Installing;
            if (work?.Holds.Count > 0)
                return UpdateStep.OnHold;
            if (_order?.Version == version)
                return UpdateStep.Ready;
            if (work is { Fetching: true, Progress.Unpacking: false })
                return UpdateStep.Downloading;
            return work is { Fetching: true } or { Unpacked: true } ? UpdateStep.Checking : UpdateStep.Approved;
        }

        var failed = BlockedBefore(version) is { TakenBack: false };
        switch (approval?.Stage)
        {
            case ApprovalStage.Installed:
                return failed ? UpdateStep.Failed : UpdateStep.Installed;
            case ApprovalStage.TakenBack:
                return failed ? UpdateStep.Failed : UpdateStep.TakenBack;
            case ApprovalStage.NotInstalled:
                return UpdateStep.NotInstalled;
            case ApprovalStage.Cancelled:
                return UpdateStep.Cancelled;
            case ApprovalStage.Replaced:
                return UpdateStep.Replaced;
            case ApprovalStage.Interrupted:
                return UpdateStep.Interrupted;
        }

        if (known?.Problem != null)
            return UpdateStep.Rejected;
        if (BlockedBefore(version) is { TakenBack: true })
            return UpdateStep.TakenBack;
        return failed ? UpdateStep.Failed : UpdateStep.New;
    }

    private string StepText(UpdateVersion version, UpdateStep step, KnownRelease? known, UpdateApproval? approval, Work? work)
    {
        var name = approval?.By.Name ?? string.Empty;
        switch (step)
        {
            case UpdateStep.New:
                return known?.Database is { CanInstall: false } change
                    ? Loc.GetString("server-update-step-new-refused", ("why", DatabaseText(change)))
                    : Loc.GetString("server-update-step-new");
            case UpdateStep.Rejected:
                return Loc.GetString("server-update-step-rejected", ("why", ProblemText(known!.Problem!.Value)));
            case UpdateStep.Approved:
                return Loc.GetString("server-update-step-approved", ("name", name));
            case UpdateStep.Downloading:
                return Percent(work!) is { } percent
                    ? Loc.GetString("server-update-step-downloading", ("name", name), ("percent", percent.ToString()))
                    : Loc.GetString("server-update-step-download-starts", ("name", name));
            case UpdateStep.Checking:
                return Loc.GetString("server-update-step-checking", ("name", name));
            case UpdateStep.Ready:
                return Loc.GetString("server-update-step-ready", ("name", name));
            case UpdateStep.OnHold:
                return Loc.GetString("server-update-step-hold", ("why", HoldsText(work!.Holds)));
            case UpdateStep.Installing:
                return Loc.GetString("server-update-step-installing");
            case UpdateStep.OnTrial:
                return Loc.GetString("server-update-step-trial");
            case UpdateStep.Installed:
                return version == _info?.Version
                    ? Loc.GetString("server-update-step-running")
                    : Loc.GetString("server-update-step-installed");
            case UpdateStep.Failed:
                return Loc.GetString("server-update-step-failed");
            case UpdateStep.TakenBack:
                return Loc.GetString("server-update-step-taken-back");
            case UpdateStep.NotInstalled:
                return Loc.GetString("server-update-step-not-installed", ("why", WhyText(approval!.Why)));
            case UpdateStep.Cancelled:
                return approval?.Why is { } why
                    ? Loc.GetString("server-update-step-cancelled-why", ("why", WhyText(why)))
                    : Loc.GetString("server-update-step-cancelled");
            case UpdateStep.Replaced:
                return Loc.GetString("server-update-step-replaced");
            case UpdateStep.Interrupted:
                return Loc.GetString("server-update-step-interrupted");
            default:
                throw new ArgumentOutOfRangeException(nameof(step), step, null);
        }
    }

    /// <summary>
    /// What became of an approval, for the staff log.
    /// </summary>
    private string ResultText(UpdateApproval approval)
    {
        var step = FindStep(approval.Version, _known.GetValueOrDefault(approval.Version), approval, _works.GetValueOrDefault(approval.Version));
        return Loc.GetString("server-update-notice-result",
            ("version", approval.Version.ToString()),
            ("text", StepText(approval.Version, step, _known.GetValueOrDefault(approval.Version), approval, _works.GetValueOrDefault(approval.Version))));
    }

    private List<ReleaseChange> NewChanges(ReleaseInfo release)
    {
        var last = _info?.Changelog.Select(entry => entry.Id).DefaultIfEmpty(-1).Max() ?? -1;
        return release.Changelog.Where(entry => entry.Id > last).OrderByDescending(entry => entry.Id).SelectMany(entry => entry.Changes).ToList();
    }

    private string HoldsText(IReadOnlyList<UpdateHold> holds) => string.Join(' ', holds.Select(HoldText));

    public string HoldText(UpdateHold hold) => Loc.GetString("server-update-hold", ("hold", hold.ToString()));

    public string OffText(UpdateOff off) => Loc.GetString("server-update-off", ("off", off.ToString()));

    public string ProblemText(ReleaseProblem problem) => Loc.GetString("server-update-problem", ("problem", problem.ToString()));

    public string ErrorText(ReleaseSourceError error) => Loc.GetString("server-update-source-error", ("error", error.ToString()));

    public string WebhookText(WebhookState state) => Loc.GetString("server-update-webhook", ("state", state.ToString()));

    /// <summary>
    /// What an update would do with the database, or why it can't.
    /// </summary>
    public string DatabaseText(DatabaseChange change)
    {
        var text = Loc.GetString("server-update-database", ("kind", change.Kind.ToString()), ("steps", change.Steps.Count));
        return change is { Kind: DatabaseChangeKind.Steps, Changed.Count: > 0 }
            ? $"{text} {Loc.GetString("server-update-database-changed")}"
            : text;
    }

    /// <summary>
    /// Branch and commit, both from the signed file.
    /// </summary>
    public string BuiltFromText(ReleaseInfo release)
    {
        return Loc.GetString("server-update-built-from", ("branch", release.Branch), ("commit", release.Commit[..10]));
    }

    /// <param name="why">See <see cref="UpdateApproval.Why"/>.</param>
    public string WhyText(string? why) => Loc.GetString("server-update-why", ("why", why ?? string.Empty));

    private static string Minutes(TimeSpan time) => Math.Max(1, (int) Math.Ceiling(time.TotalMinutes)).ToString();
}
