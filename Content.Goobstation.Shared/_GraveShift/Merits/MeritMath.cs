// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.Merits;

/// <summary>
/// The fixed ids of the service record and helpers that read its rules prototype. The arithmetic of
/// standing points is in <see cref="StandingMath"/>.
/// </summary>
public static class MeritMath
{
    /// <summary>
    /// Id of the one <see cref="MeritRulesPrototype"/> the code reads.
    /// </summary>
    public const string RulesId = "Default";

    public static readonly ProtoId<MeritRulesPrototype> Rules = RulesId;

    /// <summary>
    /// Id of the command exam. Stored passes carry it, and the administrator command means it when none is
    /// named.
    /// </summary>
    public const string ExamId = "Default";

    public static readonly ProtoId<MeritExamPrototype> Exam = ExamId;

    /// <summary>
    /// The shortest and longest reason of a change, after trimming.
    /// </summary>
    public const int MinReasonLength = 3;

    public const int MaxReasonLength = 200;

    /// <summary>
    /// Cuts a text to at most <paramref name="length"/> UTF-16 units, one fewer where the cut would fall
    /// between the two halves of a surrogate pair.
    /// </summary>
    public static string Truncate(string text, int length)
    {
        if (text.Length <= length)
            return text;

        if (length > 0 && char.IsHighSurrogate(text[length - 1]))
            length--;

        return text[..length];
    }

    /// <summary>
    /// Finds the gate of a job.
    /// </summary>
    public static bool TryGetGate(MeritRulesPrototype rules, ProtoId<JobPrototype> job, out MeritJobGate gate)
    {
        foreach (var candidate in rules.Gates)
        {
            if (candidate.Job != job)
                continue;

            gate = candidate;
            return true;
        }

        gate = default!;
        return false;
    }

    /// <summary>
    /// The gates as <see cref="StandingMath.NextUnlock"/> reads them: each job under the departments it asks the
    /// most points of. So a doctor's next post is a medical one, not a job that wants a few medical points
    /// beside many of another department.
    /// </summary>
    public static IEnumerable<(string Job, IReadOnlyDictionary<string, int> Required)> GateList(MeritRulesPrototype rules)
    {
        foreach (var gate in rules.Gates)
        {
            var most = gate.Points.Values.DefaultIfEmpty().Max();
            yield return (gate.Job.Id, gate.Points.Where(pair => pair.Value == most).ToDictionary());
        }
    }

    /// <summary>
    /// The tracked departments a job belongs to: every one whose role list holds the job, in the order of
    /// the rules.
    /// </summary>
    public static List<ProtoId<DepartmentPrototype>> DepartmentsOf(
        MeritRulesPrototype rules,
        IPrototypeManager prototypes,
        ProtoId<JobPrototype> job)
    {
        var departments = new List<ProtoId<DepartmentPrototype>>();
        foreach (var id in rules.Departments)
        {
            if (prototypes.TryIndex(id, out var department) && department.Roles.Contains(job))
                departments.Add(id);
        }

        return departments;
    }

    /// <summary>
    /// The department shown in the header of a record: the first one that is not Command, or Command when
    /// there is no other. Null for a job in no tracked department.
    /// </summary>
    public static string? HeaderDepartment(IReadOnlyList<string> departments)
    {
        foreach (var department in departments)
        {
            if (department != CommandDepartment)
                return department;
        }

        return departments.Count > 0 ? departments[0] : null;
    }

    public const string CommandDepartment = "Command";

    /// <summary>
    /// The jobs of a department a crew member may be moved to with the crew ledger: those the ID card
    /// console lists too, less every job that comes with a rank (the seven command jobs and the station AI)
    /// and every job that is its own kind of body (a cyborg). In the order of the department's role list.
    /// Empty for a department nobody may be moved to.
    /// </summary>
    public static List<ProtoId<JobPrototype>> JobsOffered(
        MeritRulesPrototype rules,
        IPrototypeManager prototypes,
        ProtoId<DepartmentPrototype> department)
    {
        var jobs = new List<ProtoId<JobPrototype>>();

        if (!rules.Assignable.Contains(department) || !prototypes.TryIndex(department, out var proto))
            return jobs;

        foreach (var id in proto.Roles)
        {
            if (rules.IsRankJob(id)
                || !prototypes.TryIndex(id, out var job)
                || job.JobEntity != null
                || !(job.OverrideConsoleVisibility ?? job.SetPreference)
                || jobs.Contains(id))
                continue;

            jobs.Add(id);
        }

        return jobs;
    }

    /// <summary>
    /// The exams that jobs ask for, each once, in the order of the gates.
    /// </summary>
    public static List<ProtoId<MeritExamPrototype>> Exams(MeritRulesPrototype rules)
    {
        var exams = new List<ProtoId<MeritExamPrototype>>();

        foreach (var gate in rules.Gates)
        {
            if (gate.Exam is { } exam && !exams.Contains(exam))
                exams.Add(exam);
        }

        return exams;
    }

    /// <summary>
    /// Whether a counter set holds the points of at least one job that needs this exam: from then on the exam
    /// is offered.
    /// </summary>
    public static bool ExamOffered(
        MeritRulesPrototype rules,
        ProtoId<MeritExamPrototype> exam,
        IReadOnlyDictionary<string, int> counters)
    {
        foreach (var gate in rules.Gates)
        {
            if (gate.Exam == exam && StandingMath.MeetsGate(gate.Points, counters))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Of the jobs that need this exam, the one whose points are nearest: the fewest points missing over all its
    /// departments, and of equals the one listed first. Null when no job asks for the exam.
    /// </summary>
    public static MeritJobGate? ClosestExamJob(
        IEnumerable<MeritJobGate> gates,
        ProtoId<MeritExamPrototype> exam,
        IReadOnlyDictionary<string, int> counters)
    {
        return gates
            .Where(gate => gate.Exam == exam)
            .MinBy(gate => StandingMath.Unmet(gate.Points, counters).Sum(unmet => unmet.Need - unmet.Have));
    }
}
