// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Goobstation.Shared._GraveShift.Merits;

/// <summary>
/// What a row of the standing points history is. The numbers are stored; never renumber.
/// </summary>
public enum StandingChangeKind
{
    Award = 0,
    Deduction = 1,
    JobChange = 2,
    Audit = 3,
    Overturn = 4,
    Admin = 5,
    AuditReport = 6,
}

/// <summary>
/// Whether a row of the standing points history still counts. The numbers are stored; never renumber.
/// </summary>
public enum StandingChangeStatus
{
    Applied = 0,

    /// <summary>
    /// Reversed by a higher rank.
    /// </summary>
    Overturned = 1,

    /// <summary>
    /// Reversed at round end because of an antagonist.
    /// </summary>
    Undone = 2,

    /// <summary>
    /// Reversed by an administrator.
    /// </summary>
    Voided = 3,
}

/// <summary>
/// The part of a history row the replay reads.
/// </summary>
public readonly record struct StandingRow(int Amount, int? SetValue, StandingChangeStatus Status);

/// <summary>
/// A pair of amounts, one for awards and one for deductions. Both are sizes, never negative: a deduction
/// allowance of 8 means "down by at most 8". The two never cancel each other.
/// </summary>
public readonly record struct StandingAllowance(int Plus, int Minus)
{
    public static readonly StandingAllowance None = new(0, 0);
}

/// <summary>
/// What the Service Record says about the next job a department's points unlock.
/// </summary>
public enum StandingHintKind
{
    /// <summary>
    /// A job needs more points than the counter has.
    /// </summary>
    NextJob,

    /// <summary>
    /// The counter is at the maximum.
    /// </summary>
    MaximumReached,

    /// <summary>
    /// Every job of the department is within reach already.
    /// </summary>
    NothingFurther,

    /// <summary>
    /// No job asks for points of this department.
    /// </summary>
    NoGatedJob,
}

public readonly record struct StandingHint(StandingHintKind Kind, string? Job, int Needed);

/// <summary>
/// Pure arithmetic of standing points, shared by server, client and the database code. No game state, no
/// settings: every number comes in as an argument.
/// </summary>
public static class StandingMath
{
    #region Counter

    /// <summary>
    /// Limits a counter to 0..<paramref name="max"/>.
    /// </summary>
    public static int Clamp(long value, int max)
    {
        if (max < 0)
            max = 0;

        if (value < 0)
            return 0;

        return value > max ? max : (int) value;
    }

    /// <summary>
    /// What a change of <paramref name="amount"/> moves a counter by: points past the maximum are lost, and
    /// the counter never goes below 0.
    /// </summary>
    public static int Applied(int current, int amount, int max)
    {
        var from = Clamp(current, max);
        return Clamp((long) from + amount, max) - from;
    }

    /// <summary>
    /// What setting a counter to <paramref name="setValue"/> moves it by.
    /// </summary>
    public static int AppliedSet(int current, int setValue, int max)
    {
        var from = Clamp(current, max);
        return Clamp(setValue, max) - from;
    }

    /// <summary>
    /// What one row moves a counter by.
    /// </summary>
    public static int Applied(int current, StandingRow row, int max)
    {
        return row.SetValue is { } set ? AppliedSet(current, set, max) : Applied(current, row.Amount, max);
    }

    /// <summary>
    /// Walks an account's rows of one department, which must be in id order, from 0: only rows with status
    /// <see cref="StandingChangeStatus.Applied"/> take part, and the counter is limited after every row.
    /// </summary>
    /// <param name="applied">
    /// If given, receives one value per row: what the row moved the counter by, or null for a row that took
    /// no part in the walk (its stored value stays as it is).
    /// </param>
    /// <returns>The counter.</returns>
    public static int Replay(IReadOnlyList<StandingRow> rows, int max, List<int?>? applied = null)
    {
        applied?.Clear();

        var points = 0;
        foreach (var row in rows)
        {
            if (row.Status != StandingChangeStatus.Applied)
            {
                applied?.Add(null);
                continue;
            }

            var moved = Applied(points, row, max);
            points += moved;
            applied?.Add(moved);
        }

        return points;
    }

    /// <summary>
    /// The kind of an ordinary change by a rank holder, from its sign.
    /// </summary>
    public static StandingChangeKind KindOf(int amount)
    {
        return amount < 0 ? StandingChangeKind.Deduction : StandingChangeKind.Award;
    }

    #endregion

    #region Limits

    /// <summary>
    /// The number of players a pool is multiplied by, never below the floor.
    /// </summary>
    public static int EffectiveX(int counted, int floor)
    {
        return Math.Max(Math.Max(counted, floor), 0);
    }

    /// <summary>
    /// A round's pool: so many points up and so many down for each of X players.
    /// </summary>
    public static StandingAllowance Pool(int plusPerX, int minusPerX, int x)
    {
        x = Math.Max(x, 0);
        return new StandingAllowance(Scale(plusPerX, x), Scale(minusPerX, x));
    }

    private static int Scale(int perX, int x)
    {
        var product = (long) Math.Max(perX, 0) * x;
        return product > int.MaxValue ? int.MaxValue : (int) product;
    }

    /// <summary>
    /// Adds what a change moved to what has been used. Awards and deductions are counted apart.
    /// </summary>
    public static StandingAllowance Use(StandingAllowance used, int applied)
    {
        if (applied > 0)
            return used with { Plus = Sum(used.Plus, applied) };

        return applied < 0 ? used with { Minus = Sum(used.Minus, -(long) applied) } : used;
    }

    private static int Sum(int a, long b)
    {
        var sum = a + b;
        return sum > int.MaxValue ? int.MaxValue : (int) sum;
    }

    /// <summary>
    /// What is left of a limit, never below 0.
    /// </summary>
    public static StandingAllowance Remaining(StandingAllowance limit, StandingAllowance used)
    {
        return new StandingAllowance(Math.Max(limit.Plus - used.Plus, 0), Math.Max(limit.Minus - used.Minus, 0));
    }

    /// <summary>
    /// The smaller of two allowances, each side on its own.
    /// </summary>
    public static StandingAllowance Smallest(StandingAllowance a, StandingAllowance b)
    {
        return new StandingAllowance(Math.Min(a.Plus, b.Plus), Math.Min(a.Minus, b.Minus));
    }

    /// <summary>
    /// The smallest of several allowances: what a change dialog may offer.
    /// </summary>
    public static StandingAllowance Smallest(StandingAllowance first, params StandingAllowance[] others)
    {
        foreach (var other in others)
        {
            first = Smallest(first, other);
        }

        return first;
    }

    /// <summary>
    /// Whether an asked amount fits inside what is left. The whole asked amount must fit, even when the
    /// limits of the counter would cut it.
    /// </summary>
    public static bool Fits(int amount, StandingAllowance remaining)
    {
        if (amount > 0)
            return amount <= remaining.Plus;

        return amount >= 0 || -(long) amount <= remaining.Minus;
    }

    /// <summary>
    /// Whether a row counts against the limit on what one author may give one player within a time.
    /// Ordinary awards and deductions only. An overturned decision still counts; one undone at round end or
    /// voided by an administrator does not.
    /// </summary>
    public static bool CountsForPair(StandingChangeKind kind, StandingChangeStatus status)
    {
        return kind is StandingChangeKind.Award or StandingChangeKind.Deduction
               && status is StandingChangeStatus.Applied or StandingChangeStatus.Overturned;
    }

    /// <summary>
    /// What one author has given one player since a time, from the amounts the rows asked for. What a row ended
    /// up moving does not count, so a later recount (after a reversal) never gives any of the limit back.
    /// </summary>
    public static StandingAllowance PairUsed(
        IEnumerable<(StandingChangeKind Kind, StandingChangeStatus Status, int Amount, DateTime IssuedAt)> rows,
        DateTime since)
    {
        var used = StandingAllowance.None;
        foreach (var row in rows)
        {
            if (row.IssuedAt < since || !CountsForPair(row.Kind, row.Status))
                continue;

            used = Use(used, row.Amount);
        }

        return used;
    }

    #endregion

    #region Job gates

    /// <summary>
    /// Whether every listed counter is at or above its number. A counter that is missing reads 0.
    /// </summary>
    public static bool MeetsGate(IReadOnlyDictionary<string, int> required, IReadOnlyDictionary<string, int> counters)
    {
        foreach (var (department, need) in required)
        {
            if (counters.GetValueOrDefault(department) < need)
                return false;
        }

        return true;
    }

    /// <summary>
    /// The requirements of a gate that are not met, in the order the gate lists them.
    /// </summary>
    public static List<(string Department, int Have, int Need)> Unmet(
        IReadOnlyDictionary<string, int> required,
        IReadOnlyDictionary<string, int> counters)
    {
        var unmet = new List<(string Department, int Have, int Need)>();
        foreach (var (department, need) in required)
        {
            var have = counters.GetValueOrDefault(department);
            if (have < need)
                unmet.Add((department, have, need));
        }

        return unmet;
    }

    /// <summary>
    /// The next job a department's points unlock: the gate with the lowest number for that department that
    /// is still above the current points.
    /// </summary>
    public static StandingHint NextUnlock(
        IEnumerable<(string Job, IReadOnlyDictionary<string, int> Required)> gates,
        string department,
        int points,
        int max)
    {
        var any = false;
        string? job = null;
        var needed = 0;

        foreach (var gate in gates)
        {
            if (!gate.Required.TryGetValue(department, out var need) || need <= 0)
                continue;

            any = true;
            if (need <= points || job != null && need >= needed)
                continue;

            job = gate.Job;
            needed = need;
        }

        if (!any)
            return new StandingHint(StandingHintKind.NoGatedJob, null, 0);

        if (job != null)
            return new StandingHint(StandingHintKind.NextJob, job, needed);

        return points >= max
            ? new StandingHint(StandingHintKind.MaximumReached, null, 0)
            : new StandingHint(StandingHintKind.NothingFurther, null, 0);
    }

    #endregion

    #region Audit

    /// <summary>
    /// How long Central Command takes over a report: longer with each earlier report of the round, up to a
    /// ceiling.
    /// </summary>
    public static int VerdictSeconds(int earlierReports, int baseSeconds, int stepSeconds, int maxSeconds)
    {
        var seconds = (long) Math.Max(baseSeconds, 0) + (long) Math.Max(earlierReports, 0) * Math.Max(stepSeconds, 0);
        return (int) Math.Min(seconds, Math.Max(maxSeconds, 0));
    }

    /// <summary>
    /// Whether the auditor is owed a reward: one for every so many accepted reports, less the rewards already
    /// given. Voided reports and voided rewards are left out by the caller.
    /// </summary>
    public static bool RewardDue(int acceptedReports, int rewardsGiven, int reportsPerPoint)
    {
        return reportsPerPoint > 0 && acceptedReports / reportsPerPoint > rewardsGiven;
    }

    #endregion

    #region Exam

    /// <summary>
    /// How long an account still has to wait after a failed command exam. Zero when it need not wait.
    /// </summary>
    public static TimeSpan ExamRetryLeft(DateTime? lastFailedUtc, DateTime nowUtc, int retryMinutes)
    {
        if (lastFailedUtc is not { } failed || retryMinutes <= 0)
            return TimeSpan.Zero;

        var left = failed + TimeSpan.FromMinutes(retryMinutes) - nowUtc;
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    #endregion
}
