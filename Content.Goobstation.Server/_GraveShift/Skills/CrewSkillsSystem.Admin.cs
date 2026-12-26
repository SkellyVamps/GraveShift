// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared._GraveShift.Skills;
using Content.Shared.Database;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.Skills;

// What the admin commands do. They act on the mind, so a change survives cloning.
public sealed partial class CrewSkillsSystem
{
    /// <summary>
    /// Sets the own level of a mind in one skill, up or down. What it learned in that skill is replaced; a level
    /// borrowed from a job move stays, because it belongs to the move.
    /// </summary>
    public void AdminSetLevel(EntityUid mindId, ProtoId<CrewSkillPrototype> skill, CrewSkillLevel level, string admin)
    {
        var record = EnsureComp<CrewSkillRecordComponent>(mindId);

        record.Own[skill] = level;
        record.Learned.Remove(skill);

        AddHistory(record, Loc.GetString("crew-skills-history-admin-set",
            ("admin", admin),
            ("skill", SkillName(skill)),
            ("level", CrewSkillText.Level(Loc, level))));
        AddLog(mindId, LogImpact.Medium, $"had {skill} set to {level} by {admin}");
        Refresh(mindId);
    }

    /// <summary>
    /// Puts a mind back to the starting set of its job, with full lessons, no waiting time and open
    /// to teachers again. A mind without a job set loses everything an administrator gave it. A job move and hidden
    /// training are not undone.
    /// </summary>
    /// <returns>False for a mind without a record.</returns>
    public bool AdminReset(EntityUid mindId, string admin)
    {
        if (!TryComp<CrewSkillRecordComponent>(mindId, out var record))
            return false;

        record.Learned.Clear();
        record.LessonsUsed = 0;
        record.NextLesson = TimeSpan.Zero;
        record.RefusesLessons = false;

        if (record.Job is { } job && _entries.TryGetValue(job, out var entry))
            SetStartingLevels(record, entry);
        else
            record.Own.Clear();

        AddHistory(record, Loc.GetString("crew-skills-history-admin-reset", ("admin", admin)));
        AddLog(mindId, LogImpact.Medium, $"had their skills reset by {admin}");
        Refresh(mindId);
        return true;
    }

    /// <summary>
    /// Sets how many lessons a mind can still take.
    /// </summary>
    /// <returns>False for a mind without a record.</returns>
    public bool AdminSetLessons(EntityUid mindId, int left, string admin)
    {
        if (!TryComp<CrewSkillRecordComponent>(mindId, out var record))
            return false;

        record.LessonsUsed = LessonTotal(record) - Math.Max(left, 0);

        AddHistory(record, Loc.GetString("crew-skills-history-admin-lessons", ("admin", admin), ("count", left)));
        AddLog(mindId, LogImpact.Medium, $"had their lessons left set to {left} by {admin}");
        Refresh(mindId);
        return true;
    }
}
