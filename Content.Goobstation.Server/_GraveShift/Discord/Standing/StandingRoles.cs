// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;

namespace Content.Goobstation.Server._GraveShift.Discord.Standing;

/// <summary>
/// Which roles somebody has earned. Only the arithmetic: it knows neither Discord nor the database.
/// </summary>
public static class StandingRoles
{
    /// <summary>
    /// The points for each rank in a department, the lowest first: Newcomer, Night Hand, Old Guard.
    /// </summary>
    public static readonly IReadOnlyList<int> Ranks = [30, 100, 200];

    /// <summary>
    /// The command jobs with a role of their own: the captain, the head of personnel and the five department heads.
    /// </summary>
    public static readonly IReadOnlyList<string> CommandJobs =
    [
        "Captain",
        "HeadOfPersonnel",
        "HeadOfSecurity",
        "ChiefMedicalOfficer",
        "ResearchDirector",
        "ChiefEngineer",
        "Quartermaster",
    ];

    /// <summary>
    /// The key of the role for a rank in a department, such as "standing.Engineering.2".
    /// </summary>
    /// <param name="rank">1 for the lowest, up to the number of <see cref="Ranks"/>.</param>
    public static string RankKey(string department, int rank) => $"standing.{department}.{rank}";

    /// <summary>
    /// The key of the role for a command job, such as "command.Captain".
    /// </summary>
    public static string CommandKey(string job) => $"command.{job}";

    /// <summary>
    /// The rank for so many points, or 0 if they are not enough for any.
    /// </summary>
    public static int RankFor(int points)
    {
        var rank = 0;
        while (rank < Ranks.Count && points >= Ranks[rank])
        {
            rank++;
        }

        return rank;
    }

    /// <summary>
    /// The keys of all roles that somebody should have: for each department at most the highest rank, and the command jobs they
    /// qualify for.
    /// </summary>
    /// <param name="points">Their points for each department, of the tracked departments only.</param>
    /// <param name="qualified">The jobs whose points and exam they have. Those without a role are skipped.</param>
    public static HashSet<string> Wanted(IReadOnlyDictionary<string, int> points, IReadOnlyCollection<string> qualified)
    {
        var wanted = new HashSet<string>();
        foreach (var (department, count) in points)
        {
            if (RankFor(count) is > 0 and var rank)
                wanted.Add(RankKey(department, rank));
        }

        foreach (var job in CommandJobs)
        {
            if (qualified.Contains(job))
                wanted.Add(CommandKey(job));
        }

        return wanted;
    }

    /// <summary>
    /// Whether the key of a role of the bot belongs to standing, so that it may be given and taken here. Also true for departments and
    /// jobs that the game does not have any more.
    /// </summary>
    public static bool IsStanding(string key) => key.StartsWith("standing.") || key.StartsWith("command.");

    /// <summary>
    /// Whether getting this role is worth a post: the highest rank of a department, or a command job.
    /// </summary>
    public static bool IsNews(string key)
    {
        return key.StartsWith("command.") || key.StartsWith("standing.") && key.EndsWith($".{Ranks.Count}");
    }
}
