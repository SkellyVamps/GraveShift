// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.Merits;

/// <summary>
/// Pure helpers of the service record, shared by server and client.
/// </summary>
public static class MeritMath
{
    /// <summary>
    /// Id of the one <see cref="MeritRulesPrototype"/> the code reads.
    /// </summary>
    public const string RulesId = "Default";

    /// <summary>
    /// Id of the job requirement override that drops the playtime requirements of the command jobs.
    /// </summary>
    public const string HoursOverrideId = "GraveShiftMeritHeads";

    public static readonly ProtoId<MeritRulesPrototype> Rules = RulesId;

    /// <summary>
    /// Id of the one <see cref="MeritExamPrototype"/> the code reads.
    /// </summary>
    public const string ExamId = "Default";

    public static readonly ProtoId<MeritExamPrototype> Exam = ExamId;

    /// <summary>
    /// The department text of a command exam row. Text only: it is not a tracked department.
    /// </summary>
    public const string ExamDepartment = "Command";

    public const string ExamPassedReason = "ExamPassed";

    public const string ExamFailedReason = "ExamFailed";

    /// <summary>
    /// Whether rows of this kind move standing.
    /// </summary>
    public static bool CountsForStanding(MeritEntryKind kind)
    {
        return kind is MeritEntryKind.Award or MeritEntryKind.AdminGrant or MeritEntryKind.Audit;
    }

    /// <summary>
    /// Whether a row no longer counts because it is an old demerit.
    /// </summary>
    public static bool HasLapsed(int amount, DateTime issuedAt, DateTime nowUtc, int lapseDays)
    {
        return amount < 0 && lapseDays > 0 && issuedAt < nowUtc - TimeSpan.FromDays(lapseDays);
    }

    /// <summary>
    /// Standing in one department: the sum of filed rows that have not lapsed, never below the floor.
    /// </summary>
    public static int Standing(
        IEnumerable<(string Department, int Amount, MeritEntryKind Kind, MeritEntryStatus Status, DateTime IssuedAt)> rows,
        string department,
        DateTime nowUtc,
        int lapseDays,
        int floor)
    {
        var sum = 0;
        foreach (var row in rows)
        {
            if (row.Department != department
                || row.Status != MeritEntryStatus.Filed
                || !CountsForStanding(row.Kind)
                || HasLapsed(row.Amount, row.IssuedAt, nowUtc, lapseDays))
                continue;

            sum += row.Amount;
        }

        return Math.Max(sum, floor);
    }

    /// <summary>
    /// Whether the standing meets a gate. <paramref name="have"/> is the number the gate compares.
    /// </summary>
    public static bool MeetsGate(MeritJobGate gate, IReadOnlyDictionary<string, int> standing, out int have)
    {
        have = 0;
        if (gate.Department is { } department)
        {
            have = standing.GetValueOrDefault(department.Id);
        }
        else
        {
            foreach (var value in standing.Values)
            {
                have += value;
            }
        }

        return have >= gate.Standing;
    }

    /// <summary>
    /// Finds the first gate of a job.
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
}
