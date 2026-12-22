// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server.Administration;
using Content.Server.Database;
using Content.Shared.Administration;
using Content.Shared.Roles;
using Robust.Shared.Configuration;
using Robust.Shared.Console;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.Merits;

/// <summary>
/// Shows a player's standing and their recent service record entries.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class MeritsShowCommand : LocalizedEntityCommands
{
    [Dependency] private MeritManager _manager = default!;
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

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

        LocatedPlayerData? located;
        List<MeritEntry> rows;
        try
        {
            located = await _locator.LookupIdByNameOrIdAsync(args[0]);
            if (located == null)
            {
                shell.WriteError(Loc.GetString("cmd-merits-no-player"));
                return;
            }

            rows = await _manager.GetEntriesOffline(located.UserId);
        }
        catch (Exception e)
        {
            MeritCommandErrors.Report(shell, Command, e);
            return;
        }

        var standing = _manager.ComputeStanding(rows);
        var sums = _manager.ComputeSums(rows);

        if (_prototypes.TryIndex(MeritMath.Rules, out var rules))
        {
            foreach (var department in rules.Departments)
            {
                var reads = standing.GetValueOrDefault(department.Id);
                var sum = sums.GetValueOrDefault(department.Id);

                // The floor is only how the standing reads; the sum underneath can be lower.
                shell.WriteLine(sum < reads
                    ? Loc.GetString("cmd-merits-show-sum",
                        ("department", department.Id),
                        ("standing", reads),
                        ("sum", sum))
                    : Loc.GetString("cmd-merits-show-standing",
                        ("department", department.Id),
                        ("standing", reads)));
            }
        }

        shell.WriteLine(Loc.GetString("cmd-merits-show-total", ("total", standing.Values.Sum())));

        if (rows.Count == 0)
        {
            shell.WriteLine(Loc.GetString("cmd-merits-show-none"));
            return;
        }

        var now = DateTime.UtcNow;
        var lapseDays = _cfg.GetCVar(MeritCVars.DemeritLapseDays);

        foreach (var row in rows.Take(Shown))
        {
            var status = (MeritEntryStatus) row.Status;
            var state = status == MeritEntryStatus.Filed && MeritMath.HasLapsed(row.Amount, row.IssuedAt, now, lapseDays)
                ? "Lapsed"
                : status.ToString();

            // Plain text on purpose: the note and the names were written by players.
            shell.WriteLine(Loc.GetString("cmd-merits-show-entry",
                ("id", row.Id),
                ("date", row.IssuedAt.ToString("yyyy-MM-dd HH:mm")),
                ("department", row.Department),
                ("amount", row.Amount > 0 ? $"+{row.Amount}" : row.Amount.ToString()),
                ("reason", row.ReasonId),
                ("state", state),
                ("giver", row.GiverName ?? "-"),
                ("giverId", row.GiverUserId?.ToString() ?? "-"),
                ("note", row.Note ?? string.Empty)));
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
/// Adds an administrative entry to a player's service record.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class MeritsGrantCommand : LocalizedEntityCommands
{
    [Dependency] private MeritSystem _merits = default!;
    [Dependency] private IPlayerLocator _locator = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    public const int MaxAmount = 50;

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

        if (!int.TryParse(args[2], out var amount) || amount == 0 || Math.Abs(amount) > MaxAmount)
        {
            shell.WriteError(Loc.GetString("cmd-merits-bad-amount"));
            return;
        }

        var note = string.Join(' ', args.Skip(3));
        var admin = shell.Player?.Name ?? "Server";

        try
        {
            var located = await _locator.LookupIdByNameOrIdAsync(args[0]);
            if (located == null || !await _merits.AdminGrant(located.UserId, args[1], amount, admin, note))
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

        shell.WriteLine(Loc.GetString("cmd-merits-done"));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        switch (args.Length)
        {
            case 1:
                return CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("shell-argument-username-hint"));
            case 2 when _prototypes.TryIndex(MeritMath.Rules, out var rules):
                return CompletionResult.FromOptions(rules.Departments.Select(department => department.Id));
            default:
                return CompletionResult.Empty;
        }
    }
}

/// <summary>
/// Voids a service record entry, or restores a voided one.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class MeritsVoidCommand : LocalizedEntityCommands
{
    [Dependency] private MeritSystem _merits = default!;
    [Dependency] private MeritManager _manager = default!;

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
            if (await _manager.GetEntry(id) is not { } row)
            {
                shell.WriteError(Loc.GetString("cmd-merits-no-entry"));
                return;
            }

            voided = row.Status != (int) MeritEntryStatus.Voided;

            if (!await _merits.AdminSetVoided(id, voided, admin))
            {
                shell.WriteError(Loc.GetString("cmd-merits-no-entry"));
                return;
            }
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
/// Shows how many accounts meet each merit requirement and whether the job is held open.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class MeritsStatsCommand : LocalizedEntityCommands
{
    [Dependency] private MeritGateSystem _gate = default!;
    [Dependency] private MeritSystem _merits = default!;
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

        try
        {
            // Through the system, so that clients are told when a job opened or locked.
            await _merits.RecountAndPush();
        }
        catch (Exception e)
        {
            MeritCommandErrors.Report(shell, Command, e);
            return;
        }

        var gateOn = _cfg.GetCVar(MeritCVars.Enabled) && _cfg.GetCVar(MeritCVars.Gate);

        foreach (var gate in _gate.Gates)
        {
            var state = !gateOn
                ? "cmd-merits-stats-off"
                : _gate.IsWaived(gate.Job)
                    ? "cmd-merits-stats-waived"
                    : "cmd-merits-stats-locked";

            shell.WriteLine(Loc.GetString("cmd-merits-stats-row",
                ("job", gate.Job.Id),
                ("count", _gate.QualifiedCount(gate.Job)),
                ("need", gate.Standing),
                ("department", gate.Department?.Id ?? Loc.GetString("cmd-merits-stats-total")),
                ("state", Loc.GetString(state))));
        }

        // The running round, from memory only.
        var round = _merits.GetRoundStats();

        shell.WriteLine(Loc.GetString("cmd-merits-stats-round",
            ("entries", round.Entries),
            ("merits", round.Merits),
            ("demerits", round.Demerits),
            ("givers", round.Givers),
            ("moves", round.Moves)));

        shell.WriteLine(Loc.GetString("cmd-merits-stats-views",
            ("views", round.Views),
            ("viewers", round.Viewers)));

        foreach (var giver in round.TopGivers)
        {
            shell.WriteLine(Loc.GetString("cmd-merits-stats-giver",
                ("player", giver.Player),
                ("job", giver.Job),
                ("merits", giver.Merits),
                ("demerits", giver.Demerits),
                ("people", giver.People)));
        }
    }
}

/// <summary>
/// Shows what a player recorded for others, newest first, with a total per receiver.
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

        List<MeritEntry> rows;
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

        // Plain text on purpose: the note and the names were written by players.
        foreach (var row in rows.Take(Shown))
        {
            shell.WriteLine(Loc.GetString("cmd-merits-given-entry",
                ("id", row.Id),
                ("date", row.IssuedAt.ToString("yyyy-MM-dd HH:mm")),
                ("department", row.Department),
                ("amount", row.Amount > 0 ? $"+{row.Amount}" : row.Amount.ToString()),
                ("reason", row.ReasonId),
                ("state", ((MeritEntryStatus) row.Status).ToString()),
                ("receiver", row.ReceiverName ?? "-"),
                ("receiverId", row.ReceiverUserId.ToString()),
                ("note", row.Note ?? string.Empty)));
        }

        // Every row of the period, not only the ones listed; voided and struck entries do not count.
        var totals = rows
            .Where(row => row.Status is not ((int) MeritEntryStatus.Voided or (int) MeritEntryStatus.Struck))
            .GroupBy(row => row.ReceiverUserId)
            .Select(group => (
                Receiver: group.Key,
                Name: group.First().ReceiverName ?? "-",
                Merits: group.Where(row => row.Amount > 0).Sum(row => row.Amount),
                Demerits: group.Where(row => row.Amount < 0).Sum(row => -row.Amount)))
            .OrderByDescending(total => total.Merits + total.Demerits);

        foreach (var total in totals)
        {
            shell.WriteLine(Loc.GetString("cmd-merits-given-total",
                ("receiver", total.Name),
                ("receiverId", total.Receiver.ToString()),
                ("merits", total.Merits),
                ("demerits", total.Demerits)));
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
/// Lists the giver and receiver pairs with the most merit points in a period. It reads the whole ledger of
/// that period, so it is a command of its own and not part of merits_stats.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class MeritsPairsCommand : LocalizedEntityCommands
{
    [Dependency] private MeritManager _manager = default!;

    private const int Shown = 20;
    private const int DefaultDays = 30;
    private const int DefaultMin = 6;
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
/// Marks the command exam as passed for a player, or clears their exam results.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class MeritsExamCommand : LocalizedEntityCommands
{
    [Dependency] private MeritExamSystem _exam = default!;
    [Dependency] private MeritManager _manager = default!;
    [Dependency] private IPlayerLocator _locator = default!;

    private static readonly string[] Actions = { "pass", "reset" };

    public override string Command => "merits_exam";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 2)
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
                var count = await _exam.AdminReset(located.UserId, admin);
                shell.WriteLine(Loc.GetString("cmd-merits-exam-reset", ("count", count)));
                return;
            }

            if (MeritManager.HasPassedExam(await _manager.GetEntriesOffline(located.UserId)))
            {
                shell.WriteLine(Loc.GetString("cmd-merits-exam-already"));
                return;
            }

            if (!await _exam.AdminPass(located.UserId, admin))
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

        shell.WriteLine(Loc.GetString("cmd-merits-exam-passed"));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(CompletionHelper.SessionNames(), Loc.GetString("shell-argument-username-hint")),
            2 => CompletionResult.FromOptions(Actions),
            _ => CompletionResult.Empty,
        };
    }
}

/// <summary>
/// What the service record commands do with an unexpected failure (in practice a database error). The commands
/// are async void, so an exception that escapes them would be unhandled on the main thread.
/// </summary>
internal static class MeritCommandErrors
{
    public static void Report(IConsoleShell shell, string command, Exception e)
    {
        Logger.GetSawmill("merits").Error($"{command} failed: {e}");
        shell.WriteError(Loc.GetString("cmd-merits-error"));
    }
}
