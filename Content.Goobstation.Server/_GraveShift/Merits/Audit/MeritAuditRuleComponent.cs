// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Roles;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.Merits.Audit;

/// <summary>
/// Game rule of the department audit: offers the ghost role of the CentCom Auditor, brings the auditor to
/// the station and stays while there is one. Orders and reports are the round's, not the rule's.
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
    /// Set by the admin command before the rule starts: the department of the first order. Null means a
    /// random eligible department.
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
    /// The player who took the role.
    /// </summary>
    public NetUserId? InspectorAccount;

    public string InspectorName = string.Empty;

    /// <summary>
    /// The round time at which the inspector arrived.
    /// </summary>
    public TimeSpan? ArrivedAt;

    /// <summary>
    /// The shuttle the auditor arrives on: an existing shuttle file, no map is changed for it.
    /// </summary>
    [DataField]
    public ResPath ShuttlePath = new("/Maps/Shuttles/AdminSpawn/ERT-Small-Base.yml");

    /// <summary>
    /// How long after docking an empty shuttle leaves.
    /// </summary>
    [DataField, Access(Other = AccessPermissions.ReadWriteExecute)]
    public TimeSpan ShuttleEmptyStay = TimeSpan.FromMinutes(3);

    /// <summary>
    /// How long after docking the shuttle leaves in any case.
    /// </summary>
    [DataField, Access(Other = AccessPermissions.ReadWriteExecute)]
    public TimeSpan ShuttleLongestStay = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The arrival shuttle while it exists.
    /// </summary>
    public EntityUid? Shuttle;

    /// <summary>
    /// The map the shuttle waits on until someone takes the role.
    /// </summary>
    public EntityUid? ShuttleMap;

    /// <summary>
    /// When an empty shuttle is looked for next.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextAboardCheck;

    /// <summary>
    /// When the shuttle docked, null before that.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? DockedAt;
}
