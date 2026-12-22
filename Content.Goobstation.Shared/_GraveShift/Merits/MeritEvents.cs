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
/// One crew member an authority may record an entry for. The token is an opaque number of this round.
/// </summary>
[Serializable, NetSerializable]
public sealed record MeritRosterEntry(int Token, string Name, string JobId, string Department);

/// <summary>
/// What the player may do as an authority in the running round.
/// </summary>
[Serializable, NetSerializable]
public sealed record MeritAuthorityData(
    bool StationWide,
    List<string> Departments,
    int MeritsLeft,
    int DemeritsLeft,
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
    MeritAuditData? audit = null) : EntityEventArgs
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
}

/// <summary>
/// Client to server: record an entry for the crew member behind a roster token.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritIssueRequestEvent(int token, bool demerit, string reasonId, string? note) : EntityEventArgs
{
    public readonly int Token = token;
    public readonly bool Demerit = demerit;
    public readonly string ReasonId = reasonId;
    public readonly string? Note = note;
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
