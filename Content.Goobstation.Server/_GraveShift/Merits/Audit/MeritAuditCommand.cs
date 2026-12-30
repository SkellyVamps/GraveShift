// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server.Administration;
using Content.Server.GameTicking;
using Content.Shared.Administration;
using Content.Shared.GameTicking;
using Content.Shared.Roles;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.Merits.Audit;

/// <summary>
/// Starts a department audit, optionally of a chosen department.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class MeritAuditCommand : LocalizedEntityCommands
{
    [Dependency] private MeritAuditRuleSystem _audit = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    public override string Command => "merits_audit";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length > 1)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            shell.WriteLine(Help);
            return;
        }

        ProtoId<DepartmentPrototype>? department = null;
        if (args.Length == 1)
        {
            if (!_prototypes.TryIndex(MeritMath.Rules, out var rules) || !rules.AuditDepartments.Contains(args[0]))
            {
                shell.WriteError(Loc.GetString("cmd-merits-bad-department"));
                return;
            }

            department = args[0];
        }

        if (_ticker.RunLevel != GameRunLevel.InRound)
        {
            shell.WriteError(Loc.GetString("cmd-merits-audit-no-round"));
            return;
        }

        if (_audit.IsAuditRunning())
        {
            shell.WriteError(Loc.GetString("cmd-merits-audit-running"));
            return;
        }

        _audit.StartAudit(department, true, shell.Player?.Name ?? "Server");

        // When the inspector has nowhere to arrive the rule is marked abandoned and ends on its next update;
        // an abandoned rule does not count as running.
        shell.WriteLine(Loc.GetString(_audit.IsAuditRunning() ? "cmd-merits-done" : "cmd-merits-audit-failed"));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length != 1 || !_prototypes.TryIndex(MeritMath.Rules, out var rules))
            return CompletionResult.Empty;

        return CompletionResult.FromHintOptions(
            rules.AuditDepartments.Select(department => department.Id),
            Loc.GetString("cmd-merits-audit-hint"));
    }
}

/// <summary>
/// Accepts or rejects an audit report that waits for its verdict.
/// </summary>
[AdminCommand(AdminFlags.Admin)]
public sealed partial class MeritAuditReviewCommand : LocalizedEntityCommands
{
    [Dependency] private MeritAuditRuleSystem _audit = default!;

    public override string Command => "merits_audit_review";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 2 || !int.TryParse(args[0], out var id) || args[1] is not ("accept" or "reject"))
        {
            shell.WriteError(Loc.GetString("cmd-merits-audit-review-bad"));
            shell.WriteLine(Help);
            return;
        }

        if (!_audit.Review(id, args[1] == "accept", shell.Player?.Name ?? "Server"))
        {
            shell.WriteError(Loc.GetString("cmd-merits-audit-review-gone"));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-merits-done"));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromHint(Loc.GetString("cmd-merits-audit-review-hint-id")),
            2 => CompletionResult.FromHintOptions(new[] { "accept", "reject" },
                Loc.GetString("cmd-merits-audit-review-hint-answer")),
            _ => CompletionResult.Empty,
        };
    }
}
