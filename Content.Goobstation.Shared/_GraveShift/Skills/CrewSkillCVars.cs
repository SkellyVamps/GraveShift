// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Goobstation.Shared._GraveShift.Skills;

/// <summary>
/// Settings of crew skills. All can be changed during a round. Clients never need them: the server sends each
/// player finished numbers. The defaults are the owner's decisions, see Docs/Designs/job-skills-design.md.
/// </summary>
[CVarDefs]
public sealed class CrewSkillCVars
{
    /// <summary>
    /// Master switch. Off means the game plays exactly as it did before skills. Records are still kept, so
    /// switching it on again in the same round works.
    /// </summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("graveshift.skills.enabled", true, CVar.SERVERONLY);

    /// <summary>
    /// Scales every bonus, penalty and mishap chance. 0.5 halves them, 0 removes them.
    /// </summary>
    public static readonly CVarDef<float> Strength =
        CVarDef.Create("graveshift.skills.strength", 1f, CVar.SERVERONLY);

    /// <summary>
    /// Off gives a server with bonuses only.
    /// </summary>
    public static readonly CVarDef<bool> Penalties =
        CVarDef.Create("graveshift.skills.penalties", true, CVar.SERVERONLY);

    /// <summary>
    /// No penalties at or below this many living crew. 0 turns the rule off.
    /// </summary>
    public static readonly CVarDef<int> SmallCrew =
        CVarDef.Create("graveshift.skills.small_crew", 15, CVar.SERVERONLY);

    /// <summary>
    /// No penalty in a skill while nobody alive on the crew is trained in it.
    /// </summary>
    public static readonly CVarDef<bool> NeedSpecialist =
        CVarDef.Create("graveshift.skills.need_specialist", true, CVar.SERVERONLY);

    /// <summary>
    /// Lessons for each character in a round, before the extra ones of a job.
    /// </summary>
    public static readonly CVarDef<int> Lessons =
        CVarDef.Create("graveshift.skills.lessons", 3, CVar.SERVERONLY);

    /// <summary>
    /// Total strength of the explosion of a hacking mishap. 0 turns it off. Read by the hacking step of the
    /// design; nothing uses it before that.
    /// </summary>
    public static readonly CVarDef<float> MishapBlast =
        CVarDef.Create("graveshift.skills.mishap_blast", 4f, CVar.SERVERONLY);

    /// <summary>
    /// The highest strength of that explosion on one tile.
    /// </summary>
    public static readonly CVarDef<float> MishapBlastMax =
        CVarDef.Create("graveshift.skills.mishap_blast_max", 2f, CVar.SERVERONLY);
}
