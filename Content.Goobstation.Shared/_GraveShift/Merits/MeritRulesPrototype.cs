// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.Merits;

/// <summary>
/// The rules of the service record: who may record entries for whom, how many, and which jobs need standing.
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

    [DataField]
    public MeritBudget HeadBudget = new();

    [DataField]
    public MeritBudget StationWideBudget = new();

    /// <summary>
    /// Per-job budgets that replace the budget of the job's scope.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<JobPrototype>, MeritBudget> BudgetOverrides = new();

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
/// How many merits and demerits one giver may record in a round.
/// </summary>
[DataDefinition]
public sealed partial class MeritBudget
{
    [DataField]
    public int Merits;

    [DataField]
    public int Demerits;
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
