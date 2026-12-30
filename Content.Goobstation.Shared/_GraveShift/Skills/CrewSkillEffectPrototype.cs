// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.Skills;

/// <summary>
/// What the number of an effect stands for. It decides the limits of the number and how it is worded.
/// </summary>
public enum CrewSkillEffectKind : byte
{
    /// <summary>
    /// A multiplier on how long something takes. Never below 0.5: skill alone cuts at most half of the time.
    /// </summary>
    Time,

    /// <summary>
    /// A multiplier on a speed or on strength. Never above 2, for the same reason.
    /// </summary>
    Speed,

    /// <summary>
    /// Any other multiplier.
    /// </summary>
    Multiplier,

    /// <summary>
    /// A chance or a share, from 0 to 1.
    /// </summary>
    Chance,
}

/// <summary>
/// One thing a skill changes, with its number at each level. A level that is left out changes nothing.
/// </summary>
[Prototype]
public sealed partial class CrewSkillEffectPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public ProtoId<CrewSkillPrototype> Skill;

    /// <summary>
    /// What the effect is about, as the character window calls it.
    /// </summary>
    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public CrewSkillEffectKind Kind;

    /// <summary>
    /// Whether the game reads this effect yet. The character window only describes effects that are in use.
    /// </summary>
    [DataField]
    public bool InUse;

    /// <summary>
    /// The number of a character without any skill record: the game as it was before skills.
    /// Defaults to 0 for a chance and to 1 for everything else.
    /// </summary>
    [DataField]
    public float? Today;

    [DataField]
    public float? Unfamiliar;

    [DataField]
    public float? Familiar;

    [DataField]
    public float? Skilled;

    [DataField]
    public float? Expert;

    /// <summary>
    /// Whether the strength setting scales the effect. An effect that is not scaled is there in full at any
    /// strength above 0.
    /// </summary>
    [DataField]
    public bool Scaled = true;

    /// <summary>
    /// Whether the penalty is lifted while someone trained in the skill is on a tile next to the worker. Only for
    /// timed work.
    /// </summary>
    [DataField]
    public bool Apprentices;
}
