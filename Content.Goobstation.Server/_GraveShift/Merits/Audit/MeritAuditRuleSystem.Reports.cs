// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Text;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Roles;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.Merits.Audit;

// The orders, the reports and the verdicts of a round. They are kept here and not on the rule, so that an
// administrator can still answer a report and a verdict still falls when its rule is gone.
public sealed partial class MeritAuditRuleSystem
{
    private readonly List<AuditOrder> _orders = new();

    // Auditors the admins were already told about: the named department was not used for them.
    private readonly HashSet<NetUserId> _namedRefused = new();

    /// <summary>
    /// One audit, from its order to its verdict.
    /// </summary>
    private sealed class AuditOrder
    {
        public int Id;
        public NetUserId Auditor;
        public string AuditorName = string.Empty;
        public ProtoId<DepartmentPrototype> Department;
        public TimeSpan ReportFrom;
        public List<(EntityUid Mind, NetUserId Account)> Members = new();

        // Set by the report. Null while the audit is open.
        public MeritAuditOutcome? Outcome;
        public TimeSpan VerdictAt;
        public EntityUid Terminal;

        // An administrator's answer, null while nobody gave one.
        public bool? Review;
        public bool Settled;
    }

    private AuditOrder? OpenOrder(NetUserId auditor)
    {
        return _orders.FirstOrDefault(order => order.Auditor == auditor && order.Outcome == null);
    }

    private bool VerdictPending()
    {
        return _orders.Any(order => order.Outcome != null && !order.Settled);
    }

    private int AuditsLeft()
    {
        return Math.Max(_cfg.GetCVar(MeritCVars.AuditMaxPerRound) - _orders.Count, 0);
    }

    private bool AuditsAllowed()
    {
        return _ticker.RunLevel == GameRunLevel.InRound && _cfg.GetCVar(MeritCVars.Enabled);
    }

    /// <summary>
    /// Draws a department, fixes who it consists of and prints the order.
    /// </summary>
    /// <returns>The answer for the auditor.</returns>
    private string OrderAudit(Entity<MeritAuditRuleComponent> rule, EntityUid terminal, NetUserId auditor)
    {
        if (OpenOrder(auditor) != null)
            return Loc.GetString("merits-audit-start-open");

        if (AuditsLeft() <= 0)
            return Loc.GetString("merits-audit-start-limit");

        if (!AuditsAllowed() || DrawDepartment(rule.Comp, auditor) is not { } department)
            return Loc.GetString("merits-audit-start-none");

        var order = new AuditOrder
        {
            Id = _orders.Count + 1,
            Auditor = auditor,
            AuditorName = rule.Comp.InspectorName,
            Department = department,
            ReportFrom = Timing.CurTime + TimeSpan.FromMinutes(_cfg.GetCVar(MeritCVars.AuditReportMinMinutes)),
            Members = _merits.AuditMembers(department),
        };
        _orders.Add(order);

        var name = DepartmentName(department);
        QueuePrint(terminal,
            Loc.GetString("merits-audit-order-name"),
            Loc.GetString("merits-audit-order-text",
                ("id", order.Id),
                ("name", FormattedMessage.EscapeText(order.AuditorName)),
                ("department", name)));

        Announce(Loc.GetString("merits-audit-announce-order", ("department", name), ("name", order.AuditorName)));
        _merits.AuditLog(LogImpact.Low,
            $"Department audit {order.Id}: {order.AuditorName} ({PlayerName(auditor)}) ordered an audit of {department.Id}, {order.Members.Count} members");

        return Loc.GetString("merits-audit-start-ok");
    }

    /// <summary>
    /// The department of the next order: the one an administrator named for the first, else a random one
    /// with enough living crew that nobody audited yet. Never one the auditor's account belonged to.
    /// </summary>
    private ProtoId<DepartmentPrototype>? DrawDepartment(MeritAuditRuleComponent comp, NetUserId auditor)
    {
        // A named department still may not be one the auditor belonged to; it is then drawn like any other.
        if (_orders.Count == 0 && comp.ForcedDepartment is { } forced)
        {
            if (!_merits.DepartmentsOfAccount(auditor).Contains(forced))
                return forced;

            // Once per auditor: with nothing else to draw, every press of Start comes back here.
            if (_namedRefused.Add(auditor))
            {
                _merits.AuditAlert(
                    $"Department audit: {forced.Id} was named, but {PlayerName(auditor)} belonged to it, so it is not used for them");
            }
        }

        var eligible = EligibleDepartments(auditor);
        eligible.RemoveAll(department => _orders.Any(order => order.Department == department));

        if (eligible.Count == 0)
            return null;

        return RobustRandom.Pick(eligible);
    }

    /// <summary>
    /// Takes the report on the open audit and starts the wait for CentCom's answer.
    /// </summary>
    /// <returns>The answer for the auditor.</returns>
    private string FileReport(EntityUid terminal, NetUserId auditor, MeritAuditOutcome outcome, string? text)
    {
        if (!AuditsAllowed() || OpenOrder(auditor) is not { } order || !Enum.IsDefined(outcome))
            return Loc.GetString("merits-audit-report-none");

        if (Timing.CurTime < order.ReportFrom)
            return Loc.GetString("merits-audit-report-early");

        var report = CleanReport(text);
        if (report.Length is < MeritAuditText.MinLength or > MeritAuditText.MaxLength)
        {
            return Loc.GetString("merits-audit-report-length",
                ("min", MeritAuditText.MinLength),
                ("max", MeritAuditText.MaxLength));
        }

        var earlier = _orders.Count(other => other.Outcome != null);
        order.Outcome = outcome;
        order.Terminal = terminal;
        order.VerdictAt = Timing.CurTime + TimeSpan.FromSeconds(StandingMath.VerdictSeconds(
            earlier,
            _cfg.GetCVar(MeritCVars.AuditVerdictBaseSeconds),
            _cfg.GetCVar(MeritCVars.AuditVerdictStepSeconds),
            _cfg.GetCVar(MeritCVars.AuditVerdictMaxSeconds)));

        _merits.AuditAlert(
            $"Audit report {order.Id} by {order.AuditorName} ({PlayerName(auditor)}) on {order.Department.Id}: {outcome}. Answer with merits_audit_review {order.Id} accept|reject. Report: {report}");

        return Loc.GetString("merits-audit-report-ok");
    }

    /// <summary>
    /// Trims a report and drops control characters other than line breaks.
    /// </summary>
    private static string CleanReport(string? text)
    {
        // Anything far over the limit is refused without being walked through.
        if (text == null || text.Length > MeritAuditText.MaxLength * 4)
            return text ?? string.Empty;

        var builder = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (character == '\n' || !char.IsControl(character))
                builder.Append(character);
        }

        return builder.ToString().Trim();
    }

    /// <summary>
    /// An administrator accepts or rejects a report that waits for its verdict.
    /// </summary>
    /// <returns>False when no report with that number is waiting.</returns>
    public bool Review(int id, bool accept, string adminName)
    {
        if (_orders.FirstOrDefault(order => order.Id == id) is not { Outcome: not null, Settled: false } waiting)
            return false;

        waiting.Review = accept;
        _merits.AuditLog(LogImpact.Medium,
            $"{adminName} {(accept ? "accepted" : "rejected")} audit report {id} ({waiting.Outcome} on {waiting.Department.Id})");
        return true;
    }

    private void SettleDueReports()
    {
        foreach (var order in _orders)
        {
            if (order.Outcome != null && !order.Settled && Timing.CurTime >= order.VerdictAt)
                Settle(order, true);
        }
    }

    private int PointsOf(MeritAuditOutcome outcome)
    {
        return outcome switch
        {
            MeritAuditOutcome.Clean => _cfg.GetCVar(MeritCVars.AuditPointsClean),
            MeritAuditOutcome.Serious => -_cfg.GetCVar(MeritCVars.AuditPointsSerious),
            MeritAuditOutcome.Obstructed => -_cfg.GetCVar(MeritCVars.AuditPointsObstructed),
            _ => 0,
        };
    }

    /// <summary>
    /// The verdict. A rejected report does nothing. A report that takes points away does nothing unless an
    /// administrator accepted it. Everything else stands.
    /// </summary>
    private void Settle(AuditOrder order, bool print)
    {
        order.Settled = true;
        var outcome = order.Outcome!.Value;
        var points = PointsOf(outcome);
        var accepted = order.Review
                       ?? !(points < 0 && _cfg.GetCVar(MeritCVars.AuditNegativeNeedsReview));

        var outcomeName = Loc.GetString($"merits-audit-outcome-{outcome.ToString().ToLowerInvariant()}");
        var verdict = order.Review == false
            ? Loc.GetString("merits-audit-result-returned")
            : Loc.GetString(accepted ? "merits-audit-result-upheld" : "merits-audit-result-noted", ("outcome", outcomeName));

        if (accepted)
            Carry(order, outcome, points, outcomeName);

        var department = DepartmentName(order.Department);
        Announce(Loc.GetString("merits-audit-announce-verdict", ("department", department), ("verdict", verdict)));
        _merits.AuditLog(LogImpact.Medium,
            $"Department audit {order.Id}: verdict on {order.Department.Id}: {outcome}, {(accepted ? "accepted" : "not accepted")}");

        if (!print)
            return;

        var moved = accepted ? points : 0;
        QueuePrint(order.Terminal,
            Loc.GetString("merits-audit-verdict-name"),
            Loc.GetString("merits-audit-verdict-text",
                ("id", order.Id),
                ("department", department),
                ("verdict", verdict),
                ("points", moved > 0 ? $"+{moved}" : moved.ToString())));
        RefreshTerminals();
    }

    /// <summary>
    /// Moves the points of an accepted report and counts it for the auditor.
    /// </summary>
    private void Carry(AuditOrder order, MeritAuditOutcome outcome, int points, string outcomeName)
    {
        if (points != 0)
        {
            var reason = Loc.GetString("merits-audit-reason", ("outcome", outcomeName));
            _ = _merits.ApplyAuditVerdict(order.Members, order.Department, points, order.AuditorName, reason);
        }

        if (outcome != MeritAuditOutcome.Impossible)
        {
            _ = _merits.RecordAuditReport(order.Auditor,
                order.AuditorName,
                Loc.GetString("merits-audit-report-reason"),
                Loc.GetString("merits-audit-reward-reason"));
        }
    }

    /// <summary>
    /// The round is closing: reports still waiting get their verdict at once. At the clean-up everything of
    /// the round is forgotten.
    /// </summary>
    private void OnRoundClosing(bool cleanup)
    {
        foreach (var order in _orders)
        {
            if (order.Outcome != null && !order.Settled)
                Settle(order, !cleanup);
        }

        if (!cleanup)
            return;

        _orders.Clear();
        _namedRefused.Clear();
        _printing.Clear();
    }

    private string PlayerName(NetUserId user)
    {
        return _player.TryGetSessionById(user, out var session) ? session.Name : user.ToString();
    }
}
