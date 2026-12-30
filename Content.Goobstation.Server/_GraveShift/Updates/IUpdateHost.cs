// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._GraveShift.Database;

namespace Content.Goobstation.Server._GraveShift.Updates;

/// <summary>
/// The order for the start script, update/ready. The script carries it out at the next start, however the game ended. So it may only be there
/// while everything about it is right.
/// </summary>
/// <param name="Config">See <see cref="IUpdateHost.GetConfigSum"/>.</param>
/// <param name="Database">See <see cref="DatabaseGate.Identity"/>.</param>
/// <param name="LimitMb">What the panel allows, 0 = no limit. Never negative.</param>
/// <param name="Made">The time of the approval, not of the writing: the script refuses an order that is older than 7 days.</param>
/// <param name="Copy">What the trial copy has measured. Null if the update does not change the database.</param>
public sealed record UpdateOrder(
    UpdateVersion Version,
    string Sha256,
    string Config,
    string Database,
    int LimitMb,
    DateTimeOffset Made,
    CopySize? Copy);

/// <summary>
/// What a trial copy has measured.
/// </summary>
public readonly record struct CopySize(long Bytes, int Seconds)
{
    /// <summary>
    /// Rounded up, as the scripts want it.
    /// </summary>
    public long Megabytes => (Bytes + 1048575) / 1048576;
}

/// <summary>
/// What fetch-update.sh says at its end. The numbers are its exit codes.
/// </summary>
public enum FetchResult : byte
{
    Ready = 0,
    NoSpace = 2,
    Download = 3,
    WrongFile = 4,
    WrongContents = 5,
    OtherDotnet = 6,
    AlreadyRunning = 7,
    Disk = 8,

    /// <summary>Not from the script: it could not be started, was ended, or gave another code.</summary>
    Ended = 255,
}

/// <summary>
/// What a download is about to do.
/// </summary>
/// <param name="CopyMb">How much space the copy of the database will need. Estimated or 0 as long as nothing was measured.</param>
/// <param name="LimitMb">What the panel allows, 0 = no limit.</param>
/// <param name="KbPerSecond">0 = no limit.</param>
/// <param name="Keep">
/// All versions whose folders have to stay: the one in use, the one before it, and every one that is approved. All others are deleted.
/// </param>
public sealed record FetchRequest(SignedRelease Release, long CopyMb, int LimitMb, int KbPerSecond, IReadOnlyCollection<UpdateVersion> Keep);

/// <summary>
/// How far a download is.
/// </summary>
/// <param name="Bytes">What is there of the zip. Null if there is no part of it, before the start and after unpacking.</param>
/// <param name="Unpacking">Whether it is being unpacked and checked.</param>
public readonly record struct FetchProgress(long? Bytes, bool Unpacking);

/// <summary>
/// The space in the folder of the server, counted as the panel counts it.
/// </summary>
/// <param name="UsedMb">The sizes of all files together.</param>
/// <param name="FreeMb">What is free on the disk itself.</param>
public readonly record struct DiskSpace(long UsedMb, long FreeMb);

/// <summary>
/// What the script says in update/result.
/// </summary>
/// <param name="TakenBack">True for "taken-back", false for "not-installed".</param>
/// <param name="Why">One of the words in not_installed of start.sh, such as "copy" or "space". Null for "taken-back", or if it can't be read.</param>
public sealed record UpdateResult(UpdateVersion Version, bool TakenBack, string? Why);

/// <summary>
/// A version that has failed or was taken back, from data/updates/blocked.
/// </summary>
/// <param name="TakenBack">True if the owner went back, false if it ended early twice.</param>
public sealed record BlockedVersion(UpdateVersion Version, bool TakenBack);

/// <summary>
/// All that the start script has left for the game. It does not change while the game runs, except through the game itself.
/// </summary>
/// <param name="Current">The version in use, versions/current.txt.</param>
/// <param name="Ordered">The version in update/ready. Null if there is no order.</param>
/// <param name="Trial">The version that was installed last, update/trial/info. Can also be one that was taken back.</param>
/// <param name="Previous">The version to which going back would lead.</param>
/// <param name="OnTrial">Whether <paramref name="Current"/> has not proved itself yet.</param>
public sealed record ScriptState(
    UpdateVersion? Current,
    UpdateVersion? Ordered,
    UpdateResult? Result,
    UpdateVersion? Trial,
    UpdateVersion? Previous,
    bool OnTrial,
    IReadOnlyList<BlockedVersion> Blocked);

/// <summary>
/// The folder of the server and the programs that run beside the game. The real one, <see cref="UpdateHost"/>, is the only place in
/// the updates with files and processes. Tests have one of their own.
/// </summary>
/// <remarks>
/// <para>Files, their fields and their format are described at the top of Tools/_GraveShift/pelican/start.sh and fetch-update.sh.</para>
/// <para>What is not a task is one small file and done at once. It throws an <see cref="IOException"/> or
/// <see cref="UnauthorizedAccessException"/> if that does not work, and then the file is as it was. Reading never throws: what is missing or
/// damaged counts as not there. Tasks can end on any thread. When they are cancelled, the program beside the game is ended too.
/// After Stop in the panel they all throw an <see cref="OperationCanceledException"/>: Stop also ends the programs, which says nothing about
/// the update.</para>
/// <para>Files are written through <see cref="UpdateMarks.Put"/>. Nothing of a password or an address ever goes into a log or an error.</para>
/// </remarks>
public interface IUpdateHost
{
    /// <summary>
    /// What the version in use says about itself, release-info.json beside the program. Null if this file or build.json is missing, that is
    /// if the server does not come from one of our releases with updates.
    /// </summary>
    ReleaseInfo? ReadRunning();

    ScriptState ReadState();

    /// <summary>
    /// The text of update/approvals.json. Null if there is none. See <see cref="ApprovalBook"/>.
    /// </summary>
    string? ReadApprovals();

    void WriteApprovals(string text);

    /// <summary>
    /// The text of data/updates/cards.json: where the cards on Discord are. Null if there is none. Not in the database, because going back
    /// can bring an older one, and not in the folder "update", because a Reinstall deletes that.
    /// </summary>
    string? ReadCards();

    void WriteCards(string text);

    #region The order

    /// <summary>
    /// Writes update/ready. An older order is replaced in one step.
    /// </summary>
    /// <exception cref="ArgumentException">Something in the order is not as the script wants it. That would be a mistake in our code.</exception>
    void WriteOrder(UpdateOrder order);

    /// <summary>
    /// Deletes update/ready. If this throws, the order may still be carried out.
    /// </summary>
    void DeleteOrder();

    /// <summary>
    /// Writes update/db, with the password. The script needs it for <see cref="TryCopy"/> and for an order with a copy, and deletes it at
    /// each start.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// A value would break the format, such as a line break in the password. Or the copy can't use the encryption: "verify-full" without a
    /// root certificate needs PostgreSQL 16. The text names no value.
    /// </exception>
    void WriteDatabase(PostgresSettings settings, int postgresMajor);

    void DeleteDatabase();

    /// <summary>
    /// Writes update/webhook, or deletes it for null.
    /// </summary>
    void WriteWebhook(WebhookAddress? address);

    /// <summary>
    /// Writes update/settings.
    /// </summary>
    /// <param name="pingRole">Discord number of the role that is pinged when the server stays off. Null: nobody.</param>
    void WriteSettings(ulong? pingRole, int copyDays);

    /// <summary>
    /// The checksum of the [database] lines in the config as they are now, from "start.sh database-sum". Null if it can't be had.
    /// </summary>
    Task<string?> GetConfigSum(CancellationToken cancel = default);

    #endregion

    #region Preparing a version

    /// <summary>
    /// Runs fetch-update.sh of the version in use to its end, at low priority. It downloads, checks and unpacks a release beside the running
    /// one. If it is already there with the right checksum, it is ready at once.
    /// </summary>
    Task<FetchResult> Fetch(FetchRequest request, CancellationToken cancel = default);

    FetchProgress GetProgress(UpdateVersion version);

    /// <summary>
    /// Runs "start.sh cancel": ends the download that is under way, whichever it is, and deletes what was made of this version. The script never
    /// deletes the version in use or the one before.
    /// </summary>
    /// <returns>False if it did not work completely.</returns>
    Task<bool> CancelFetch(UpdateVersion version);

    /// <summary>
    /// Runs "start.sh try-copy": a whole copy of the database that is only counted. Needs <see cref="WriteDatabase"/> before.
    /// </summary>
    /// <returns>Null if it failed. Details are in update/db-error.log.</returns>
    Task<CopySize?> TryCopy(CancellationToken cancel = default);

    /// <summary>
    /// Null if it can't be measured.
    /// </summary>
    Task<DiskSpace?> MeasureSpace(CancellationToken cancel = default);

    /// <summary>
    /// The names of settings that a prepared version knows and the owner's config lacks, see <see cref="ConfigKeys"/>.
    /// </summary>
    IReadOnlyList<string> GetNewSettings(UpdateVersion version);

    #endregion
}
