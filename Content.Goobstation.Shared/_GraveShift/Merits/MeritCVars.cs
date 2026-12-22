// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Configuration;

namespace Content.Goobstation.Shared._GraveShift.Merits;

/// <summary>
/// Settings of the service record (merits and demerits). The defaults are the owner's decisions,
/// see Docs/Designs/owner-decisions.md.
/// </summary>
[CVarDefs]
public sealed class MeritCVars
{
    /// <summary>
    /// Master switch: issuing, notices, PDA install and state. When off the feature is inert and records are kept.
    /// </summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("graveshift.merits.enabled", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Whether standing locks the jobs listed in the rules prototype.
    /// </summary>
    public static readonly CVarDef<bool> Gate =
        CVarDef.Create("graveshift.merits.gate", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Read once at server start: when true and game.role_timer_override is empty, its default becomes the
    /// override that drops the playtime requirements of the seven command jobs.
    /// </summary>
    public static readonly CVarDef<bool> ReplaceHours =
        CVarDef.Create("graveshift.merits.replace_hours", true, CVar.SERVERONLY);

    /// <summary>
    /// "off", "optional" or "required" (required means at least 10 characters).
    /// </summary>
    public static readonly CVarDef<string> NoteMode =
        CVarDef.Create("graveshift.merits.note_mode", "optional", CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// "none", "receiver" or "both": whose antagonist round strikes an entry. "none" means everything counts.
    /// </summary>
    public static readonly CVarDef<string> AntagRule =
        CVarDef.Create("graveshift.merits.antag_rule", "none", CVar.SERVERONLY);

    /// <summary>
    /// Living connected crew needed before entries can be recorded.
    /// </summary>
    public static readonly CVarDef<int> MinCrew =
        CVarDef.Create("graveshift.merits.min_crew", 5, CVar.SERVERONLY);

    /// <summary>
    /// Round age, and the receiver's time since joining, needed before entries can be recorded.
    /// </summary>
    public static readonly CVarDef<int> MinRoundMinutes =
        CVarDef.Create("graveshift.merits.min_round_minutes", 10, CVar.SERVERONLY);

    /// <summary>
    /// Most merits, and most demerits, one receiver can get in a round.
    /// </summary>
    public static readonly CVarDef<int> ReceiverRoundCap =
        CVarDef.Create("graveshift.merits.receiver_round_cap", 3, CVar.SERVERONLY);

    /// <summary>
    /// Window of the pair limits, in days.
    /// </summary>
    public static readonly CVarDef<int> PairWindowDays =
        CVarDef.Create("graveshift.merits.pair_window_days", 7, CVar.SERVERONLY);

    /// <summary>
    /// Most merits one giver may give one account inside the window.
    /// </summary>
    public static readonly CVarDef<int> PairWindowMerits =
        CVarDef.Create("graveshift.merits.pair_window_merits", 2, CVar.SERVERONLY);

    /// <summary>
    /// Most demerits one giver may give one account inside the window. 0 means no limit.
    /// </summary>
    public static readonly CVarDef<int> PairWindowDemerits =
        CVarDef.Create("graveshift.merits.pair_window_demerits", 1, CVar.SERVERONLY);

    /// <summary>
    /// A merit is refused if the receiver gave the giver one this many hours ago or less. 0 switches it off.
    /// </summary>
    public static readonly CVarDef<int> ReciprocalHours =
        CVarDef.Create("graveshift.merits.reciprocal_hours", 72, CVar.SERVERONLY);

    /// <summary>
    /// Demerits older than this many days stop counting. 0 means they never lapse.
    /// </summary>
    public static readonly CVarDef<int> DemeritLapseDays =
        CVarDef.Create("graveshift.merits.demerit_lapse_days", 30, CVar.SERVERONLY);

    /// <summary>
    /// Lowest value one department's standing can read.
    /// </summary>
    public static readonly CVarDef<int> StandingFloor =
        CVarDef.Create("graveshift.merits.standing_floor", -3, CVar.SERVERONLY);

    /// <summary>
    /// Safety valve: a gated job is open while fewer accounts than this meet its requirement. 0 switches it off.
    /// </summary>
    public static readonly CVarDef<int> GateMinQualified =
        CVarDef.Create("graveshift.merits.gate_min_qualified", 3, CVar.SERVERONLY);

    /// <summary>
    /// Whether filed merits are listed in the round-end summary.
    /// </summary>
    public static readonly CVarDef<bool> RoundEndSummary =
        CVarDef.Create("graveshift.merits.roundend_summary", true, CVar.SERVERONLY);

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
    /// Department audit: minutes the inspector ghost role stays on offer.
    /// </summary>
    public static readonly CVarDef<int> AuditWaitMinutes =
        CVarDef.Create("graveshift.merits.audit_wait_minutes", 10, CVar.SERVERONLY);

    /// <summary>
    /// Department audit: minutes on station before the inspector may commend or reprimand.
    /// </summary>
    public static readonly CVarDef<int> AuditMinMinutes =
        CVarDef.Create("graveshift.merits.audit_min_minutes", 15, CVar.SERVERONLY);
}
