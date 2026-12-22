// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.Merits;

/// <summary>
/// The rules of the service record: who may record entries for whom, who may reassign crew, and which jobs need
/// standing. How many points a giver may record is a setting, see <see cref="MeritCVars.PerReceiverMerits"/>.
/// Code reads the single instance <see cref="MeritMath.RulesId"/>.
/// </summary>
[Prototype]
public sealed partial class MeritRulesPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Departments that have a standing.
    /// </summary>
    [DataField(required: true)]
    public List<ProtoId<DepartmentPrototype>> Departments = new();

    /// <summary>
    /// Head jobs and the departments they may record entries for.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<JobPrototype>, List<ProtoId<DepartmentPrototype>>> Heads = new();

    /// <summary>
    /// Jobs that may record entries for anyone. Wins over <see cref="Heads"/>.
    /// </summary>
    [DataField]
    public List<ProtoId<JobPrototype>> StationWide = new();

    /// <summary>
    /// Jobs that may assign a crew member to another department in the service record. Separate from
    /// <see cref="StationWide"/> so that the two lists can differ. Department heads are never listed.
    /// </summary>
    [DataField]
    public List<ProtoId<JobPrototype>> Assigners = new();

    /// <summary>
    /// Jobs that need standing.
    /// </summary>
    [DataField]
    public List<MeritJobGate> Gates = new();

    [DataField]
    public List<string> MeritReasons = new();

    [DataField]
    public List<string> DemeritReasons = new();

    /// <summary>
    /// Jobs that get an action button opening the service record (they have no PDA).
    /// </summary>
    [DataField]
    public List<ProtoId<JobPrototype>> ActionJobs = new();

    /// <summary>
    /// Mind role prototypes the antagonist latch skips.
    /// </summary>
    [DataField]
    public List<EntProtoId> IgnoredAntagRoles = new();

    /// <summary>
    /// Departments the department audit may pick.
    /// </summary>
    [DataField]
    public List<ProtoId<DepartmentPrototype>> AuditDepartments = new();
}

/// <summary>
/// One job that needs standing.
/// </summary>
[DataDefinition]
public sealed partial class MeritJobGate
{
    [DataField(required: true)]
    public ProtoId<JobPrototype> Job;

    /// <summary>
    /// The department whose standing counts. Null means the total over all departments.
    /// </summary>
    [DataField]
    public ProtoId<DepartmentPrototype>? Department;

    [DataField(required: true)]
    public int Standing;

    /// <summary>
    /// Whether qualifying also needs a passed command exam.
    /// </summary>
    [DataField]
    public bool Exam;
}
