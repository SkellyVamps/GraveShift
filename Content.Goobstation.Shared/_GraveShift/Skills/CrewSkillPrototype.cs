// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._GraveShift.Skills;

/// <summary>
/// How well a character does one kind of work, from worst to best. The order matters: levels are compared.
/// </summary>
[Serializable, NetSerializable]
public enum CrewSkillLevel : byte
{
    /// <summary>
    /// Slower and clumsier than normal.
    /// </summary>
    Unfamiliar,

    /// <summary>
    /// The normal game (surgery aside, see the effects file).
    /// </summary>
    Familiar,

    /// <summary>
    /// A small bonus, and may teach. "Trained" means this level or better.
    /// </summary>
    Skilled,

    /// <summary>
    /// A larger bonus. Only a starting job gives it.
    /// </summary>
    Expert,
}

/// <summary>
/// One kind of work a character can be good or bad at. Which job starts with which level is in
/// <see cref="CrewSkillJobsPrototype"/>, what a level changes is in <see cref="CrewSkillEffectPrototype"/>.
/// </summary>
[Prototype]
public sealed partial class CrewSkillPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>
    /// What the skill covers, in one short sentence.
    /// </summary>
    [DataField(required: true)]
    public LocId Description;

    /// <summary>
    /// What a player is told when the penalty of this skill hits them. Only specialist skills need one.
    /// </summary>
    [DataField]
    public LocId? Notice;

    /// <summary>
    /// Everyday skills start at Familiar for everyone, so they never carry a penalty.
    /// </summary>
    [DataField]
    public bool Everyday;

    /// <summary>
    /// The place in lists shown to players, lowest first.
    /// </summary>
    [DataField]
    public int Order;
}
