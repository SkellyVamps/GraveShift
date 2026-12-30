// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Roles;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Goobstation.Shared._GraveShift.Merits;

/// <summary>
/// The rules of the service record: which departments have a counter, which jobs hold which rank, and which
/// jobs need how many standing points. How many points a rank may hand out is in the settings, see
/// <see cref="MeritCVars"/>. Code reads the single instance <see cref="MeritMath.RulesId"/>.
/// </summary>
[Prototype]
public sealed partial class MeritRulesPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Departments that have a counter, in the order they are shown.
    /// </summary>
    [DataField(required: true)]
    public List<ProtoId<DepartmentPrototype>> Departments = new();

    /// <summary>
    /// The sprite that holds the department badges.
    /// </summary>
    [DataField]
    public ResPath BadgeSprite = new("/Textures/Structures/Wallmounts/signs.rsi");

    /// <summary>
    /// The state of <see cref="BadgeSprite"/> that is the badge of each department.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<DepartmentPrototype>, string> Badges = new();

    /// <summary>
    /// Jobs of the highest rank: they may change the points of everyone, each other included.
    /// </summary>
    [DataField]
    public List<ProtoId<JobPrototype>> Top = new();

    /// <summary>
    /// Jobs that may change the points of everyone except the highest rank.
    /// </summary>
    [DataField]
    public List<ProtoId<JobPrototype>> Personnel = new();

    /// <summary>
    /// Department heads and the one department whose members' points each may change.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<JobPrototype>, ProtoId<DepartmentPrototype>> Heads = new();

    /// <summary>
    /// Departments whose jobs a crew member may be moved to with the crew ledger.
    /// </summary>
    [DataField]
    public List<ProtoId<DepartmentPrototype>> Assignable = new();

    /// <summary>
    /// Jobs that need standing points.
    /// </summary>
    [DataField]
    public List<MeritJobGate> Gates = new();

    /// <summary>
    /// How many ready players must qualify for a job with several places before it is on points for a round.
    /// A job with fewer places needs only as many players as it has places, and never less than one.
    /// </summary>
    [DataField]
    public int QualifiedToLock = 3;

    /// <summary>
    /// Jobs that get an action button opening the service record (they have no PDA).
    /// </summary>
    [DataField]
    public List<ProtoId<JobPrototype>> ActionJobs = new();

    /// <summary>
    /// Mind role prototypes that do not count as an antagonist role.
    /// </summary>
    [DataField]
    public List<EntProtoId> IgnoredAntagRoles = new();

    /// <summary>
    /// Departments the department audit may pick.
    /// </summary>
    [DataField]
    public List<ProtoId<DepartmentPrototype>> AuditDepartments = new();

    /// <summary>
    /// Whether a job holds any rank.
    /// </summary>
    public bool IsRankJob(ProtoId<JobPrototype> job)
    {
        return Top.Contains(job) || Personnel.Contains(job) || Heads.ContainsKey(job);
    }
}

/// <summary>
/// One job that needs standing points: every listed counter must be at or above its number.
/// </summary>
[DataDefinition]
public sealed partial class MeritJobGate
{
    [DataField(required: true)]
    public ProtoId<JobPrototype> Job;

    /// <summary>
    /// The points needed, per department.
    /// </summary>
    [DataField(required: true)]
    public Dictionary<string, int> Points = new();

    /// <summary>
    /// The exam that must be passed to qualify as well, if any.
    /// </summary>
    [DataField]
    public ProtoId<MeritExamPrototype>? Exam;
}

/// <summary>
/// The ranks that may change standing points.
/// </summary>
public enum MeritRankKind : byte
{
    /// <summary>
    /// A department head.
    /// </summary>
    Head = 0,

    /// <summary>
    /// The Head of Personnel.
    /// </summary>
    Personnel = 1,

    /// <summary>
    /// The Captain and the station AI.
    /// </summary>
    Top = 2,
}
