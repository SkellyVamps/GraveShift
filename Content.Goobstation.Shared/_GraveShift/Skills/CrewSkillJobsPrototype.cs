// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.Skills;

/// <summary>
/// The starting skills of every job, and the rules about antagonists. Code reads the single instance
/// <see cref="CrewSkillMath.JobsId"/>, which is Resources/Prototypes/_GraveShift/Skills/job_skills.yml.
/// </summary>
[Prototype]
public sealed partial class CrewSkillJobsPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// The level a chosen antagonist has at least in every skill, without it showing.
    /// </summary>
    [DataField]
    public CrewSkillLevel AntagonistLevel = CrewSkillLevel.Skilled;

    /// <summary>
    /// Antagonist mind roles that do not count as being chosen.
    /// </summary>
    [DataField]
    public List<EntProtoId> IgnoredAntagRoles = new();

    /// <summary>
    /// One entry for each job.
    /// </summary>
    [DataField(required: true)]
    public List<CrewSkillJobEntry> Jobs = new();
}

/// <summary>
/// The starting skills of one job. What is not listed is Familiar for an everyday skill and Unfamiliar for a
/// specialist skill, or <see cref="Base"/> when that is better.
/// </summary>
[DataDefinition]
public sealed partial class CrewSkillJobEntry
{
    [DataField(required: true)]
    public ProtoId<JobPrototype> Job;

    /// <summary>
    /// The level of every skill the lists below do not name.
    /// </summary>
    [DataField]
    public CrewSkillLevel Base = CrewSkillLevel.Unfamiliar;

    [DataField]
    public List<ProtoId<CrewSkillPrototype>> Expert = new();

    [DataField]
    public List<ProtoId<CrewSkillPrototype>> Skilled = new();

    [DataField]
    public List<ProtoId<CrewSkillPrototype>> Familiar = new();

    /// <summary>
    /// Whether people with this job count as station crew for the quiet round and specialist rules.
    /// </summary>
    [DataField]
    public bool Crew;

    /// <summary>
    /// Lessons on top of what everyone gets in a round.
    /// </summary>
    [DataField]
    public int ExtraLessons;

    /// <summary>
    /// Whether this job can teach any subject from its handbook.
    /// </summary>
    [DataField]
    public bool TeachesFromBooks;

    /// <summary>
    /// The job has no skills at all and plays as the game did before them (cyborgs, the station AI).
    /// </summary>
    [DataField]
    public bool Unaffected;
}
