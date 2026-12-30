// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Server._GraveShift.Updates;

/// <summary>
/// Why the server does not look for updates.
/// </summary>
public enum UpdateOff : byte
{
    /// <summary>The server is not up yet, so nothing is known.</summary>
    Starting,

    /// <summary>"graveshift.update.watch" is off.</summary>
    SwitchedOff,

    /// <summary>The server was not started with start.sh.</summary>
    NoStartScript,

    /// <summary>build.json or release-info.json is missing: the running version is not one of our releases.</summary>
    NoReleaseInfo,

    /// <summary>The running version has no public key in it, so it can't check a release.</summary>
    NoKey,
}

/// <summary>
/// What staff see about a release: on the card on Discord and in the command "serverupdate".
/// </summary>
public enum UpdateStep : byte
{
    /// <summary>A new release that nobody has approved.</summary>
    New,

    /// <summary>Its signature or contents are wrong, see <see cref="UpdateReport.Problem"/>. It can't be installed.</summary>
    Rejected,

    Approved,
    Downloading,

    /// <summary>It is being unpacked and checked, and the copy of the database is tried.</summary>
    Checking,

    /// <summary>The order is there. It goes in after the round, when the server is empty, or at the next start for any other reason.</summary>
    Ready,

    /// <summary>It is approved, but something is not right now, see <see cref="UpdateReport.Holds"/>. There is no order.</summary>
    OnHold,

    /// <summary>The server is ending for it. Too late to cancel.</summary>
    Installing,

    /// <summary>It is the running version, but has not proved itself yet.</summary>
    OnTrial,

    Installed,
    NotInstalled,

    /// <summary>It ended early twice.</summary>
    Failed,
    TakenBack,
    Cancelled,
    Replaced,
    Interrupted,
}

/// <summary>
/// Why an approved update has to wait. When all of it is gone, it goes on by itself.
/// </summary>
public enum UpdateHold : byte
{
    /// <summary>Whoever approved it has no right "Server" any more, no confirmed link, or is banned. Or this can't be read now.</summary>
    Approver,

    /// <summary>Approved on Discord, and staff actions from there are stopped ("clerkstop").</summary>
    StaffActions,

    /// <summary>Approved on Discord, and the staff log does not work.</summary>
    StaffLog,

    /// <summary>The webhook is not set or does not work.</summary>
    Webhook,

    /// <summary>It is not known how much space the panel allows.</summary>
    DiskLimit,

    /// <summary>Not enough space.</summary>
    Space,

    /// <summary>The database can't be asked, or it has changed in a way that the update does not fit any more.</summary>
    Database,

    /// <summary>A file could not be written.</summary>
    Disk,

    /// <summary>The running version is still on trial.</summary>
    Trial,
}

/// <summary>
/// Everything there is to say about one release.
/// </summary>
public sealed record UpdateReport
{
    public required UpdateVersion Version { get; init; }

    public required UpdateStep Step { get; init; }

    /// <summary>
    /// Null if it was rejected, or if it is not on GitHub any more or can't be read there now.
    /// </summary>
    public SignedRelease? Release { get; init; }

    public ReleaseProblem? Problem { get; init; }

    /// <summary>
    /// What it would do with the database. Null if that is not known yet.
    /// </summary>
    public DatabaseChange? Database { get; init; }

    /// <summary>
    /// The changes that the running version does not have, newest first.
    /// </summary>
    public IReadOnlyList<ReleaseChange> Changes { get; init; } = [];

    /// <summary>
    /// Settings that the owner's config lacks, by name. Only known once the version is unpacked.
    /// </summary>
    public IReadOnlyList<string> NewSettings { get; init; } = [];

    /// <summary>
    /// The last approval, also one that has ended.
    /// </summary>
    public UpdateApproval? Approval { get; init; }

    /// <summary>
    /// How much is downloaded, from 0 to 100. Only for <see cref="UpdateStep.Downloading"/>.
    /// </summary>
    public int? Percent { get; init; }

    public IReadOnlyList<UpdateHold> Holds { get; init; } = [];

    /// <summary>
    /// It was installed before and has failed or was taken back.
    /// </summary>
    public BlockedVersion? Blocked { get; init; }

    /// <summary>
    /// The step in one sentence for staff, such as "On hold: the webhook does not work." No formatting.
    /// </summary>
    public required string Text { get; init; }

    /// <summary>
    /// What <see cref="UpdateQuestion.Warning"/> would say now. Null: nothing, or it can't be installed.
    /// </summary>
    public string? Warning { get; init; }

    public bool CanInstall { get; init; }

    public bool CanCancel { get; init; }
}

/// <summary>
/// The state of everything at one moment.
/// </summary>
public sealed record UpdateOverview
{
    /// <summary>
    /// Null if the server looks for updates.
    /// </summary>
    public UpdateOff? Off { get; init; }

    /// <summary>
    /// Null if the server does not come from one of our releases.
    /// </summary>
    public UpdateVersion? Running { get; init; }

    /// <summary>
    /// What the running version says about itself.
    /// </summary>
    public ReleaseInfo? RunningInfo { get; init; }

    /// <summary>
    /// Whether the running version has not proved itself yet.
    /// </summary>
    public bool OnTrial { get; init; }

    /// <summary>
    /// When GitHub has answered last. Null: not since the start.
    /// </summary>
    public DateTimeOffset? LastCheck { get; init; }

    /// <summary>
    /// What went wrong at the last try. Null: nothing.
    /// </summary>
    public ReleaseSourceError? LastError { get; init; }

    public WebhookState Webhook { get; init; }

    /// <summary>
    /// What the panel allows in MB, as in the setting: -1 = unknown, 0 = no limit.
    /// </summary>
    public int DiskLimitMb { get; init; }

    public DiskSpace? Space { get; init; }

    /// <summary>
    /// The releases that are newer than the running one or have an active approval, newest first.
    /// </summary>
    public IReadOnlyList<UpdateReport> Releases { get; init; } = [];
}

/// <summary>
/// What came of something that staff wanted.
/// </summary>
/// <param name="Text">For the person who asked, in one or two sentences. No formatting.</param>
public sealed record UpdateAnswer(bool Done, string Text);

/// <summary>
/// What has to be confirmed before a version is installed.
/// </summary>
/// <param name="Refused">Why it can't be approved now. Null: it can.</param>
/// <param name="Warning">
/// It needs a second, red confirmation, and this is what it has to say: the version has failed or was taken back before, or the running
/// version is still on trial. Null: one confirmation is enough.
/// </param>
public sealed record UpdateQuestion(UpdateReport? Report, string? Refused, string? Warning)
{
    /// <summary>
    /// What is approved. It goes back into <see cref="ServerUpdateSystem.Install"/>, so that nobody gets another file than the one they saw.
    /// </summary>
    public string? Sha256 => Report?.Release?.Sha256;
}
