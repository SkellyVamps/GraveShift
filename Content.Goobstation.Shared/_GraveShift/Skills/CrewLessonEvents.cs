// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.DoAfter;
using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._GraveShift.Skills;

/// <summary>
/// Someone finished studying a handbook, or was interrupted.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class CrewStudyDoAfterEvent : DoAfterEvent
{
    /// <summary>
    /// The mind that began to study. Only the server knows it.
    /// </summary>
    [NonSerialized]
    public EntityUid Mind;

    public override DoAfterEvent Clone()
    {
        return new CrewStudyDoAfterEvent { Mind = Mind };
    }
}

/// <summary>
/// A teacher finished a lesson, or it was interrupted. The user is the teacher, the target the pupil.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class CrewLessonDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// What a pupil can answer when somebody offers a lesson.
/// </summary>
[Serializable, NetSerializable]
public enum CrewLessonAnswer : byte
{
    Refuse,
    Accept,

    /// <summary>
    /// Refuse this lesson and every other one this round.
    /// </summary>
    RefuseAll,
}

/// <summary>
/// The offer of a lesson as the pupil reads it. Only the pupil gets this.
/// </summary>
[Serializable, NetSerializable]
public sealed class CrewLessonEuiState(string question, string details, bool canAccept) : EuiStateBase
{
    public readonly string Question = question;

    /// <summary>
    /// What the lesson brings, or why it cannot take place.
    /// </summary>
    public readonly string Details = details;

    public readonly bool CanAccept = canAccept;
}

[Serializable, NetSerializable]
public sealed class CrewLessonAnswerMessage(CrewLessonAnswer answer) : EuiMessageBase
{
    public readonly CrewLessonAnswer Answer = answer;
}
