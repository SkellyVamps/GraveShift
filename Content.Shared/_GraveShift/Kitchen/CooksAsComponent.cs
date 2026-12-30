// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Prototypes;

namespace Content.Shared._GraveShift.Kitchen;

/// <summary>
/// Microwave recipes ask for one exact item. This one counts as another there, for example the eyes of a Dwarf as those of a human.
/// </summary>
[RegisterComponent]
public sealed partial class CooksAsComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Item;
}
