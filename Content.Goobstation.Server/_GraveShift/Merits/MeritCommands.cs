// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server.Administration;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.Administration;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Console;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.Merits;

/// <summary>
/// Shows a player's standing points and their recent history, with entry ids.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class MeritsShowCommand : LocalizedEntityCommands
{
    [Dependency] private MeritManager _manager = default!;
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private MeritExamSystem _exam = default!;

    private const int Shown = 30;

    public override string Command => "merits_show";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            shell.WriteLine(Help);
            return;
        }

        List<StandingChange> rows;
        Dictionary<string, int> standing;
        List<StandingExam> exams;
        try
        {
            var located = await _locator.LookupIdByNameOrIdAsync(args[0]);
            if (located == null)
            {
                shell.WriteError(Loc.GetString("cmd-merits-no-player"));
                return;
            }

            rows = await _manager.GetEntriesOffline(located.UserId);
            standing = await _manager.GetStandingOffline(located.UserId);
            exams = await _manager.GetExamsOffline(located.UserId);
        }
        catch (Exception e)
        {
            MeritCommandErrors.Report(shell, Command, e);
            return;
        }

        if (_prototypes.TryIndex(MeritMath.Rules, out var rules))
        {
            foreach (var department in rules.Departments)
            {
                shell.WriteLine(Loc.GetString("cmd-merits-show-standing",
                    ("department", department.Id),
                    ("standing", standing.GetValueOrDefault(department.Id))));
            }
        }

        // Every exam a job asks for, then any other the account has a record of.
        var names = rules != null
            ? MeritMath.Exams(rules).Select(exam => exam.Id).ToList()
            : new List<string>();
        names.AddRange(exams.Select(record => record.Exam).Where(exam => !names.Contains(exam)).Order().ToList());

        foreach (var id in names)
        {
            var record = exams.FirstOrDefault(row => row.Exam == id);

            shell.WriteLine(Loc.GetString(
                record is { Passed: true } ? "cmd-merits-show-exam-passed" : "cmd-merits-show-exam-not",
                ("exam", _exam.ExamName(id)),
                ("note", record?.PassedNote ?? string.Empty),
                ("attempts", record?.Attempts ?? 0)));
        }

        if (rows.Count == 0)
        {
            shell.WriteLine(Loc.GetString("cmd-merits-show-none"));
            return;
        }

        foreach (var row in rows.Take(Shown))
        {
            // Plain text on purpose: the reason and the names were written by players.
            shell.WriteLine(Loc.GetString("cmd-merits-show-entry",
                ("id", row.Id),
                ("date", row.IssuedAt.ToString("yyyy-MM-dd HH:mm")),
                ("department", row.Department),
                ("amount", MeritCommandErrors.Asked(row)),
                ("applied", MeritCommandErrors.Signed(row.Applied)),
                ("kind", ((StandingChangeKind) row.Kind).ToString()),
                ("state", ((StandingChangeStatus) row.Status).ToString()),
                ("giver", row.AuthorName ?? "-"),
                ("giverId", row.AuthorUserId?.ToString() ?? "-"),
                ("reason", row.Reason)));
        }
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("shell-argument-username-hint"))
            : CompletionResult.Empty;
    }
}

/// <summary>
/// An administrator's correction: adds a signed amount to one of a player's counters.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class MeritsGrantCommand : LocalizedEntityCommands
{
    [Dependency] private MeritSystem _merits = default!;
    [Dependency] private MeritManager _manager = default!;
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    public override string Command => "merits_grant";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length < 4)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            shell.WriteLine(Help);
            return;
        }

        if (!_prototypes.TryIndex(MeritMath.Rules, out var rules)
            || !rules.Departments.Any(department => department.Id == args[1]))
        {
            shell.WriteError(Loc.GetString("cmd-merits-bad-department"));
            return;
        }

        if (!int.TryParse(args[2], out var amount) || amount == 0 || Math.Abs((long) amount) > _manager.Max)
        {
            shell.WriteError(Loc.GetString("cmd-merits-bad-amount", ("max", _manager.Max)));
            return;
        }

        var reason = string.Join(' ', args.Skip(3));
        var admin = shell.Player?.Name ?? "Server";

        StandingApplyResult result;
        try
        {
            var located = await _locator.LookupIdByNameOrIdAsync(args[0]);
            if (located == null
                || await _merits.AdminGrant(located.UserId, args[1], amount, admin, reason) is not { } stored)
            {
                shell.WriteError(Loc.GetString("cmd-merits-no-player"));
                return;
            }

            result = stored;
        }
        catch (Exception e)
        {
            MeritCommandErrors.Report(shell, Command, e);
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-merits-changed",
            ("department", args[1]),
            ("applied", MeritCommandErrors.Signed(result.Applied)),
            ("points", result.Points)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return MeritCommandErrors.PlayerThenDepartment(_prototypes, args);
    }
}

/// <summary>
/// An administrator's correction: sets one of a player's counters to an exact value.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class MeritsSetCommand : LocalizedEntityCommands
{
    [Dependency] private MeritSystem _merits = default!;
    [Dependency] private MeritManager _manager = default!;
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    public override string Command => "merits_set";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length < 4)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            shell.WriteLine(Help);
            return;
        }

        if (!_prototypes.TryIndex(MeritMath.Rules, out var rules)
            || !rules.Departments.Any(department => department.Id == args[1]))
        {
            shell.WriteError(Loc.GetString("cmd-merits-bad-department"));
            return;
        }

        if (!int.TryParse(args[2], out var value) || value < 0 || value > _manager.Max)
        {
            shell.WriteError(Loc.GetString("cmd-merits-bad-value", ("max", _manager.Max)));
            return;
        }

        var reason = string.Join(' ', args.Skip(3));
        var admin = shell.Player?.Name ?? "Server";

        StandingApplyResult result;
        try
        {
            var located = await _locator.LookupIdByNameOrIdAsync(args[0]);
            if (located == null
                || await _merits.AdminGrant(located.UserId, args[1], 0, admin, reason, value) is not { } stored)
            {
                shell.WriteError(Loc.GetString("cmd-merits-no-player"));
                return;
            }

            result = stored;
        }
        catch (Exception e)
        {
            MeritCommandErrors.Report(shell, Command, e);
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-merits-changed",
            ("department", args[1]),
            ("applied", MeritCommandErrors.Signed(result.Applied)),
            ("points", result.Points)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return MeritCommandErrors.PlayerThenDepartment(_prototypes, args);
    }
}

/// <summary>
/// Voids a history entry and replays the counter, or restores a voided one.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class MeritsVoidCommand : LocalizedEntityCommands
{
    [Dependency] private MeritSystem _merits = default!;

    public override string Command => "merits_void";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            shell.WriteLine(Help);
            return;
        }

        if (!int.TryParse(args[0], out var id))
        {
            shell.WriteError(Loc.GetString("cmd-merits-no-entry"));
            return;
        }

        var admin = shell.Player?.Name ?? "Server";
        bool voided;

        try
        {
            if (await _merits.AdminToggleVoided(id, admin) is not { } now)
            {
                shell.WriteError(Loc.GetString("cmd-merits-no-entry"));
                return;
            }

            voided = now;
        }
        catch (Exception e)
        {
            MeritCommandErrors.Report(shell, Command, e);
            return;
        }

        shell.WriteLine(Loc.GetString(voided ? "cmd-merits-voided" : "cmd-merits-restored", ("id", id)));
    }
}

/// <summary>
/// Voids every award and deduction a player gave in one round.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class MeritsVoidGivenCommand : LocalizedEntityCommands
{
    [Dependency] private MeritSystem _merits = default!;
    [Dependency] private IPlayerLocator _locator = default!;

    public override string Command => "merits_void_given";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 2 || !int.TryParse(args[1], out var roundId) || roundId < 0)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            shell.WriteLine(Help);
            return;
        }

        var admin = shell.Player?.Name ?? "Server";
        int voided;

        try
        {
            var located = await _locator.LookupIdByNameOrIdAsync(args[0]);
            if (located == null)
            {
                shell.WriteError(Loc.GetString("cmd-merits-no-player"));
                return;
            }

            voided = await _merits.AdminVoidGiven(located.UserId, roundId, admin);
        }
        catch (Exception e)
        {
            MeritCommandErrors.Report(shell, Command, e);
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-merits-void-given-done", ("count", voided), ("round", roundId)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("shell-argument-username-hint"))
            : CompletionResult.Empty;
    }
}

/// <summary>
/// Replays a player's counters from their history, stores the result and reports what differed.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class MeritsRecountCommand : LocalizedEntityCommands
{
    [Dependency] private MeritSystem _merits = default!;
    [Dependency] private IPlayerLocator _locator = default!;

    public override string Command => "merits_recount";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            shell.WriteLine(Help);
            return;
        }

        var admin = shell.Player?.Name ?? "Server";
        List<(string Department, int Stored, int Replayed)> differences;

        try
        {
            var located = await _locator.LookupIdByNameOrIdAsync(args[0]);
            if (located == null)
            {
                shell.WriteError(Loc.GetString("cmd-merits-no-player"));
                return;
            }

            differences = await _merits.AdminRecount(located.UserId, admin);
        }
        catch (Exception e)
        {
            MeritCommandErrors.Report(shell, Command, e);
            return;
        }

        if (differences.Count == 0)
        {
            shell.WriteLine(Loc.GetString("cmd-merits-recount-same"));
            return;
        }

        foreach (var (department, stored, replayed) in differences)
        {
            shell.WriteLine(Loc.GetString("cmd-merits-recount-row",
                ("department", department),
                ("stored", stored),
                ("replayed", replayed)));
        }
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("shell-argument-username-hint"))
            : CompletionResult.Empty;
    }
}

/// <summary>
/// Shows the rank a player holds in the running round and what is left of its allowances.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class MeritsLimitsCommand : LocalizedEntityCommands
{
    [Dependency] private MeritSystem _merits = default!;
    [Dependency] private IPlayerLocator _locator = default!;

    public override string Command => "merits_limits";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            shell.WriteLine(Help);
            return;
        }

        MeritLimitsReport? report;
        try
        {
            var located = await _locator.LookupIdByNameOrIdAsync(args[0]);
            if (located == null)
            {
                shell.WriteError(Loc.GetString("cmd-merits-no-player"));
                return;
            }

            report = _merits.GetLimitsReport(located.UserId);
        }
        catch (Exception e)
        {
            MeritCommandErrors.Report(shell, Command, e);
            return;
        }

        if (report == null)
        {
            shell.WriteLine(Loc.GetString("cmd-merits-limits-none"));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-merits-limits-rank",
            ("rank", report.Rank.Kind.ToString()),
            ("seat", report.Rank.Seat.Id),
            ("department", report.Rank.Department?.Id ?? "-"),
            ("x", report.X)));

        shell.WriteLine(Loc.GetString("cmd-merits-limits-pool",
            ("plusUsed", report.PoolUsed.Plus),
            ("plus", report.PoolLimit.Plus),
            ("minusUsed", report.PoolUsed.Minus),
            ("minus", report.PoolLimit.Minus)));

        shell.WriteLine(Loc.GetString("cmd-merits-limits-person",
            ("plus", report.EmployeeLimit.Plus),
            ("minus", report.EmployeeLimit.Minus),
            ("pairPlus", report.PairLimit.Plus),
            ("pairMinus", report.PairLimit.Minus)));

        shell.WriteLine(Loc.GetString("cmd-merits-limits-overturns",
            ("left", report.OverturnsLeft),
            ("limit", report.OverturnLimit)));

        shell.WriteLine(Loc.GetString("cmd-merits-limits-moves",
            ("left", report.MovesLeft),
            ("limit", report.MoveLimit)));

        foreach (var (name, employee, pair) in report.People)
        {
            shell.WriteLine(Loc.GetString("cmd-merits-limits-row",
                ("player", name),
                ("plus", employee.Plus),
                ("minus", employee.Minus),
                ("pairPlus", pair.Plus),
                ("pairMinus", pair.Minus)));
        }
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("shell-argument-username-hint"))
            : CompletionResult.Empty;
    }
}

/// <summary>
/// The remedy for a lost or destroyed PDA: the PDA a player carries becomes the one that was issued to their
/// character, so that the crew ledger on it answers to them.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class MeritsRebindCommand : LocalizedEntityCommands
{
    [Dependency] private MeritSystem _merits = default!;
    [Dependency] private IPlayerManager _players = default!;

    public override string Command => "merits_rebind";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            shell.WriteLine(Help);
            return;
        }

        if (!_players.TryGetSessionByUsername(args[0], out var session))
        {
            shell.WriteError(Loc.GetString("cmd-merits-no-player"));
            return;
        }

        if (_merits.Rebind(session, shell.Player?.Name ?? "Server") is not { } pda)
        {
            shell.WriteError(Loc.GetString("cmd-merits-rebind-none"));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-merits-rebind-done",
            ("player", session.Name),
            ("pda", EntityManager.GetComponent<MetaDataComponent>(pda).EntityName)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("shell-argument-username-hint"))
            : CompletionResult.Empty;
    }
}

/// <summary>
/// Shows, per job that needs points, how many accounts on record have them and how the running round has
/// decided, then the running round in numbers.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class MeritsStatsCommand : LocalizedEntityCommands
{
    [Dependency] private MeritExamSystem _exam = default!;
    [Dependency] private MeritGateSystem _gate = default!;
    [Dependency] private MeritSystem _merits = default!;
    [Dependency] private MeritManager _manager = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    public override string Command => "merits_stats";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 0)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            shell.WriteLine(Help);
            return;
        }

        var counters = new Dictionary<Guid, Dictionary<string, int>>();
        var passers = new HashSet<(Guid User, string Exam)>();
        try
        {
            foreach (var (user, department, points) in await _manager.GetAllCounters())
            {
                counters.GetOrNew(user)[department] = points;
            }

            passers.UnionWith(await _manager.GetExamPassers());
        }
        catch (Exception e)
        {
            MeritCommandErrors.Report(shell, Command, e);
            return;
        }

        var gateOn = _cfg.GetCVar(MeritCVars.Enabled) && _cfg.GetCVar(MeritCVars.Gate);

        foreach (var gate in _gate.Gates)
        {
            var needsExam = _gate.NeedsExam(gate);
            var count = counters.Count(pair =>
                StandingMath.MeetsGate(gate.Points, pair.Value) && (!needsExam || passers.Contains((pair.Key, gate.Exam!.Value.Id))));

            var state = !gateOn
                ? "cmd-merits-stats-off"
                : !_gate.RoundDecided
                    ? "cmd-merits-stats-undecided"
                    : _gate.IsOpen(gate.Job)
                        ? "cmd-merits-stats-open"
                        : "cmd-merits-stats-locked";

            shell.WriteLine(Loc.GetString("cmd-merits-stats-row",
                ("job", gate.Job.Id),
                ("count", count),
                ("need", string.Join(", ", gate.Points.Select(pair => $"{pair.Key} {pair.Value}"))),
                ("exam", needsExam
                    ? Loc.GetString("cmd-merits-stats-need-exam", ("exam", _exam.ExamName(gate.Exam!.Value)))
                    : string.Empty),
                ("state", Loc.GetString(state))));
        }

        // Each exam a job asks for, then any other with a pass on record.
        var exams = _gate.Gates.Where(gate => gate.Exam != null).Select(gate => gate.Exam!.Value.Id).Distinct().ToList();
        exams.AddRange(passers.Select(pass => pass.Exam).Distinct().Where(exam => !exams.Contains(exam)).Order().ToList());

        foreach (var exam in exams)
        {
            shell.WriteLine(Loc.GetString("cmd-merits-stats-exam",
                ("exam", _exam.ExamName(exam)),
                ("count", passers.Count(pass => pass.Exam == exam))));
        }

        // The running round, from memory only.
        var round = _merits.GetRoundStats();

        shell.WriteLine(Loc.GetString("cmd-merits-stats-round",
            ("entries", round.Entries),
            ("given", round.Given),
            ("taken", round.Taken),
            ("givers", round.Givers),
            ("overturns", round.Overturns),
            ("moves", round.Moves)));

        shell.WriteLine(Loc.GetString("cmd-merits-stats-views",
            ("views", round.Views),
            ("viewers", round.Viewers)));

        foreach (var giver in round.TopGivers)
        {
            shell.WriteLine(Loc.GetString("cmd-merits-stats-giver",
                ("player", giver.Player),
                ("job", giver.Job),
                ("given", giver.Given),
                ("taken", giver.Taken),
                ("people", giver.People)));
        }
    }
}

/// <summary>
/// Shows what a player gave and took from others, newest first, with a total per receiver.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class MeritsGivenCommand : LocalizedEntityCommands
{
    [Dependency] private MeritManager _manager = default!;
    [Dependency] private IPlayerLocator _locator = default!;

    private const int Shown = 50;
    private const int DefaultDays = 30;
    private const int MaxDays = 3650;

    public override string Command => "merits_given";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var days = DefaultDays;
        if (args.Length is < 1 or > 2
            || args.Length == 2 && (!int.TryParse(args[1], out days) || days < 1 || days > MaxDays))
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            shell.WriteLine(Help);
            return;
        }

        List<StandingChange> rows;
        try
        {
            var located = await _locator.LookupIdByNameOrIdAsync(args[0]);
            if (located == null)
            {
                shell.WriteError(Loc.GetString("cmd-merits-no-player"));
                return;
            }

            rows = await _manager.GetGivenOffline(located.UserId, DateTime.UtcNow - TimeSpan.FromDays(days));
        }
        catch (Exception e)
        {
            MeritCommandErrors.Report(shell, Command, e);
            return;
        }

        if (rows.Count == 0)
        {
            shell.WriteLine(Loc.GetString("cmd-merits-show-none"));
            return;
        }

        // Plain text on purpose: the reason and the names were written by players.
        foreach (var row in rows.Take(Shown))
        {
            shell.WriteLine(Loc.GetString("cmd-merits-given-entry",
                ("id", row.Id),
                ("date", row.IssuedAt.ToString("yyyy-MM-dd HH:mm")),
                ("department", row.Department),
                ("amount", MeritCommandErrors.Asked(row)),
                ("applied", MeritCommandErrors.Signed(row.Applied)),
                ("kind", ((StandingChangeKind) row.Kind).ToString()),
                ("state", ((StandingChangeStatus) row.Status).ToString()),
                ("receiver", row.ReceiverName ?? "-"),
                ("receiverId", row.ReceiverUserId.ToString()),
                ("reason", row.Reason)));
        }

        // Every row of the period, not only the ones listed. The totals are of awards and deductions that
        // stand or were overturned; unlike the limit on a pair, they leave out undone and voided ones.
        var totals = rows
            .Where(row => (StandingChangeKind) row.Kind is StandingChangeKind.Award or StandingChangeKind.Deduction
                          && (StandingChangeStatus) row.Status is StandingChangeStatus.Applied or StandingChangeStatus.Overturned)
            .GroupBy(row => row.ReceiverUserId)
            .Select(group => (
                Receiver: group.Key,
                Name: group.First().ReceiverName ?? "-",
                Given: group.Where(row => row.Amount > 0).Sum(row => row.Amount),
                Taken: group.Where(row => row.Amount < 0).Sum(row => -row.Amount)))
            .OrderByDescending(total => total.Given + total.Taken);

        foreach (var total in totals)
        {
            shell.WriteLine(Loc.GetString("cmd-merits-given-total",
                ("receiver", total.Name),
                ("receiverId", total.Receiver.ToString()),
                ("given", total.Given),
                ("taken", total.Taken)));
        }
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length == 1
            ? CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("shell-argument-username-hint"))
            : CompletionResult.Empty;
    }
}

/// <summary>
/// Lists the author and receiver pairs with the most points given in a period. It reads the whole history of
/// that period, so it is a command of its own and not part of merits_stats.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class MeritsPairsCommand : LocalizedEntityCommands
{
    [Dependency] private MeritManager _manager = default!;

    private const int Shown = 20;
    private const int DefaultDays = 30;
    private const int DefaultMin = 15;
    private const int MaxDays = 3650;

    public override string Command => "merits_pairs";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        var days = DefaultDays;
        var min = DefaultMin;
        if (args.Length > 2
            || args.Length >= 1 && (!int.TryParse(args[0], out days) || days < 1 || days > MaxDays)
            || args.Length == 2 && (!int.TryParse(args[1], out min) || min < 1))
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            shell.WriteLine(Help);
            return;
        }

        try
        {
            var pairs = await _manager.GetPairSums(DateTime.UtcNow - TimeSpan.FromDays(days), min, Shown);
            if (pairs.Count == 0)
            {
                shell.WriteLine(Loc.GetString("cmd-merits-pairs-none"));
                return;
            }

            foreach (var (giver, receiver, sum) in pairs)
            {
                shell.WriteLine(Loc.GetString("cmd-merits-pairs-row",
                    ("giver", await _manager.GetUserName(giver)),
                    ("receiver", await _manager.GetUserName(receiver)),
                    ("sum", sum)));
            }
        }
        catch (Exception e)
        {
            MeritCommandErrors.Report(shell, Command, e);
        }
    }
}

/// <summary>
/// Marks an exam as passed for a player, or clears their record of it. Without an exam id it is the command
/// exam.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class MeritsExamCommand : LocalizedEntityCommands
{
    [Dependency] private MeritExamSystem _exam = default!;
    [Dependency] private MeritManager _manager = default!;
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private static readonly string[] Actions = { "pass", "reset" };

    public override string Command => "merits_exam";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length is not (2 or 3))
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            shell.WriteLine(Help);
            return;
        }

        var pass = args[1] == "pass";
        if (!pass && args[1] != "reset")
        {
            shell.WriteError(Loc.GetString("cmd-merits-exam-bad-action"));
            return;
        }

        var wanted = args.Length == 3 ? args[2] : MeritMath.ExamId;
        var exam = ExamIds().FirstOrDefault(id => string.Equals(id, wanted, StringComparison.OrdinalIgnoreCase));
        if (exam == null)
        {
            shell.WriteError(Loc.GetString("cmd-merits-exam-bad-exam",
                ("exam", wanted),
                ("exams", string.Join(", ", ExamIds()))));
            return;
        }

        var name = _exam.ExamName(exam);
        var admin = shell.Player?.Name ?? "Server";

        try
        {
            var located = await _locator.LookupIdByNameOrIdAsync(args[0]);
            if (located == null)
            {
                shell.WriteError(Loc.GetString("cmd-merits-no-player"));
                return;
            }

            if (!pass)
            {
                var removed = await _exam.AdminReset(located.UserId, exam, admin);
                shell.WriteLine(Loc.GetString(
                    removed ? "cmd-merits-exam-reset" : "cmd-merits-exam-reset-none",
                    ("exam", name)));
                return;
            }

            if (await _manager.GetExamOffline(located.UserId, exam) is { Passed: true })
            {
                shell.WriteLine(Loc.GetString("cmd-merits-exam-already", ("exam", name)));
                return;
            }

            if (!await _exam.AdminPass(located.UserId, exam, admin))
            {
                shell.WriteError(Loc.GetString("cmd-merits-no-player"));
                return;
            }
        }
        catch (Exception e)
        {
            MeritCommandErrors.Report(shell, Command, e);
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-merits-exam-passed", ("exam", name)));
    }

    private IEnumerable<string> ExamIds()
    {
        return _prototypes.EnumeratePrototypes<MeritExamPrototype>().Select(exam => exam.ID).Order();
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("shell-argument-username-hint")),
            2 => CompletionResult.FromOptions(Actions),
            3 => CompletionResult.FromHintOptions(ExamIds(), Loc.GetString("cmd-merits-exam-hint-exam")),
            _ => CompletionResult.Empty,
        };
    }
}

/// <summary>
/// What the service record commands share: the answer to an unexpected failure (in practice a database
/// error; the commands are async void, so an exception that escapes them would be unhandled on the main
/// thread) and a little formatting.
/// </summary>
internal static class MeritCommandErrors
{
    public static void Report(IConsoleShell shell, string command, Exception e)
    {
        Logger.GetSawmill("merits").Error($"{command} failed: {e}");
        shell.WriteError(Loc.GetString("cmd-merits-error"));
    }

    public static string Signed(int amount)
    {
        return amount > 0 ? $"+{amount}" : amount.ToString();
    }

    /// <summary>
    /// What a row asked for: a signed amount, or "=n" for a row that set the counter.
    /// </summary>
    public static string Asked(StandingChange row)
    {
        return row.SetValue is { } value ? $"={value}" : Signed(row.Amount);
    }

    public static CompletionResult PlayerThenDepartment(IPrototypeManager prototypes, string[] args)
    {
        switch (args.Length)
        {
            case 1:
                return CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("shell-argument-username-hint"));
            case 2 when prototypes.TryIndex(MeritMath.Rules, out var rules):
                return CompletionResult.FromOptions(rules.Departments.Select(department => department.Id));
            default:
                return CompletionResult.Empty;
        }
    }
}
