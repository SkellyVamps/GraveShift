// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._GraveShift.Skills;

/// <summary>
/// Whether being Unfamiliar in a skill hurts right now, and if not, why.
/// </summary>
[Serializable, NetSerializable]
public enum CrewSkillPenalty : byte
{
    /// <summary>
    /// There is nothing to switch off: the level that counts is Familiar or better.
    /// </summary>
    None,

    /// <summary>
    /// The penalty applies.
    /// </summary>
    Applies,

    /// <summary>
    /// Off: too few living crew.
    /// </summary>
    QuietRound,

    /// <summary>
    /// Off: nobody alive on the crew is trained in the skill.
    /// </summary>
    NoSpecialist,

    /// <summary>
    /// Off by a server setting.
    /// </summary>
    SwitchedOff,
}

/// <summary>
/// The finished skill numbers of the character in this body. The server works them out from the record on the
/// mind and is the only one that writes here. A body without this component plays as the game did before
/// skills.
/// </summary>
/// <remarks>
/// It is sent to the player in this body and to nobody else, so that no other client can read it. It says
/// nothing about other people. Read it through <see cref="SharedCrewSkillsSystem"/>.
/// </remarks>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), UnsavedComponent]
[Access(typeof(SharedCrewSkillsSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class CrewSkillsComponent : Component
{
    public override bool SendOnlyToOwner => true;

    /// <summary>
    /// The visible level of every skill: what the character window shows. Not for effects, because a chosen
    /// antagonist is better than this.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public Dictionary<ProtoId<CrewSkillPrototype>, CrewSkillLevel> Levels = new();

    /// <summary>
    /// The finished number of every effect that differs from the normal game.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public Dictionary<ProtoId<CrewSkillEffectPrototype>, float> Factors = new();

    /// <summary>
    /// The state of the penalty of every skill whose penalty is not <see cref="CrewSkillPenalty.None"/>.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public Dictionary<ProtoId<CrewSkillPrototype>, CrewSkillPenalty> Penalties = new();

    /// <summary>
    /// Skills whose timed work has no penalty now, because someone trained is right beside the character. The penalty of
    /// such a skill still <see cref="CrewSkillPenalty.Applies"/> to everything else. It does not say who helps.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public HashSet<ProtoId<CrewSkillPrototype>> Helped = new();

    /// <summary>
    /// How many lessons the character can still take this round.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public int LessonsLeft;

    /// <summary>
    /// Whether the character has the hidden training of a chosen antagonist. Only their own window says so.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public bool HiddenTraining;

    /// <summary>
    /// The engine whose controls last warned the character, and when. A press soon after that opens them.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public NetEntity WarnedEngine;

    [ViewVariables, AutoNetworkedField]
    public TimeSpan EngineWarnedAt;

    /// <summary>
    /// From when on a cut of a wire can cause an explosion or act like an emag again. Only the server uses it.
    /// </summary>
    [ViewVariables]
    public TimeSpan NextRareMishap;
}

/// <summary>
/// Raised on a body when its skill numbers changed, appeared or went away, on the server and on the client of
/// the player in it. For systems that keep a number of their own, such as movement speed.
/// </summary>
[ByRefEvent]
public readonly record struct CrewSkillsChangedEvent;
