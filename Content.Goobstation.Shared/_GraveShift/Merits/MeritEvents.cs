// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Actions;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Goobstation.Shared._GraveShift.Merits;

/// <summary>
/// What kind of ledger row an entry is. Stored as a number in the database: never renumber.
/// </summary>
public enum MeritEntryKind : byte
{
    Award = 0,
    AdminGrant = 1,
    Audit = 2,
    Exam = 3,
}

/// <summary>
/// State of a ledger row. Stored as a number in the database: never renumber.
/// </summary>
/// <remarks>
/// Flagged means pending, with a party that became an antagonist this round. It exists on the server and in the
/// database only: every <see cref="MeritEntryData"/> sent to a client carries Pending instead.
/// </remarks>
public enum MeritEntryStatus : byte
{
    Pending = 0,
    Filed = 1,
    Struck = 2,
    Voided = 3,
    Flagged = 4,
}

/// <summary>
/// One entry of a player's own history.
/// </summary>
[Serializable, NetSerializable]
public sealed record MeritEntryData(
    int Id,
    string Department,
    int Amount,
    MeritEntryKind Kind,
    MeritEntryStatus Status,
    bool Lapsed,
    string ReasonId,
    string? Note,
    string? GiverName,
    string? GiverJob,
    int RoundId,
    DateTime IssuedAt);

/// <summary>
/// One crew member an authority may record an entry for, and whose record they may open. The token is an
/// opaque number of this round.
/// </summary>
/// <param name="MovedFrom">The home department when the person is assigned elsewhere, else null.</param>
/// <param name="MeritsGiven">Merit points this viewer's account has recorded for them this round.</param>
/// <param name="DemeritsGiven">Demerit points this viewer's account has recorded for them this round.</param>
[Serializable, NetSerializable]
public sealed record MeritRosterEntry(
    int Token,
    string Name,
    string JobId,
    string Department,
    string? MovedFrom,
    int MeritsGiven,
    int DemeritsGiven);

/// <summary>
/// What the player may do as an authority in the running round.
/// </summary>
/// <param name="MeritLimit">Most merit points this giver may record for one person this round.</param>
/// <param name="DemeritLimit">Most demerit points this giver may record for one person this round.</param>
/// <param name="CanAssign">Whether this player may assign crew to another department.</param>
[Serializable, NetSerializable]
public sealed record MeritAuthorityData(
    bool StationWide,
    List<string> Departments,
    int MeritLimit,
    int DemeritLimit,
    bool CanAssign,
    List<MeritRosterEntry> Roster);

/// <summary>
/// Client to server: send me my record.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritStateRequestEvent : EntityEventArgs;

/// <summary>
/// Server to the owning player: their record.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritStateEvent(
    Dictionary<string, int> standing,
    List<MeritEntryData> history,
    MeritAuthorityData? authority,
    List<string> waivedGates,
    MeritExamData exam,
    MeritAuditData? audit = null,
    string? department = null,
    string? movedFrom = null) : EntityEventArgs
{
    /// <summary>
    /// Standing per tracked department, floor already applied.
    /// </summary>
    public readonly Dictionary<string, int> Standing = standing;

    /// <summary>
    /// The newest entries, newest first.
    /// </summary>
    public readonly List<MeritEntryData> History = history;

    public readonly MeritAuthorityData? Authority = authority;

    /// <summary>
    /// Jobs whose gate is currently held open for everyone.
    /// </summary>
    public readonly List<string> WaivedGates = waivedGates;

    /// <summary>
    /// The player's command exam. Never null.
    /// </summary>
    public readonly MeritExamData Exam = exam;

    /// <summary>
    /// The audit the player is conducting. Null for everyone but a department inspector.
    /// </summary>
    public readonly MeritAuditData? Audit = audit;

    /// <summary>
    /// The department the player's own entries are stored under now. Null in the lobby, after the round and
    /// for a character that cannot receive entries.
    /// </summary>
    public readonly string? Department = department;

    /// <summary>
    /// The player's home department when they are assigned to another one, else null.
    /// </summary>
    public readonly string? MovedFrom = movedFrom;
}

/// <summary>
/// Client to server: record an entry for the crew member behind a roster token.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritIssueRequestEvent(int token, bool demerit, string reasonId, string? note, int count = 1)
    : EntityEventArgs
{
    public readonly int Token = token;
    public readonly bool Demerit = demerit;
    public readonly string ReasonId = reasonId;
    public readonly string? Note = note;

    /// <summary>
    /// How many points the entry is worth, 1 up to the giver's limit for one person.
    /// </summary>
    public readonly int Count = count;
}

/// <summary>
/// Server to the giver: the outcome, already localised.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritIssueResultEvent(bool success, string message) : EntityEventArgs
{
    public readonly bool Success = success;
    public readonly string Message = message;
}

/// <summary>
/// Client to server: show me the record of the crew member behind a roster token.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritViewRequestEvent(int token) : EntityEventArgs
{
    public readonly int Token = token;
}

/// <summary>
/// The outcome of a request to open someone's record. Refused is the one answer for every reason the viewer
/// may not open it; Busy asks the client to try again shortly; Unavailable means it cannot be shown now.
/// </summary>
public enum MeritViewStatus : byte
{
    Ok,
    Refused,
    Busy,
    Unavailable,
}

/// <summary>
/// What an authority is shown of another crew member's record. It carries no account, user name or entity.
/// </summary>
/// <param name="MovedFrom">The home department when the person is assigned elsewhere, else null.</param>
/// <param name="Full">Whether the viewer sees every department (a station-wide authority).</param>
/// <param name="Standing">Floor applied; only the departments this viewer may see.</param>
/// <param name="History">Only what this viewer may see, newest first. Every entry id is 0.</param>
/// <param name="MeritsGiven">Merit points this viewer's account has recorded for them this round.</param>
/// <param name="DemeritsGiven">Demerit points this viewer's account has recorded for them this round.</param>
[Serializable, NetSerializable]
public sealed record MeritViewData(
    string Name,
    string JobId,
    string Department,
    string? MovedFrom,
    bool Full,
    Dictionary<string, int> Standing,
    bool ExamPassed,
    List<MeritEntryData> History,
    int MeritsGiven,
    int DemeritsGiven);

/// <summary>
/// Server to the asking client only: the answer to <see cref="MeritViewRequestEvent"/>.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritViewResultEvent(int token, MeritViewStatus status, MeritViewData? data) : EntityEventArgs
{
    public readonly int Token = token;
    public readonly MeritViewStatus Status = status;

    /// <summary>
    /// Null unless the status is Ok.
    /// </summary>
    public readonly MeritViewData? Data = data;
}

/// <summary>
/// Client to server: assign the crew member behind a roster token to a department for the rest of the round.
/// A null department sends them back to their own.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritAssignRequestEvent(int token, string? department) : EntityEventArgs
{
    public readonly int Token = token;
    public readonly string? Department = department;
}

/// <summary>
/// Server to the assigner: the outcome, already localised.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritAssignResultEvent(bool success, string message) : EntityEventArgs
{
    public readonly bool Success = success;
    public readonly string Message = message;
}

/// <summary>
/// Server to one client: open the service record window.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritOpenWindowEvent : EntityEventArgs;

/// <summary>
/// Client-local: asks whether the service record locks a job. A subscriber sets the reason.
/// </summary>
[ByRefEvent]
public struct MeritJobLockQueryEvent(ProtoId<JobPrototype> job)
{
    public readonly ProtoId<JobPrototype> Job = job;
    public FormattedMessage? Reason;
}

/// <summary>
/// Raised by the action button that opens the service record.
/// </summary>
public sealed partial class MeritOpenRecordActionEvent : InstantActionEvent;
