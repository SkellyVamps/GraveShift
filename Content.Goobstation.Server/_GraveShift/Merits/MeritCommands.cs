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

        if (_prototypes.TryIndex(MeritMath.Rules, out var rules))
        {
            foreach (var department in rules.Departments)
            {
                shell.WriteLine(Loc.GetString("cmd-merits-show-standing",
                    ("department", department.Id),
                    ("standing", standing.GetValueOrDefault(department.Id))));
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
