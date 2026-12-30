// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Server._GraveShift.Merits.Audit;

/// <summary>
/// Marks the body of a department inspector. Added at run time only, when the audit's ghost role is taken,
/// so an inspector spawned by hand has nothing to do with any audit.
/// </summary>
[RegisterComponent]
[Access(typeof(MeritAuditRuleSystem))]
public sealed partial class MeritInspectorComponent : Component
{
    /// <summary>
    /// The audit rule this inspector belongs to.
    /// </summary>
    public EntityUid Rule;

    /// <summary>
    /// True once a player has entered the body and the audit has begun.
    /// </summary>
    public bool Arrived;
}
