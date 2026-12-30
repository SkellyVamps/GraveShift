// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.Skills;

/// <summary>
/// A handbook of one crew skill. Studying it teaches the basics; the Librarian can teach from it.
/// </summary>
[RegisterComponent]
public sealed partial class CrewSkillHandbookComponent : Component
{
    [DataField(required: true)]
    public ProtoId<CrewSkillPrototype> Skill;
}
