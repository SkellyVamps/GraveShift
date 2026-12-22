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
    /// Most merit points one giver may record for one person in a round. 0: nobody can record merits.
    /// Read clamped to 0..10.
    /// </summary>
    public static readonly CVarDef<int> PerReceiverMerits =
        CVarDef.Create("graveshift.merits.per_receiver_merits", 3, CVar.SERVERONLY);

    /// <summary>
    /// Most demerit points one giver may record for one person in a round. 0: nobody can record demerits.
    /// Read clamped to 0..10.
    /// </summary>
    public static readonly CVarDef<int> PerReceiverDemerits =
        CVarDef.Create("graveshift.merits.per_receiver_demerits", 3, CVar.SERVERONLY);

    /// <summary>
    /// How many days back a connected giver's own entries are kept in memory, for the pair alert. Limits nothing.
    /// </summary>
    public static readonly CVarDef<int> WatchWindowDays =
        CVarDef.Create("graveshift.merits.watch_window_days", 7, CVar.SERVERONLY);

    /// <summary>
    /// Admin alert: one giver has given one account this many merit points inside the watch window. 0 off.
    /// </summary>
    public static readonly CVarDef<int> WatchPairMerits =
        CVarDef.Create("graveshift.merits.watch_pair_merits", 9, CVar.SERVERONLY);

    /// <summary>
    /// Admin alert: one giver's demerit points this round reach this. 0 off.
    /// </summary>
    public static readonly CVarDef<int> WatchRoundDemerits =
        CVarDef.Create("graveshift.merits.watch_round_demerits", 9, CVar.SERVERONLY);

    /// <summary>
    /// Admin alert: one account's merit points this round, from all givers, reach this. 0 off.
    /// </summary>
    public static readonly CVarDef<int> WatchReceiverMerits =
        CVarDef.Create("graveshift.merits.watch_receiver_merits", 9, CVar.SERVERONLY);

    /// <summary>
    /// Admin alert: one player has moved people between departments this many times this round. 0 off.
    /// </summary>
    public static readonly CVarDef<int> WatchRoundMoves =
        CVarDef.Create("graveshift.merits.watch_round_moves", 6, CVar.SERVERONLY);

    // The three settings below are the switches of questions that were put to the owner. The defaults are the
    // owner's answers of 2026-12-22; the other side of each stays built and tested. See
    // Docs/Designs/owner-decisions.md.

    /// <summary>
    /// Question Q2, answered: display only. False (default): the floor is only how a standing reads, the sum
    /// underneath keeps falling. True: a demerit that would take the receiver's sum in that department (filed
    /// and pending, not lapsed) below the floor is refused. Only checked for a receiver who is connected.
    /// </summary>
    public static readonly CVarDef<bool> HardFloor =
        CVarDef.Create("graveshift.merits.hard_floor", false, CVar.SERVERONLY);

    /// <summary>
    /// Question Q3, answered: the console demotes. True (default): a head whose own spawn card is rewritten
    /// to another job at the ID card console stops being an authority (no recording, no opening of records,
    /// no assigning) until the card is written back to the job they joined as. The console only ever takes
    /// authority away; it never grants it. False: authority follows the job a player joined as, whatever
    /// happens to their ID card.
    /// </summary>
    public static readonly CVarDef<bool> ConsoleDemotes =
        CVarDef.Create("graveshift.merits.console_demotes", true, CVar.SERVERONLY);

    /// <summary>
    /// Question Q6, answered: no wait. False (default): a department head can record an entry for someone
    /// as soon as they are moved into the department. True: not until min_round_minutes after the move.
    /// </summary>
    public static readonly CVarDef<bool> MovedInWait =
        CVarDef.Create("graveshift.merits.moved_in_wait", false, CVar.SERVERONLY);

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
