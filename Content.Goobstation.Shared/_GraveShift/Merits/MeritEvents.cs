// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Actions;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Goobstation.Shared._GraveShift.Merits;

/// <summary>
/// One line of a standing points history.
/// </summary>
/// <param name="Id">The row id, in the player's own history. 0 in anyone else's.</param>
/// <param name="Handle">
/// An opaque number of this round that stands for the row in an overturn request. 0 when the viewer may not
/// overturn it.
/// </param>
/// <param name="Amount">What was asked for, signed.</param>
/// <param name="Applied">What the row moved the counter by.</param>
[Serializable, NetSerializable]
public sealed record MeritEntryData(
    int Id,
    int Handle,
    string Department,
    int Amount,
    int Applied,
    StandingChangeKind Kind,
    StandingChangeStatus Status,
    string Reason,
    string? AuthorName,
    string? AuthorJob,
    string? JobFrom,
    string? JobTo,
    int RoundId,
    DateTime IssuedAt);

/// <summary>
/// One crew member a rank holder may change the points of, and whose record they may open. The token is an
/// opaque number of this round.
/// </summary>
/// <param name="JobId">The job the person holds in the service record now.</param>
/// <param name="Departments">The departments of this person whose counter the viewer may change.</param>
/// <param name="MovedFrom">The job the person joined as when they were moved to another one, else null.</param>
/// <param name="Points">The person's points in those departments. A department is missing when unknown.</param>
/// <param name="PlusLeft">How many points the viewer may still give this person now.</param>
/// <param name="MinusLeft">How many points the viewer may still take from this person now.</param>
/// <param name="Movable">Whether the viewer may move this person to another job.</param>
/// <param name="MoveCostsOverturn">Whether moving this person uses up one of the viewer's overturns.</param>
/// <param name="JobsShort">The point-gated jobs this person may be given although they lack the points.</param>
[Serializable, NetSerializable]
public sealed record MeritRosterEntry(
    int Token,
    string Name,
    string JobId,
    List<string> Departments,
    string? MovedFrom,
    Dictionary<string, int> Points,
    int PlusLeft,
    int MinusLeft,
    bool Movable,
    bool MoveCostsOverturn,
    List<string> JobsShort);

/// <summary>
/// What the player may do as a rank holder in the running round.
/// </summary>
/// <param name="Department">The department of a department head, else null.</param>
/// <param name="X">The number of players the round's pool was multiplied by.</param>
/// <param name="MovesLeft">How many job changes the player's seat may still make this round.</param>
/// <param name="NeedsPda">
/// Whether the server answers this player's requests only when they come from the PDA issued to them.
/// False for a rank that has no PDA (the station AI) and when the rule is switched off.
/// </param>
/// <param name="Pda">The PDA issued to the player, if any.</param>
[Serializable, NetSerializable]
public sealed record MeritAuthorityData(
    MeritRankKind Rank,
    string? Department,
    int X,
    int PoolPlusLeft,
    int PoolMinusLeft,
    int EmployeePlus,
    int EmployeeMinus,
    int OverturnsLeft,
    int MovesLeft,
    bool NeedsPda,
    NetEntity? Pda,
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
    Dictionary<string, int> roundNet,
    List<MeritEntryData> history,
    MeritAuthorityData? authority,
    bool roundDecided,
    List<string> openJobs,
    List<MeritExamData> exams,
    int max,
    int roundId,
    string? job = null,
    List<string>? departments = null,
    int roundsWorked = 0,
    string? movedFrom = null,
    bool loaded = true) : EntityEventArgs
{
    /// <summary>
    /// Whether the server has the player's record in memory. When it has not, the counters here are all
    /// zero and mean nothing: the server then locks no job, and neither may the client.
    /// </summary>
    public readonly bool Loaded = loaded;

    /// <summary>
    /// Points per tracked department.
    /// </summary>
    public readonly Dictionary<string, int> Standing = standing;

    /// <summary>
    /// What the running round has moved each counter by, departments without a change left out.
    /// </summary>
    public readonly Dictionary<string, int> RoundNet = roundNet;

    /// <summary>
    /// The newest entries, newest first.
    /// </summary>
    public readonly List<MeritEntryData> History = history;

    public readonly MeritAuthorityData? Authority = authority;

    /// <summary>
    /// Whether the running round has decided which jobs are on points. False in the lobby before a round
    /// and after it: nothing is locked then.
    /// </summary>
    public readonly bool RoundDecided = roundDecided;

    /// <summary>
    /// Jobs that are open to everyone in the running round, because too few ready players qualified for
    /// them when it started.
    /// </summary>
    public readonly List<string> OpenJobs = openJobs;

    /// <summary>
    /// The exams that a job asks for or that the player has passed, in the order of the rules. Never null.
    /// </summary>
    public readonly List<MeritExamData> Exams = exams;

    /// <summary>
    /// The highest value of a counter.
    /// </summary>
    public readonly int Max = max;

    /// <summary>
    /// The id of the running round, 0 when none.
    /// </summary>
    public readonly int RoundId = roundId;

    /// <summary>
    /// The job the player's character holds in the service record. Null in the lobby, after the round and
    /// for a character that is not crew.
    /// </summary>
    public readonly string? Job = job;

    /// <summary>
    /// The tracked departments the player's character belongs to now. Empty when it belongs to none.
    /// </summary>
    public readonly List<string> Departments = departments ?? new List<string>();

    /// <summary>
    /// How many rounds the account has worked in <see cref="Job"/>.
    /// </summary>
    public readonly int RoundsWorked = roundsWorked;

    /// <summary>
    /// The job the player's character joined as when it was moved to another one, else null.
    /// </summary>
    public readonly string? MovedFrom = movedFrom;

    /// <summary>
    /// The department named in the header of the record. Null when the character belongs to none.
    /// </summary>
    public string? Department => MeritMath.HeaderDepartment(Departments);
}

/// <summary>
/// Client to server: change the points of the crew member behind a roster token.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritChangeRequestEvent(int token, string department, int amount, string reason, NetEntity? pda = null) : EntityEventArgs
{
    public readonly int Token = token;

    /// <summary>
    /// The PDA whose crew ledger the request comes from. Null from a window without one (the station AI).
    /// </summary>
    public readonly NetEntity? Pda = pda;

    /// <summary>
    /// The counter to change: a department the person belongs to.
    /// </summary>
    public readonly string Department = department;

    /// <summary>
    /// Signed, never 0.
    /// </summary>
    public readonly int Amount = amount;

    public readonly string Reason = reason;
}

/// <summary>
/// Server to the author: the outcome of a change, already localised.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritChangeResultEvent(bool success, string message) : EntityEventArgs
{
    public readonly bool Success = success;
    public readonly string Message = message;
}

/// <summary>
/// Client to server: overturn the decision behind a handle.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritOverturnRequestEvent(int handle, string reason, bool investigated, NetEntity? pda = null) : EntityEventArgs
{
    public readonly int Handle = handle;

    /// <summary>
    /// The PDA whose crew ledger the request comes from. Null from a window without one (the station AI).
    /// </summary>
    public readonly NetEntity? Pda = pda;
    public readonly string Reason = reason;

    /// <summary>
    /// The confirmation that the matter was investigated, asked for when the decision was made by the
    /// Captain or the station AI.
    /// </summary>
    public readonly bool Investigated = investigated;
}

/// <summary>
/// Server to the overturning player: the outcome, already localised.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritOverturnResultEvent(bool success, string message) : EntityEventArgs
{
    public readonly bool Success = success;
    public readonly string Message = message;
}

/// <summary>
/// Client to server: show me the record of the crew member behind a roster token.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritViewRequestEvent(int token, NetEntity? pda = null) : EntityEventArgs
{
    public readonly int Token = token;

    /// <summary>
    /// The PDA whose crew ledger the request comes from. Null from a window without one (the station AI).
    /// </summary>
    public readonly NetEntity? Pda = pda;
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
/// What a rank holder is shown of another crew member's record. It carries no account and no user name.
/// </summary>
/// <param name="Departments">The tracked departments the person belongs to now.</param>
/// <param name="MovedFrom">The job the person joined as when they were moved to another one, else null.</param>
/// <param name="Full">Whether the viewer sees every department (Captain, station AI, Head of Personnel).</param>
/// <param name="Standing">Only the departments this viewer may see.</param>
/// <param name="ExamsPassed">The ids of the passed exams this viewer may see.</param>
/// <param name="History">Only what this viewer may see, newest first. Every entry id is 0.</param>
/// <param name="Changeable">The departments of this person whose counter the viewer may change.</param>
/// <param name="PlusLeft">How many points the viewer may still give this person now.</param>
/// <param name="MinusLeft">How many points the viewer may still take from this person now.</param>
/// <param name="RoundsWorked">How many rounds the account has worked in that job.</param>
/// <param name="Body">
/// The body the person joined the round in, for the portrait. It is sent whatever has become of that body,
/// so that it says nothing about the person; the client shows it only when it knows that body already.
/// </param>
[Serializable, NetSerializable]
public sealed record MeritViewData(
    string Name,
    string JobId,
    List<string> Departments,
    string? MovedFrom,
    bool Full,
    Dictionary<string, int> Standing,
    List<string> ExamsPassed,
    List<MeritEntryData> History,
    List<string> Changeable,
    int PlusLeft,
    int MinusLeft,
    int RoundsWorked,
    NetEntity? Body = null);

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
/// Client to server: move the crew member behind a roster token to another job in the service record for the
/// rest of the round. The ID card is not touched.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritJobChangeRequestEvent(int token, string job, string reason, NetEntity? pda = null) : EntityEventArgs
{
    public readonly int Token = token;

    /// <summary>
    /// The job to move to: one of the jobs the roster line offers.
    /// </summary>
    public readonly string Job = job;

    public readonly string Reason = reason;

    /// <summary>
    /// The PDA whose crew ledger the request comes from. Null from a window without one (the station AI).
    /// </summary>
    public readonly NetEntity? Pda = pda;
}

/// <summary>
/// Server to the mover: the outcome, already localised.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritJobChangeResultEvent(bool success, string message) : EntityEventArgs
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
/// Server to a mover: something was added to the history of this person, so an open profile is fetched again.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritViewStaleEvent(int token) : EntityEventArgs
{
    public readonly int Token = token;
}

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
