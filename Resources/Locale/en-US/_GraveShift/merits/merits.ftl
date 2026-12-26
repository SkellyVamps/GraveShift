# SPDX-License-Identifier: AGPL-3.0-or-later
guide-entry-service-record = Service Record
merits-program-name = Service Record
merits-ledger-program-name = Crew Ledger
merits-window-title = Service Record
merits-lobby-button = Service Record
merits-lobby-button-tooltip = Your standing points and your exams.
merits-lobby-chip-tooltip = { $department }: { $points } of { $max } standing points
merits-lobby-chip-max = MAX

# The short department tags of the history and of the lobby row
merits-tag-Command = CMD
merits-tag-Security = SEC
merits-tag-Engineering = ENG
merits-tag-Medical = MED
merits-tag-Science = SCI
merits-tag-Silicon = SYN
merits-tag-Cargo = CRG
merits-tag-Service = SRV

# The header block of a record
merits-header-points = { $department }: { $points }
merits-header-change = change
merits-header-job-moved = { $job } (joined as { $home })
merits-header-rounds = Rounds worked: { $rounds }
merits-header-no-job = Not on shift
merits-header-hint-next = Next post: { $job }
merits-header-hint-progress = { $have } / { $need }

merits-tab-record = My record
merits-tab-issue = Crew records
merits-record-job-none = { $job }. This job belongs to no department that has standing points, so it earns none.
merits-hint-max = The department maximum is reached.
merits-hint-nothing = No further post needs more points.
merits-hint-none = No job needs points of this department.
merits-history-heading = History
merits-history-empty = Nothing on record yet.
merits-history-round = Round { $round }
merits-history-round-now = this round
merits-history-giver-admin = Central Command
merits-history-asked = Asked for { $asked }; a counter stops at 0 and at its maximum.
merits-history-report = Report accepted, { $name }
merits-history-giver-audit = { $name }, Central Command
merits-history-overturn = Overturned by { $name } ({ $job })
merits-history-jobchange = { $from } to { $to }, by { $name } ({ $job })
merits-history-jobchange-console = { $from } to { $to }, at the ID card console
merits-state-overturned = overturned
merits-state-undone = undone at round end
merits-state-voided = voided by an administrator

merits-issue-limit = This round you may still give { $plus } and take { $minus } points in all (X = { $x }). Per person: up to +{ $employeePlus } and -{ $employeeMinus }.
merits-issue-overturns = Decisions you may still overturn this round: { $left }
merits-issue-left = For this person you may still give { $plus } and take { $minus }.
merits-issue-reason = Reason
merits-issue-confirm = Apply
merits-issue-roster-empty = Nobody whose points you may change.
merits-issue-roster-moved = joined as { $home }

merits-issue-ok = Done: { $name } { $applied } in { $department }, now { $points }.
merits-issue-ok-cut = Done: { $name } { $applied } in { $department } (you asked { $asked }; the counter stops at its limits), now { $points }.
merits-issue-fail-disabled = The service record is closed.
merits-issue-fail-round = Points can be changed only during a shift{ $minutes ->
    [0] .
   *[other] { " " }that is at least { $minutes } minutes old.
}
merits-issue-fail-crew = Too few crew on station to change points.
merits-issue-fail-giver = You cannot do that in your current state.
merits-request-fail-busy = Too many requests at once. Wait a moment.
merits-issue-fail-authority = You hold no rank that may change points.
merits-issue-fail-scope = That crew member is outside your authority.
merits-issue-fail-target = That crew member cannot receive points.
merits-issue-fail-department = That crew member has no points in that department for you to change.
# Only said when the server has switched the old safeguards back on (graveshift.merits.min_round_minutes).
merits-issue-fail-new = That crew member joined too recently.
# Only said when the server has switched the wait after a move back on (graveshift.merits.moved_in_wait).
merits-issue-fail-moved = That crew member joined your department too recently.
merits-issue-fail-amount = Pick an amount that is not 0.
merits-issue-fail-reason = Write a reason of at least { $min } characters.
merits-issue-fail-employee = That is more than you may still { $sign ->
    [plus] give
   *[minus] take from
} this person this round ({ $left } left).
merits-issue-fail-pool = That is more than you may still { $sign ->
    [plus] give
   *[minus] take
} this round ({ $left } left).
merits-issue-fail-pair = That is more than you may { $sign ->
    [plus] give
   *[minus] take from
} this player within { $hours } hours ({ $left } left).
merits-issue-fail-at-max = Their { $department } points are at the maximum of { $max } already.
merits-issue-fail-at-zero = Their { $department } points are at 0 already.
merits-issue-fail-storage = The change could not be stored.

merits-notice-award = { $job } { $name } gave you { $count } { $count ->
    [one] point
   *[other] points
} in { $department } (now { $points }): { $reason }
merits-notice-deduction = { $job } { $name } took { $count } { $count ->
    [one] point
   *[other] points
} from you in { $department } (now { $points }): { $reason }

# Overturning a decision
merits-overturn-link = Overturn ({ $left } left)
merits-overturn-heading = Overturn this decision
merits-overturn-decision = { $amount } in { $department } by { $name } ({ $job })
merits-overturn-investigated = I confirm that the matter was investigated.
merits-overturn-cancel = Cancel
merits-overturn-confirm = Overturn
merits-overturn-ok = The decision is overturned. You may overturn { $left } more this round.
merits-overturn-fail-rank = You hold no rank that may overturn decisions.
merits-overturn-fail-row = That decision cannot be overturned by you.
merits-overturn-fail-investigate = A decision of the Captain or the station AI can be overturned only after an investigation. Confirm that there was one.
merits-overturn-fail-quota = You have overturned as many decisions as your rank may this round ({ $limit }).
merits-overturn-notice-receiver = { $name } overturned a decision about you ({ $amount } in { $department }); you now have { $points } there. Reason: { $reason }
merits-overturn-notice-author = { $name } overturned your decision about { $receiver } ({ $amount } in { $department }). It still counts against your limits. Reason: { $reason }

merits-roundend-heading = [color=gold]Points awarded this shift[/color]
merits-roundend-line = { $receiver } ({ $department }) +{ $amount }, by the { $job }: { $reason }
merits-roundend-line-undone = { $receiver } ({ $department }) +{ $amount }, by the { $job }: { $reason } [color=gray](undone)[/color]

# Opening a crew member's record
merits-view-loading = Fetching the record...
merits-view-fail = That record is not open to you.
merits-view-unavailable = That record cannot be opened right now.
merits-view-partial = Showing { $departments } only.
merits-view-exam-passed = { $exam }: passed

# The crew ledger: the officers' program on the PDA that was issued to them
merits-ledger-not-yours = This crew ledger answers only to the officer it was issued to.
merits-ledger-hint = Crew records are kept in the Crew Ledger on the PDA that was issued to you.
merits-ledger-fail-pda = The crew ledger answers only on the PDA that was issued to you, while you have it open.
merits-ledger-back = Back
merits-ledger-nobody = Nobody.
merits-ledger-points-unknown = ?
merits-ledger-row-job = ({ $job })
merits-ledger-row-own = { $name } (you)
merits-ledger-row-link = profile
merits-ledger-row-own-link = my record

# Moving a crew member to another job
merits-move-heading = Change job
merits-move-who = { $name }, { $job }
merits-move-department = Department
merits-move-job = Job
merits-move-job-short = { $job } (lacks the points)
merits-move-job-back = { $job } (the job they joined as)
merits-move-reason = Reason
merits-move-confirm = Change job
merits-move-left = Job changes you may still make this round: { $left }
merits-move-costs = Moving this person out of their post ends their authority until they are moved back, and uses one of your overturns.
merits-move-ok = { $name } is now listed as { $job }. Job changes left this round: { $left }.
merits-move-ok-overturn = { $name } is now listed as { $job }. That used one overturn ({ $overturns } left). Job changes left this round: { $left }.
merits-move-fail = That crew member cannot be moved.
merits-move-fail-synthetic = The station AI and cyborgs cannot be moved to another job.
merits-move-fail-job = That job cannot be given here.
merits-move-fail-same = They hold that job already.
merits-move-fail-busy = One moment, then try again.
merits-move-fail-limit = Your post has made its { $limit } job changes of this round.
merits-move-fail-overturn = Moving someone out of a post with a rank uses an overturn, and your { $limit } of this round are used up.
merits-move-fail-head = Only the Captain, the station AI or the Head of Personnel can move someone out of a post with a rank.
merits-move-notice-app = { $by } { $name } moved you to { $job } ({ $department }) in the service record. From now on your standing points are earned there. Your ID card is unchanged. Reason: { $reason }
merits-move-notice-console = Your ID card was written to another job. The service record now lists you as { $job } ({ $department }); from now on your standing points are earned there. If that is wrong, the Head of Personnel or the Captain can move you back.
merits-move-notice-head = { $name } was moved from { $old } to { $new }{ $by }.
merits-move-by = { " " }by { $job } { $name }
merits-move-reason-console = Changed at the ID card console.
merits-move-author-console = ID card console

# A rank holder who was moved to another job, with the crew ledger or at the ID card console
merits-demote-notice = You were moved out of your post in the service record. Until you are moved back to { $job }, you cannot change standing points, open crew records or change jobs.
merits-demote-restored = You were moved back to { $job }. You can change standing points, open crew records and change jobs again.

merits-lock-points = Needs [color=yellow]{ $department } { $have } / { $need }[/color] standing points.
merits-lock-exam = Pass the { $exam } first. Lobby or PDA: Service Record, Exams.

cmd-merits-desc = Opens your service record.
cmd-merits-help = Usage: merits
cmd-merits-not-connected = Join a server first.
cmd-merits_show-desc = Shows a player's standing points and recent history, with entry ids.
cmd-merits_show-help = Usage: merits_show <player>
cmd-merits_grant-desc = Administrative correction: adds a signed amount to one of a player's counters.
cmd-merits_grant-help = Usage: merits_grant <player> <department> <amount> <reason...>
cmd-merits_set-desc = Administrative correction: sets one of a player's counters to an exact value.
cmd-merits_set-help = Usage: merits_set <player> <department> <value> <reason...>
cmd-merits_void-desc = Voids a history entry and replays the counter, or restores a voided one.
cmd-merits_void-help = Usage: merits_void <entryId>
cmd-merits_void_given-desc = Voids every award and deduction a player gave in one round.
cmd-merits_void_given-help = Usage: merits_void_given <player> <roundId>
cmd-merits_recount-desc = Replays a player's counters from their history, stores the result and reports what differed.
cmd-merits_recount-help = Usage: merits_recount <player>
cmd-merits_limits-desc = Shows the rank a player holds in the running round and what is left of its allowances.
cmd-merits_limits-help = Usage: merits_limits <player>
cmd-merits_rebind-desc = Makes the PDA a player carries (in the ID slot, else in a hand) the one issued to their character, so its crew ledger answers to them.
cmd-merits_rebind-help = Usage: merits_rebind <player>
cmd-merits-rebind-none = That player has no character in the round, or carries no PDA.
cmd-merits-rebind-done = { $pda } is now the PDA issued to { $player }.
cmd-merits_stats-desc = Shows how many accounts have the points for each job that needs them, how the running round decided, and the round in numbers.
cmd-merits_stats-help = Usage: merits_stats
cmd-merits_given-desc = Shows what a player gave and took from others, newest first, with a total per receiver.
cmd-merits_given-help = Usage: merits_given <player> [days=30]
cmd-merits_pairs-desc = Lists the author and receiver pairs with the most points given in a period. Reads the whole history of that period.
cmd-merits_pairs-help = Usage: merits_pairs [days=30] [min=15]
cmd-merits-no-player = No such player.
cmd-merits-no-entry = No such entry, or it was overturned or undone and can be neither voided nor restored.
cmd-merits-bad-department = Not a department that has standing points.
cmd-merits-bad-amount = The amount must be a whole number from -{ $max } to { $max }, not 0.
cmd-merits-bad-value = The value must be a whole number from 0 to { $max }.
cmd-merits-done = Done.
cmd-merits-changed = { $department }: { $applied }, now { $points }.
cmd-merits-error = The command failed. The server log has the details.
cmd-merits-show-standing = { $department }: { $standing }
cmd-merits-show-exam-passed = { $exam }: passed ({ $note }), { $attempts } attempts
cmd-merits-show-exam-not = { $exam }: not passed, { $attempts } attempts
cmd-merits-show-entry = #{ $id } { $date } { $department } { $amount } (applied { $applied }) { $kind } [{ $state }] by { $giver } ({ $giverId }): { $reason }
cmd-merits-show-none = No entries.
cmd-merits-voided = Entry { $id } is now voided.
cmd-merits-restored = Entry { $id } is restored.
cmd-merits-void-given-done = Voided { $count } entries of round { $round }.
cmd-merits-recount-same = The counters match the history.
cmd-merits-recount-row = { $department }: was { $stored }, now { $replayed }
cmd-merits-limits-none = That player holds no rank in the running round.
cmd-merits-limits-rank = Rank { $rank }, seat { $seat }, department { $department }, X = { $x }
cmd-merits-limits-pool = Pool: +{ $plusUsed } of { $plus } given, -{ $minusUsed } of { $minus } taken
cmd-merits-limits-person = Per person: +{ $plus } / -{ $minus } a round; per player within the pair window: +{ $pairPlus } / -{ $pairMinus }
cmd-merits-limits-overturns = Overturns left: { $left } of { $limit }
cmd-merits-limits-moves = Job changes left: { $left } of { $limit }
cmd-merits-limits-row = { $player }: +{ $plus } / -{ $minus } this round; +{ $pairPlus } / -{ $pairMinus } in the pair window
cmd-merits-stats-row = { $job }: { $count } accounts qualify, needs { $need }{ $exam } - { $state }
cmd-merits-stats-need-exam = { " " }and the { $exam }
cmd-merits-stats-exam = { $exam }: passed by { $count } accounts
cmd-merits-stats-open = open to everyone this round
cmd-merits-stats-locked = on points this round
cmd-merits-stats-undecided = no round has decided yet
cmd-merits-stats-off = the job lock is switched off
cmd-merits-stats-round = This round: { $entries } entries, +{ $given } / -{ $taken } points, { $givers } authors, { $overturns } overturns, { $moves } moves
cmd-merits-stats-views = Record views this round: { $views } by { $viewers } rank holders
cmd-merits-stats-giver = { $player } ({ $job }): +{ $given } / -{ $taken } to { $people } people
cmd-merits-given-entry = #{ $id } { $date } { $department } { $amount } (applied { $applied }) { $kind } [{ $state }] to { $receiver } ({ $receiverId }): { $reason }
cmd-merits-given-total = Total for { $receiver } ({ $receiverId }): +{ $given } / -{ $taken }
cmd-merits-pairs-row = { $giver } -> { $receiver }: { $sum } points
cmd-merits-pairs-none = No pair has that many.

# Exams. The questions and answers are not here: each exam is one file in
# Resources/Prototypes/_GraveShift/Merits/Exams.
# Heading of the closed list of exams
merits-exam-heading = Exams: { $passed } of { $total } passed{ $ready ->
    [0] { "" }
   *[other] , { $ready } ready to take
}
merits-exam-guidebook = You may read the guidebook while you answer. A pass is kept for good.
merits-exam-intro = { $questions } questions. { $pass } right answers pass.
merits-exam-status-passed = Passed.
merits-exam-status-ready = Not passed yet.
merits-exam-status-wait = Not passed. You can try again in { $minutes } min.
merits-exam-status-wait-points = Not passed. Wait { $minutes } min and earn more points.
merits-exam-status-need = Needed for: { $jobs }.
merits-exam-status-optional = The exam is not required at present.
merits-exam-status-points = Not open to you yet: you need more standing points.
# The points still missing for the closest job that needs the exam
merits-exam-missing = Closest job, { $job }. Still missing: { $needs }.
merits-exam-missing-need = { $department } { $have } / { $need }
merits-exam-start = Start
merits-exam-submit = Hand in
merits-exam-passed = { $exam } passed: { $score } of { $total }.
merits-exam-failed = { $exam } not passed: { $score } of { $total }. You can try again in { $minutes } min.
merits-exam-failed-now = { $exam } not passed: { $score } of { $total }. You can try again at once.
merits-exam-fail-loading = Your record is still loading. Try again in a moment.
merits-exam-fail-passed = You have already passed.
merits-exam-fail-wait = You can try again in { $minutes } min.
merits-exam-fail-points = The { $exam } is offered once you have the standing points for a job that needs it.
merits-exam-fail-empty = The { $exam } has no questions at present.
merits-exam-fail-incomplete = Answer every question first.
merits-exam-fail-storage = Your result could not be stored. You may sit the exam again.

cmd-merits_exam-desc = Marks an exam as passed for a player, or clears their record of it. Without an exam it is the command exam.
cmd-merits_exam-help = Usage: merits_exam <player> <pass|reset> [exam]
cmd-merits-exam-hint-exam = [exam]
cmd-merits-exam-bad-action = The action must be pass or reset.
cmd-merits-exam-bad-exam = There is no exam "{ $exam }". The exams are: { $exams }.
cmd-merits-exam-passed = The { $exam } now counts as passed.
cmd-merits-exam-already = That player has already passed the { $exam }.
cmd-merits-exam-reset = The { $exam } record is cleared.
cmd-merits-exam-reset-none = That player had no { $exam } record.

# Department audit
ghost-role-information-merit-inspector-name = CentCom Auditor
ghost-role-information-merit-inspector-description = CentCom has sent you to audit the station. Your audit terminal names the department; watch it work, talk to its people and file your report.
ghost-role-information-merit-inspector-rules = You are not an antagonist. You are an impartial official: do not take sides, do not do the crew's work for them, and report only what you saw during your visit. Your reports change people's standing points and are read by administrators.
merits-inspector-job-title = CentCom Auditor

merits-audit-brief = You are here to audit the station. Use the audit terminal in your pocket to order an audit, visit the department it names, then file your report on the same terminal.
merits-audit-announce-arrival = CentCom Auditor { $name } has arrived to inspect the station.
merits-audit-announce-order = { $department } is now under audit by CentCom Auditor { $name }.
merits-audit-announce-verdict = CentCom has ruled on the audit of { $department }: { $verdict }.

merits-audit-terminal-title = Audit terminal
merits-audit-terminal-locked = Authorisation required.
merits-audit-terminal-none = No audit is open.
merits-audit-terminal-open = Under audit: { $department }
merits-audit-terminal-wait = The report can be filed in { $time }.
merits-audit-terminal-left = Audits left this shift: { $left }
merits-audit-terminal-start = Start audit
merits-audit-terminal-send = Send report
merits-audit-terminal-hint = Report, { $min } to { $max } characters
merits-audit-terminal-pending = { $department }: verdict in { $time }

merits-audit-outcome-clean = No violations
merits-audit-outcome-minor = Minor violations
merits-audit-outcome-serious = Serious violations
merits-audit-outcome-obstructed = Department obstructed the inspection
merits-audit-outcome-impossible = Inspection impossible

merits-audit-result-upheld = { $outcome }
merits-audit-result-noted = { $outcome }, noted with no change
merits-audit-result-returned = the report was returned

merits-audit-start-ok = Audit ordered. The order is printing.
merits-audit-start-open = File the report on the open audit first.
merits-audit-start-limit = No more audits may be ordered this shift.
merits-audit-start-none = No department can be audited right now.
merits-audit-report-ok = Report sent. CentCom will return a verdict.
merits-audit-report-none = There is no audit to report on.
merits-audit-report-early = It is too soon to file this report.
merits-audit-report-length = The report must be { $min } to { $max } characters.

merits-audit-order-name = audit order
merits-audit-order-text = [head=2]CentCom audit order { $id }[/head]
    Auditor: { $name }
    Department under audit: [bold]{ $department }[/bold]
    Visit the department, then file your report on the audit terminal.
merits-audit-verdict-name = audit verdict
merits-audit-verdict-text = [head=2]CentCom verdict on audit { $id }[/head]
    Department: [bold]{ $department }[/bold]
    Ruling: { $verdict }
    Points for each member: { $points }

merits-audit-reason = Audit: { $outcome }
merits-audit-report-reason = Audit report accepted
merits-audit-reward-reason = Reward for accepted audit reports
merits-audit-notice = CentCom audit of { $department }: { $amount } standing points ({ $reason }). You now have { $points }.

cmd-merits_audit_review-desc = Accepts or rejects a CentCom audit report that is waiting for its verdict.
cmd-merits_audit_review-help = Usage: merits_audit_review <id> <accept|reject>
cmd-merits-audit-review-bad = Give a report number and "accept" or "reject".
cmd-merits-audit-review-gone = No report with that number is waiting for a verdict.
cmd-merits-audit-review-hint-id = <id>
cmd-merits-audit-review-hint-answer = <accept|reject>

cmd-merits_audit-desc = Starts a department audit: a CentCom Auditor ghost role. A named department is the one of the first order.
cmd-merits_audit-help = Usage: merits_audit [department]
cmd-merits-audit-running = An audit is already running.
cmd-merits-audit-no-round = No round is running.
cmd-merits-audit-failed = The audit could not start: the representative has nowhere to arrive.
cmd-merits-audit-hint = [department]

# The note under a point-gated job in the character editor
merits-lobby-note = Needs { $needs }. Without these points you can only get this job in a round where too few qualified players ask for it.
merits-lobby-note-need = { $need } { $department } points (you have { $have })
merits-lobby-note-exam = The { $exam } is needed too. Lobby or PDA: Service Record, Exams.
