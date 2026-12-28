// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._GraveShift.Humanoid;
using Robust.Shared.Prototypes;

namespace Content.Shared.Humanoid.Markings;

public sealed partial class MarkingsGroupPrototype
{
    /// <summary>
    /// Layers whose markings nobody can choose. Characters that have one already keep it.
    /// </summary>
    [DataField]
    public HashSet<HumanoidVisualLayers> NotOffered = new();

    /// <summary>
    /// What characters of this group could have before the limits counted by layer. Null for a group that is newer.
    /// </summary>
    [DataField]
    public ProtoId<OldMarkingLimitsPrototype>? OldLimits;
}
