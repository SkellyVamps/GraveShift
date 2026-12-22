// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Shared.Roles;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Goobstation.Server._GraveShift.Merits.Audit;

/// <summary>
/// Game rule of the department audit: offers the inspector ghost role, and once someone plays the inspector
/// holds the department under audit until the verdict.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(MeritAuditRuleSystem))]
public sealed partial class MeritAuditRuleComponent : Component
{
    /// <summary>
    /// The marker that offers the inspector ghost role.
    /// </summary>
    [DataField]
    public EntProtoId Spawner = "MeritInspectorSpawner";

    /// <summary>
    /// Set by the admin command before the rule starts. Null means a random eligible department.
    /// </summary>
    [DataField]
    public ProtoId<DepartmentPrototype>? ForcedDepartment;

    /// <summary>
    /// Set by the admin command: start even when the audit is switched off or the station is nearly empty.
    /// </summary>
    [DataField]
    public bool AdminSent;

    /// <summary>
    /// When the offer of the ghost role is withdrawn.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan OfferEnds;

    /// <summary>
    /// True when the rule found at its start that there can be no audit. It ends on its next update.
    /// </summary>
    public bool Abandoned;

    /// <summary>
    /// The marker offering the role, while it exists.
    /// </summary>
    public EntityUid? SpawnerEntity;

    /// <summary>
    /// The inspector's body, once someone took the role.
    /// </summary>
    public EntityUid? Inspector;

    /// <summary>
    /// The player who took the role. Only this account may give the verdict.
    /// </summary>
    public NetUserId? InspectorAccount;

    public string InspectorName = string.Empty;

    /// <summary>
    /// The department under audit, drawn when the inspector arrives.
    /// </summary>
    public ProtoId<DepartmentPrototype>? Department;

    /// <summary>
    /// The round time at which the inspector arrived.
    /// </summary>
    public TimeSpan? ArrivedAt;

    public MeritAuditVerdict? Verdict;

    /// <summary>
    /// How many heads of the department a commendation or reprimand was meant for. 0 when the department
    /// had no head: the verdict was announced and nothing was recorded.
    /// </summary>
    public int Heads;

    /// <summary>
    /// How many entries the verdict stored: one for each head of the department the database knows.
    /// </summary>
    public int Affected;
}
