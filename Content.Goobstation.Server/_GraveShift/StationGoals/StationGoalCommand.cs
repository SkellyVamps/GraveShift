// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.GameTicking;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.StationGoals;

/// <summary>
/// Sends, shows, re-faxes or withdraws this round's station goal.
/// </summary>
[AdminCommand(AdminFlags.Fun)]
public sealed partial class StationGoalCommand : LocalizedEntityCommands
{
    [Dependency] private StationGoalSystem _goals = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;

    private const string RandomGoal = "random";

    private static readonly string[] Actions = { "send", "status", "resend", "clear" };

    public override string Command => "stationgoal";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length == 0)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            shell.WriteLine(Help);
            return;
        }

        switch (args[0])
        {
            case "send" when args.Length == 2:
                Send(shell, args[1]);
                break;
            case "status" when args.Length == 1:
                Status(shell);
                break;
            case "resend" when args.Length == 1:
                Resend(shell);
                break;
            case "clear" when args.Length == 1:
                Clear(shell);
                break;
            default:
                shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
                shell.WriteLine(Help);
                break;
        }
    }

    private void Send(IConsoleShell shell, string goalId)
    {
        if (_ticker.RunLevel != GameRunLevel.InRound)
        {
            shell.WriteError(Loc.GetString("cmd-stationgoal-not-in-round"));
            return;
        }

        EntProtoId<StationGoalComponent>? id = null;
        if (goalId != RandomGoal)
        {
            if (!_goals.IsGoalPrototype(goalId))
            {
                shell.WriteError(Loc.GetString("cmd-stationgoal-unknown-goal", ("goal", goalId)));
                return;
            }

            id = new EntProtoId<StationGoalComponent>(goalId);
        }

        var hadGoal = _goals.TryGetCurrentGoal(out _);
        if (!_goals.SendGoal(id, out var sent))
        {
            shell.WriteError(Loc.GetString(_goals.HasEligibleStation()
                ? "cmd-stationgoal-none-possible"
                : "cmd-stationgoal-no-station"));
            return;
        }

        var goal = sent.Value;
        var goalName = PrototypeId(goal.Owner);
        var faxes = _goals.LastDeliveryCount;

        _adminLog.Add(LogType.AdminCommands,
            LogImpact.Medium,
            $"{AdminName(shell)} sent station goal {EntityManager.ToPrettyString(goal.Owner):goal} ({(hadGoal ? "replacing the previous goal" : "no previous goal")})");

        if (hadGoal)
        {
            shell.WriteLine(Loc.GetString("cmd-stationgoal-replaced", ("goal", goalName)));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-stationgoal-sent",
            ("goal", goalName),
            ("station", StationName(goal.Comp.Station)),
            ("faxes", faxes)));
    }

    private void Status(IConsoleShell shell)
    {
        if (!_goals.TryGetCurrentGoal(out var goal))
        {
            shell.WriteLine(Loc.GetString("cmd-stationgoal-no-goal"));
            return;
        }

        var entries = _goals.GetProgress(goal);
        var progress = goal.Comp.Completed ? 1f : StationGoalSystem.GetOverallProgress(entries);

        shell.WriteLine(Loc.GetString("cmd-stationgoal-status-header",
            ("goal", PrototypeId(goal.Owner)),
            ("station", StationName(goal.Comp.Station)),
            ("time", StationGoalSystem.FormatTime(goal.Comp.IssuedAt)),
            ("state", Loc.GetString(goal.Comp.Completed ? "cmd-stationgoal-state-met" : "cmd-stationgoal-state-open")),
            ("percent", StationGoalSystem.ToPercent(progress))));

        foreach (var entry in entries)
        {
            shell.WriteLine(entry.Status);
        }
    }

    private void Resend(IConsoleShell shell)
    {
        if (!_goals.TryGetIssuedRule(out var rule) || !_goals.TryGetCurrentGoal(out var goal))
        {
            shell.WriteError(Loc.GetString("cmd-stationgoal-no-goal"));
            return;
        }

        var faxes = _goals.Deliver(goal, rule.Comp.Delivery, new List<string>());

        _adminLog.Add(LogType.AdminCommands,
            LogImpact.Low,
            $"{AdminName(shell)} re-faxed station goal {EntityManager.ToPrettyString(goal.Owner):goal} to {faxes} fax machines");

        shell.WriteLine(Loc.GetString("cmd-stationgoal-resent", ("faxes", faxes)));
    }

    private void Clear(IConsoleShell shell)
    {
        if (!_goals.TryGetIssuedRule(out var rule) || !_goals.TryGetCurrentGoal(out var goal))
        {
            shell.WriteError(Loc.GetString("cmd-stationgoal-no-goal"));
            return;
        }

        var goalName = PrototypeId(goal.Owner);

        _adminLog.Add(LogType.AdminCommands,
            LogImpact.Medium,
            $"{AdminName(shell)} withdrew station goal {EntityManager.ToPrettyString(goal.Owner):goal}");

        _goals.Withdraw(rule);

        shell.WriteLine(Loc.GetString("cmd-stationgoal-cleared", ("goal", goalName)));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHintOptions(Actions, Loc.GetString("cmd-stationgoal-hint-action")),
            2 when args[0] == "send" => CompletionResult.FromHintOptions(
                _goals.EnumerateGoalPrototypes().Select(proto => proto.ID).Prepend(RandomGoal),
                Loc.GetString("cmd-stationgoal-hint-goal")),
            _ => CompletionResult.Empty,
        };
    }

    private static string AdminName(IConsoleShell shell)
    {
        return shell.Player != null ? shell.Player.Name : "An administrator";
    }

    private string PrototypeId(EntityUid uid)
    {
        return EntityManager.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ?? uid.ToString();
    }

    private string StationName(EntityUid? station)
    {
        return station is { } uid && EntityManager.TryGetComponent<MetaDataComponent>(uid, out var meta)
            ? meta.EntityName
            : string.Empty;
    }
}
