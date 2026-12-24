// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Goobstation.Shared._GraveShift.Merits;

/// <summary>
/// Settings of the service record (standing points). The defaults are the owner's decisions, see
/// Docs/Designs/standing-points-design.md. Job thresholds are in the rules prototype, not here.
/// </summary>
[CVarDefs]
public sealed class MeritCVars
{
    /// <summary>
    /// Master switch: changes, notices, PDA install and state. When off the feature is inert and records are kept.
    /// </summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("graveshift.merits.enabled", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Whether standing points lock the jobs listed in the rules prototype.
    /// </summary>
    public static readonly CVarDef<bool> Gate =
        CVarDef.Create("graveshift.merits.gate", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Read once at server start: when true and game.role_timer_override is empty, its default becomes the
    /// override that drops the playtime requirements of the jobs that need points.
    /// </summary>
    public static readonly CVarDef<bool> ReplaceHours =
        CVarDef.Create("graveshift.merits.replace_hours", true, CVar.SERVERONLY);

    /// <summary>
    /// The highest value of a counter. Points past it are lost.
    /// </summary>
    public static readonly CVarDef<int> PointsMax =
        CVarDef.Create("graveshift.merits.points_max", 230, CVar.SERVER | CVar.REPLICATED);

    #region Limits

    /// <summary>
    /// Department head: most points up and down for one employee in a round.
    /// </summary>
    public static readonly CVarDef<int> HeadEmployeePlus =
        CVarDef.Create("graveshift.merits.head_employee_plus", 10, CVar.SERVERONLY);

    public static readonly CVarDef<int> HeadEmployeeMinus =
        CVarDef.Create("graveshift.merits.head_employee_minus", 8, CVar.SERVERONLY);

    /// <summary>
    /// Department head: points up and down across the department in a round, for each of X members.
    /// </summary>
    public static readonly CVarDef<int> HeadPoolPlusPerX =
        CVarDef.Create("graveshift.merits.head_pool_plus_per_x", 7, CVar.SERVERONLY);

    public static readonly CVarDef<int> HeadPoolMinusPerX =
        CVarDef.Create("graveshift.merits.head_pool_minus_per_x", 2, CVar.SERVERONLY);

    /// <summary>
    /// Captain, station AI and Head of Personnel: most points up and down for one employee in a round.
    /// </summary>
    public static readonly CVarDef<int> StationEmployeePlus =
        CVarDef.Create("graveshift.merits.station_employee_plus", 12, CVar.SERVERONLY);

    public static readonly CVarDef<int> StationEmployeeMinus =
        CVarDef.Create("graveshift.merits.station_employee_minus", 10, CVar.SERVERONLY);

    /// <summary>
    /// Captain, station AI and Head of Personnel: points up and down across the station in a round, for
    /// each of X players.
    /// </summary>
    public static readonly CVarDef<int> StationPoolPlusPerX =
        CVarDef.Create("graveshift.merits.station_pool_plus_per_x", 4, CVar.SERVERONLY);

    public static readonly CVarDef<int> StationPoolMinusPerX =
        CVarDef.Create("graveshift.merits.station_pool_minus_per_x", 1, CVar.SERVERONLY);

    /// <summary>
    /// The window, in hours, of the limit on what one author may give one player.
    /// </summary>
    public static readonly CVarDef<int> PairHours =
        CVarDef.Create("graveshift.merits.pair_hours", 48, CVar.SERVERONLY);

    public static readonly CVarDef<int> PairPlus =
        CVarDef.Create("graveshift.merits.pair_plus", 15, CVar.SERVERONLY);

    public static readonly CVarDef<int> PairMinus =
        CVarDef.Create("graveshift.merits.pair_minus", 10, CVar.SERVERONLY);

    /// <summary>
    /// Decisions the Captain's seat and the station AI's seat may each overturn in a round.
    /// </summary>
    public static readonly CVarDef<int> OverturnsTop =
        CVarDef.Create("graveshift.merits.overturns_top", 3, CVar.SERVERONLY);

    /// <summary>
    /// Decisions the Head of Personnel's seat may overturn in a round.
    /// </summary>
    public static readonly CVarDef<int> OverturnsPersonnel =
        CVarDef.Create("graveshift.merits.overturns_personnel", 1, CVar.SERVERONLY);

    /// <summary>
    /// The lowest number of players a pool is multiplied by. X itself is fixed when the round starts.
    /// </summary>
    public static readonly CVarDef<int> XFloor =
        CVarDef.Create("graveshift.merits.x_floor", 1, CVar.SERVERONLY);

    #endregion

    #region Who holds a rank

    /// <summary>
    /// "first_holder" (default): besides whoever held the job when the round started, the first player to
    /// join a rank job that nobody held until then holds the rank. "never": round start only.
    /// </summary>
    public static readonly CVarDef<string> RankLateJoin =
        CVarDef.Create("graveshift.merits.rank_late_join", "first_holder", CVar.SERVERONLY);

    /// <summary>
    /// Whether the station AI holds the same rank as the Captain.
    /// </summary>
    public static readonly CVarDef<bool> AiRank =
        CVarDef.Create("graveshift.merits.ai_rank", true, CVar.SERVERONLY);

    /// <summary>
    /// True (default): a rank holder who is moved to another job, with the crew ledger or by a write to
    /// their own spawn card at the ID card console, loses the rank until they are moved back to the job they
    /// joined as. A move only ever takes a rank away; it never grants one.
    /// </summary>
    public static readonly CVarDef<bool> ConsoleDemotes =
        CVarDef.Create("graveshift.merits.console_demotes", true, CVar.SERVERONLY);

    /// <summary>
    /// True (default): a rank holder's requests are answered only when they come from the crew ledger of the
    /// PDA that was issued to them when they joined, while they have that PDA open. A rank without a PDA (the
    /// station AI) is not bound by it.
    /// </summary>
    public static readonly CVarDef<bool> OwnPda =
        CVarDef.Create("graveshift.merits.own_pda", true, CVar.SERVERONLY);

    /// <summary>
    /// How many job changes one seat may make in a round with the crew ledger.
    /// </summary>
    public static readonly CVarDef<int> MovesPerRound =
        CVarDef.Create("graveshift.merits.moves_per_round", 10, CVar.SERVERONLY);

    #endregion

    #region Antagonists

    /// <summary>
    /// Which changes an antagonist received are undone at round end. "while_antag" (default): those received
    /// while that character was an antagonist. "whole_round": every change the account received in a round
    /// in which it was an antagonist. "off": none.
    /// </summary>
    public static readonly CVarDef<string> AntagUndo =
        CVarDef.Create("graveshift.merits.antag_undo", "while_antag", CVar.SERVERONLY);

    /// <summary>
    /// Which changes an antagonist made are undone at round end. "deductions" (default): what they took
    /// away. "all": everything they gave or took. "stand": nothing.
    /// </summary>
    public static readonly CVarDef<string> AntagGiven =
        CVarDef.Create("graveshift.merits.antag_given", "deductions", CVar.SERVERONLY);

    #endregion

    #region Safeguards and watching

    /// <summary>
    /// Living connected crew needed before points can be changed. 1 means no limit in practice.
    /// </summary>
    public static readonly CVarDef<int> MinCrew =
        CVarDef.Create("graveshift.merits.min_crew", 1, CVar.SERVERONLY);

    /// <summary>
    /// Round age, and the receiver's time since joining, needed before points can be changed. 0 means none.
    /// </summary>
    public static readonly CVarDef<int> MinRoundMinutes =
        CVarDef.Create("graveshift.merits.min_round_minutes", 0, CVar.SERVERONLY);

    /// <summary>
    /// Minutes a department head waits before changing the points of someone who was just moved into the
    /// department. 0 means none.
    /// </summary>
    public static readonly CVarDef<int> MovedInWait =
        CVarDef.Create("graveshift.merits.moved_in_wait", 0, CVar.SERVERONLY);

    /// <summary>
    /// How many days back a connected author's own changes are kept in memory, for the admin commands. The
    /// limit on one author and one player always has its own window, whatever this says.
    /// </summary>
    public static readonly CVarDef<int> WatchWindowDays =
        CVarDef.Create("graveshift.merits.watch_window_days", 7, CVar.SERVERONLY);

    /// <summary>
    /// Admin alert: one player has changed people's jobs this many times this round. 0 off.
    /// </summary>
    public static readonly CVarDef<int> WatchRoundMoves =
        CVarDef.Create("graveshift.merits.watch_round_moves", 6, CVar.SERVERONLY);

    /// <summary>
    /// Admin alert: one seat has used this share (percent) of a round's pool. 0 off.
    /// </summary>
    public static readonly CVarDef<int> WatchPoolPercent =
        CVarDef.Create("graveshift.merits.watch_pool_percent", 80, CVar.SERVERONLY);

    /// <summary>
    /// Admin alert: one account has gained this many points in one round, from everyone together. 0 off.
    /// Nothing is refused.
    /// </summary>
    public static readonly CVarDef<int> WatchReceiverRound =
        CVarDef.Create("graveshift.merits.watch_receiver_round", 25, CVar.SERVERONLY);

    /// <summary>
    /// Whether the round's awards and deductions are listed in the round-end summary.
    /// </summary>
    public static readonly CVarDef<bool> RoundEndSummary =
        CVarDef.Create("graveshift.merits.roundend_summary", true, CVar.SERVERONLY);

    #endregion

    #region Command exam

    /// <summary>
    /// Command exam: whether a passed exam is part of qualifying for the gates marked "exam".
    /// </summary>
    public static readonly CVarDef<bool> ExamRequired =
        CVarDef.Create("graveshift.merits.exam_required", true, CVar.SERVERONLY);

    /// <summary>
    /// Command exam: minutes to wait after a failed attempt. 0 means none.
    /// </summary>
    public static readonly CVarDef<int> ExamRetryMinutes =
        CVarDef.Create("graveshift.merits.exam_retry_minutes", 30, CVar.SERVERONLY);

    #endregion

    #region Audit

    /// <summary>
    /// Department audit: whether the event does anything when a scheduler picks it.
    /// </summary>
    public static readonly CVarDef<bool> AuditEnabled =
        CVarDef.Create("graveshift.merits.audit_enabled", true, CVar.SERVERONLY);

    /// <summary>
    /// Department audit: living connected crew a department needs to be audited.
    /// </summary>
    public static readonly CVarDef<int> AuditMinDepartmentCrew =
        CVarDef.Create("graveshift.merits.audit_min_department_crew", 3, CVar.SERVERONLY);

    /// <summary>
    /// Department audit: minutes the auditor ghost role stays on offer.
    /// </summary>
    public static readonly CVarDef<int> AuditWaitMinutes =
        CVarDef.Create("graveshift.merits.audit_wait_minutes", 10, CVar.SERVERONLY);

    /// <summary>
    /// Department audit: whether the auditor arrives on a shuttle. When off, or when the shuttle cannot be
    /// loaded or finds no free dock, the auditor appears at an arrivals spawn point.
    /// </summary>
    public static readonly CVarDef<bool> AuditShuttle =
        CVarDef.Create("graveshift.merits.audit_shuttle", true, CVar.SERVERONLY);

    /// <summary>
    /// Department audit: how many audits may be ordered in a round.
    /// </summary>
    public static readonly CVarDef<int> AuditMaxPerRound =
        CVarDef.Create("graveshift.merits.audit_max_per_round", 3, CVar.SERVERONLY);

    /// <summary>
    /// Department audit: whether a report that takes points away counts only when an administrator accepts it.
    /// </summary>
    public static readonly CVarDef<bool> AuditNegativeNeedsReview =
        CVarDef.Create("graveshift.merits.audit_negative_needs_review", true, CVar.SERVERONLY);

    /// <summary>
    /// Department audit: minutes between an order and the earliest report on it.
    /// </summary>
    public static readonly CVarDef<int> AuditReportMinMinutes =
        CVarDef.Create("graveshift.merits.audit_report_min_minutes", 5, CVar.SERVERONLY);

    /// <summary>
    /// Department audit: points each member gains on a "no violations" report.
    /// </summary>
    public static readonly CVarDef<int> AuditPointsClean =
        CVarDef.Create("graveshift.merits.audit_points_clean", 2, CVar.SERVERONLY);

    /// <summary>
    /// Department audit: points each member loses on a "serious violations" report.
    /// </summary>
    public static readonly CVarDef<int> AuditPointsSerious =
        CVarDef.Create("graveshift.merits.audit_points_serious", 2, CVar.SERVERONLY);

    /// <summary>
    /// Department audit: points each member loses when the department obstructed the inspection.
    /// </summary>
    public static readonly CVarDef<int> AuditPointsObstructed =
        CVarDef.Create("graveshift.merits.audit_points_obstructed", 4, CVar.SERVERONLY);

    /// <summary>
    /// Department audit: seconds until the verdict on the first report of a round.
    /// </summary>
    public static readonly CVarDef<int> AuditVerdictBaseSeconds =
        CVarDef.Create("graveshift.merits.audit_verdict_base_seconds", 120, CVar.SERVERONLY);

    /// <summary>
    /// Department audit: seconds each earlier report of the round adds to the wait.
    /// </summary>
    public static readonly CVarDef<int> AuditVerdictStepSeconds =
        CVarDef.Create("graveshift.merits.audit_verdict_step_seconds", 120, CVar.SERVERONLY);

    /// <summary>
    /// Department audit: the longest wait for a verdict, in seconds.
    /// </summary>
    public static readonly CVarDef<int> AuditVerdictMaxSeconds =
        CVarDef.Create("graveshift.merits.audit_verdict_max_seconds", 600, CVar.SERVERONLY);

    /// <summary>
    /// Department audit: accepted reports, not counting "inspection impossible", that earn the auditor one
    /// Command point.
    /// </summary>
    public static readonly CVarDef<int> AuditReportsPerPoint =
        CVarDef.Create("graveshift.merits.audit_reports_per_point", 3, CVar.SERVERONLY);

    #endregion
}
