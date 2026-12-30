// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared._GraveShift.Skills;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.Skills;

/// <summary>
/// The skill record of a character, on its mind. It exists on the server only and lasts for the round. The
/// levels follow the mind from body to body; the body gets finished numbers in
/// <see cref="CrewSkillsComponent"/>.
/// </summary>
[RegisterComponent, Access(typeof(CrewSkillsSystem))]
public sealed partial class CrewSkillRecordComponent : Component
{
    /// <summary>
    /// The job that gave the starting set. Null for a mind without one, such as a nuclear operative.
    /// </summary>
    [ViewVariables]
    public ProtoId<JobPrototype>? Job;

    /// <summary>
    /// The starting levels of the job, or what an administrator set in their place.
    /// </summary>
    [ViewVariables]
    public Dictionary<ProtoId<CrewSkillPrototype>, CrewSkillLevel> Own = new();

    /// <summary>
    /// Levels gained in lessons.
    /// </summary>
    [ViewVariables]
    public Dictionary<ProtoId<CrewSkillPrototype>, CrewSkillLevel> Learned = new();

    /// <summary>
    /// The job the character was moved to, while it holds it. Null in the job it joined as.
    /// </summary>
    [ViewVariables]
    public ProtoId<JobPrototype>? MovedTo;

    /// <summary>
    /// Skills the character is Familiar in only because of <see cref="MovedTo"/>.
    /// </summary>
    [ViewVariables]
    public HashSet<ProtoId<CrewSkillPrototype>> Borrowed = new();

    /// <summary>
    /// Skills in which a trained colleague stood right beside the character at the last look.
    /// </summary>
    [ViewVariables]
    public HashSet<ProtoId<CrewSkillPrototype>> Helped = new();

    /// <summary>
    /// The character went through the antagonist selection. It has the hidden training as long as it also
    /// holds an antagonist role.
    /// </summary>
    [ViewVariables]
    public bool Chosen;

    /// <summary>
    /// Lessons used up. Below zero when an administrator gave more than the usual number.
    /// </summary>
    [ViewVariables]
    public int LessonsUsed;

    /// <summary>
    /// From when on the character can take a lesson again.
    /// </summary>
    [ViewVariables]
    public TimeSpan NextLesson;

    /// <summary>
    /// The player wants no more offers from teachers this round. Handbooks still work.
    /// </summary>
    [ViewVariables]
    public bool RefusesLessons;

    /// <summary>
    /// Lessons this character gave to others.
    /// </summary>
    [ViewVariables]
    public int LessonsTaught;

    /// <summary>
    /// How each level came about, for the admins, with the round time.
    /// </summary>
    [ViewVariables]
    public List<(TimeSpan At, string Text)> History = new();

    /// <summary>
    /// When the player may next be told about the penalty of a skill.
    /// </summary>
    [ViewVariables]
    public Dictionary<ProtoId<CrewSkillPrototype>, TimeSpan> NextNotice = new();
}
