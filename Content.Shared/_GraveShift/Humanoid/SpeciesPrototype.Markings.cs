// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Shared.Humanoid.Prototypes;

public sealed partial class SpeciesPrototype
{
    /// <summary>
    /// The group that markings name when this species may wear them. In official's body system the organs name it.
    /// It also says how many markings fit on a layer.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<MarkingsGroupPrototype> MarkingsGroup { get; private set; }
}
