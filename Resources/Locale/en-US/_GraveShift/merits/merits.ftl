# SPDX-License-Identifier: AGPL-3.0-or-later
guide-entry-service-record = Service Record
merits-program-name = Service Record
merits-window-title = Service Record
merits-lobby-button = Service Record
merits-lobby-button-tooltip = Your service record and the command exam.

merits-tab-record = My record
merits-tab-issue = Crew records
merits-standing-heading = Standing
merits-record-department = Entries this shift count toward: { $department }
merits-record-department-moved = Entries this shift count toward: { $department } (moved from { $home })
merits-standing-row = { $department }: { $standing }
merits-standing-total = Total: { $total }
merits-gates-heading = Jobs that need standing
merits-gate-row = { $job }: { $have } / { $need }
merits-gate-open = open to everyone for now
merits-history-heading = History
merits-history-empty = Nothing on record yet.
merits-history-row = { $date } - { $department } { $amount } - { $reason }
merits-history-giver = Recorded by { $name } ({ $job })
merits-history-giver-admin = Recorded by Central Command
merits-history-note = Note: { $note }
merits-state-pending = pending, filed at the end of the shift
merits-state-filed = filed
merits-state-struck = struck from the record
merits-state-lapsed = lapsed
merits-state-voided = voided by an administrator

merits-issue-limit = Per crew member, each shift: up to { $merits } merits and { $demerits } demerits from you.
merits-issue-given = Given by you this shift: { $merits } of { $meritLimit } merits, { $demerits } of { $demeritLimit } demerits.
merits-issue-full = You have given them all { $limit } { $kind } this shift.
merits-issue-off = Recording { $kind } is switched off on this server.
merits-issue-amount = Amount
merits-word-merits = merits
merits-word-demerits = demerits
merits-issue-merit = Merit
merits-issue-demerit = Demerit
merits-issue-reason = Reason
merits-issue-note = Note (optional)
merits-issue-note-required = Note (at least 10 characters)
merits-issue-confirm = Record it
merits-issue-roster-empty = Nobody you may record an entry for.
merits-issue-roster-row = { $name } ({ $job }, { $department })
merits-issue-roster-row-given = { $name } ({ $job }, { $department })  +{ $merits } / -{ $demerits }
merits-issue-roster-moved = moved from { $home }
merits-issue-pick = Pick a crew member.

merits-reason-ExemplaryWork = Exemplary work
merits-reason-AboveAndBeyond = Above and beyond
merits-reason-Teamwork = Teamwork
merits-reason-LifeSaved = Life saved
merits-reason-Negligence = Negligence
merits-reason-Insubordination = Insubordination
merits-reason-Misconduct = Misconduct
merits-reason-AbandonedPost = Abandoned post
merits-reason-AdminGrant = Central Command adjustment

merits-issue-ok = Recorded. It is filed at the end of the shift. You have given them { $given } of { $limit } { $kind } this shift.
merits-issue-fail-disabled = The service record is closed.
merits-issue-fail-round = Entries can be recorded only during a shift that is at least { $minutes } minutes old.
merits-issue-fail-crew = Too few crew on station to record entries.
merits-issue-fail-giver = You cannot record entries in your current state.
merits-issue-fail-authority = You have no authority to record entries.
merits-issue-fail-scope = That crew member is outside your authority.
merits-issue-fail-target = That crew member cannot receive entries.
merits-issue-fail-new = That crew member joined too recently.
# Only said when the server has switched the wait after a move back on (graveshift.merits.moved_in_wait).
merits-issue-fail-moved = That crew member joined your department too recently.
merits-issue-fail-amount = Pick an amount from 1 to { $limit }.
merits-issue-fail-limit = You have already given them { $given } of { $limit } this shift; { $left } left.
merits-issue-fail-floor = Their standing in { $department } is already as low as the record goes.
merits-issue-fail-reciprocal = They commended you too recently.
merits-issue-fail-reason = Pick a reason.
merits-issue-fail-note = Write a note of at least 10 characters.
merits-issue-fail-storage = The entry could not be stored.

merits-notice-merit = { $job } { $name } recorded { $count ->
    [one] a MERIT
   *[other] { $count } MERITS
} for you in { $department }: { $reason }. It is filed at the end of the shift.
merits-notice-demerit = { $job } { $name } recorded { $count ->
    [one] a DEMERIT
   *[other] { $count } DEMERITS
} for you in { $department }: { $reason }. It is filed at the end of the shift.
merits-notice-note = Note: { $note }

merits-roundend-heading = [color=gold]Commendations this shift[/color]
merits-roundend-line = { $receiver } ({ $department }): { $reason } +{ $amount }, recorded by the { $job }

# Opening a crew member's record
merits-view-heading = Record of { $name }
merits-view-department = Department: { $department }
merits-view-department-moved = Department: { $department } (moved from { $home })
merits-view-loading = Fetching the record...
merits-view-fail = That record is not open to you.
merits-view-unavailable = That record cannot be opened right now.
merits-view-partial = Showing { $departments } only.
merits-view-exam-passed = Command exam: passed

# Assigning a crew member to another department
merits-assign-heading = Assign department
merits-assign-confirm = Assign
merits-assign-back = Back to { $home }
merits-assign-ok = { $name } now counts toward { $department }.
merits-assign-fail = That crew member cannot be assigned.
merits-assign-fail-head = A head of department cannot be reassigned here.
merits-assign-fail-same = They are already in that department.
merits-assign-fail-busy = One moment, then try again.
merits-assign-notice-app = { $job } { $name } assigned you to { $department }. Service record entries from now on count toward { $department }.
merits-assign-notice-console = Your ID card was reassigned. The service record now lists you under { $department }; entries from now on count toward it. If that is wrong, the Head of Personnel or the Captain can assign you back.
merits-assign-notice-head = { $name } was moved from { $old } to { $new }{ $by }.
merits-assign-by = { " " }by { $job } { $name }

# A head whose own ID card was written to another job at the ID card console
# (assigner: "true" for a job that could assign departments, the Head of Personnel and the Captain)
merits-demote-notice = Your ID card was written to another job at the ID card console. Until it is written back to { $job }, you cannot { $assigner ->
    [true] record service record entries, open crew records or assign departments
   *[false] record service record entries or open crew records
}.
merits-demote-restored = Your ID card was written back to { $job }. You can { $assigner ->
    [true] record service record entries, open crew records and assign departments
   *[false] record service record entries and open crew records
} again.

merits-lock-department = Needs a standing of [color=yellow]{ $need }[/color] in { $department } (you have { $have }).
merits-lock-total = Needs a total standing of [color=yellow]{ $need }[/color] (you have { $have }).

cmd-merits-desc = Opens your service record.
cmd-merits-help = Usage: merits
cmd-merits-not-connected = Join a server first.
cmd-merits_show-desc = Shows a player's standing and recent service record entries.
cmd-merits_show-help = Usage: merits_show <player>
cmd-merits_grant-desc = Adds an administrative entry to a player's service record.
cmd-merits_grant-help = Usage: merits_grant <player> <department> <amount> <reason...>
cmd-merits_void-desc = Voids a service record entry, or restores a voided one.
cmd-merits_void-help = Usage: merits_void <entryId>
cmd-merits_stats-desc = Shows how many accounts meet each merit requirement, and the running round in numbers.
cmd-merits_stats-help = Usage: merits_stats
cmd-merits_given-desc = Shows what a player recorded for others, newest first, with a total per receiver.
cmd-merits_given-help = Usage: merits_given <player> [days=30]
cmd-merits_pairs-desc = Lists the giver and receiver pairs with the most merit points in a period. Reads the whole ledger of that period.
cmd-merits_pairs-help = Usage: merits_pairs [days=30] [min=6]
cmd-merits-no-player = No such player.
cmd-merits-no-entry = No such entry.
cmd-merits-bad-department = Not a department that has standing.
cmd-merits-bad-amount = The amount must be a whole number from -50 to 50, not 0.
cmd-merits-done = Done.
cmd-merits-error = The command failed. The server log has the details.
cmd-merits-show-standing = { $department }: { $standing }
cmd-merits-show-sum = { $department }: { $standing } (sum { $sum })
cmd-merits-show-total = Total: { $total }
cmd-merits-show-entry = #{ $id } { $date } { $department } { $amount } { $reason } [{ $state }] by { $giver } ({ $giverId }) { $note }
cmd-merits-show-none = No entries.
cmd-merits-voided = Entry { $id } is now voided.
cmd-merits-restored = Entry { $id } is restored.
cmd-merits-stats-row = { $job }: { $count } qualify, needs { $need } { $department } - { $state }
cmd-merits-stats-total = in total
cmd-merits-stats-waived = held open for everyone
cmd-merits-stats-locked = locked for those who do not qualify
cmd-merits-stats-off = the job lock is switched off
cmd-merits-stats-round = This round: { $entries } entries, +{ $merits } / -{ $demerits } points, { $givers } givers, { $moves } moves
cmd-merits-stats-views = Record views this round: { $views } by { $viewers } authorities
cmd-merits-stats-giver = Giver { $player } ({ $job }): +{ $merits } / -{ $demerits } to { $people } people
cmd-merits-given-entry = #{ $id } { $date } { $department } { $amount } { $reason } [{ $state }] to { $receiver } ({ $receiverId }) { $note }
cmd-merits-given-total = Total for { $receiver } ({ $receiverId }): +{ $merits } / -{ $demerits }
cmd-merits-pairs-row = { $giver } -> { $receiver }: { $sum } merit points
cmd-merits-pairs-none = No pair has that many.

# Command exam
merits-tab-exam = Command exam
merits-exam-intro = { $questions } questions on how this station is commanded. { $pass } right answers pass. Everything asked is in the Standard Operating Procedures of the guidebook, and you may read them while you answer.
merits-exam-status-passed = You have passed the command exam.
merits-exam-status-wait = You can try again in { $minutes } min.
merits-exam-status-need = A passed exam is part of qualifying for the command jobs.
merits-exam-status-optional = The exam is not required at present.
merits-exam-start = Start
merits-exam-submit = Hand in
merits-exam-passed = Passed: { $score } of { $total }.
merits-exam-failed = Not passed: { $score } of { $total }. You can try again in { $minutes } min.
merits-exam-fail-loading = Your record is still loading. Try again in a moment.
merits-exam-fail-passed = You have already passed.
merits-exam-fail-wait = You can try again in { $minutes } min.
merits-exam-fail-incomplete = Answer every question first.
merits-exam-fail-storage = Your result could not be stored. You may sit the exam again.

merits-lock-exam = Pass the command exam first (Service Record button in the lobby, or console command: merits).
merits-gate-exam-passed = exam passed
merits-gate-exam-missing = exam not passed
merits-reason-ExamPassed = Command exam passed
merits-reason-ExamFailed = Command exam not passed
merits-history-row-exam = { $date } - { $reason } ({ $score })

cmd-merits_exam-desc = Marks the command exam as passed for a player, or clears their exam results.
cmd-merits_exam-help = Usage: merits_exam <player> <pass|reset>
merits-exam-failed-now = Not passed: { $score } of { $total }. You can try again at once.
cmd-merits-exam-bad-action = The action must be pass or reset.
cmd-merits-exam-passed = The exam now counts as passed.
cmd-merits-exam-already = That player has already passed.
cmd-merits-exam-reset = Cleared { $count } exam results.

# Command exam questions. The first answer (-a1) of every question is the right one; the game shuffles them.
# Each question restates the guidebook page named above it. If that page changes, change the question with it.
# [StandardProcedures/CommandSuccession.xml]
merits-exam-q-succession = The Captain is lost for good. Who is first in line to become Acting Captain?
merits-exam-q-succession-a1 = The Head of Personnel
merits-exam-q-succession-a2 = The Head of Security
merits-exam-q-succession-a3 = The Nanotrasen Representative
merits-exam-q-succession-a4 = Whoever reaches the bridge first
merits-exam-q-vip-command = May the Nanotrasen Representative or the Blueshield Officer take command of the station?
merits-exam-q-vip-command-a1 = No. They never hold a command position here
merits-exam-q-vip-command-a2 = Yes, whenever there is no Captain
merits-exam-q-vip-command-a3 = Only the Blueshield Officer, and only on red alert
merits-exam-q-vip-command-a4 = Yes, if the heads vote for it
merits-exam-q-succession-skip = You are next in line for Acting Captain but do not want the post. What applies?
merits-exam-q-succession-skip-a1 = You may decline, with a valid reason, and the next in line is asked
merits-exam-q-succession-skip-a2 = You must accept; the list cannot be skipped
merits-exam-q-succession-skip-a3 = You pick anyone you like to take your place
merits-exam-q-succession-skip-a4 = The post stays empty until Central Command sends a Captain
# [StandardProcedures/HiringTransfers.xml, Jobs/Command/CaptainSOP.xml]
merits-exam-q-acting-title = With no Chief Engineer aboard, an engineer is promoted to lead Engineering. What is their title?
merits-exam-q-acting-title-a1 = Acting Chief Engineer
merits-exam-q-acting-title-a2 = Chief Engineer
merits-exam-q-acting-title-a3 = Senior Engineer
merits-exam-q-acting-title-a4 = Their old title; only the access changes
merits-exam-q-acting-who = Who should be appointed Acting Head of a department that has no head?
merits-exam-q-acting-who-a1 = A member of that department
merits-exam-q-acting-who-a2 = A Security Officer, to keep order
merits-exam-q-acting-who-a3 = The Nanotrasen Representative
merits-exam-q-acting-who-a4 = The first crew member who asks
merits-exam-q-acting-approval = Who approves a promotion to Acting Head of a department?
merits-exam-q-acting-approval-a1 = The Captain or Acting Captain
merits-exam-q-acting-approval-a2 = The Head of Personnel alone, since they print the ID
merits-exam-q-acting-approval-a3 = A vote of the department
merits-exam-q-acting-approval-a4 = Nobody; the most senior member simply takes over
merits-exam-q-vip-promote = Can the Captain promote a crew member to Nanotrasen Representative or Blueshield Officer?
merits-exam-q-vip-promote-a1 = Not without authorisation from Central Command
merits-exam-q-vip-promote-a2 = Yes, the Captain may fill any post on the station
merits-exam-q-vip-promote-a3 = Yes, if the Head of Personnel agrees
merits-exam-q-vip-promote-a4 = Only when the post has been empty for the whole shift
merits-exam-q-new-command = Someone is newly hired into Security or Command. What should happen before they start?
merits-exam-q-new-command-a1 = They are mindshielded and checked for implants and contraband
merits-exam-q-new-command-a2 = They are issued a weapon from the armoury
merits-exam-q-new-command-a3 = They are announced over the station's communications console
merits-exam-q-new-command-a4 = Nothing; the new ID is all they need
# [Jobs/Command/CaptainSOP.xml]
merits-exam-q-captain-security = A Captain spends the shift patrolling and making arrests like an officer. Is that correct conduct?
merits-exam-q-captain-security-a1 = No. The Captain manages the station; acting as Security without good reason can cost them the post
merits-exam-q-captain-security-a2 = Yes. The Captain is the highest-ranking security officer
merits-exam-q-captain-security-a3 = Yes, as long as the Head of Security is told
merits-exam-q-captain-security-a4 = Only on green alert
merits-exam-q-disk = Where does the nuclear authentication disk belong?
merits-exam-q-disk-a1 = On the Captain's person, at all times
merits-exam-q-disk-a2 = Locked in the vault
merits-exam-q-disk-a3 = With the Head of Security
merits-exam-q-disk-a4 = In the Captain's locker
merits-exam-q-captain-leave = When may the Captain leave the station?
merits-exam-q-captain-leave-a1 = Only with specific permission from Central Command
merits-exam-q-captain-leave-a2 = Whenever the Head of Personnel is left in charge
merits-exam-q-captain-leave-a3 = For salvage trips, if they carry a radio
merits-exam-q-captain-leave-a4 = Never, under any circumstances
merits-exam-q-local-first = Two heads are in a dispute that is disrupting the shift. What does the Captain do first?
merits-exam-q-local-first-a1 = Try to settle it on the station before involving Central Command
merits-exam-q-local-first-a2 = Fax Central Command at once and wait
merits-exam-q-local-first-a3 = Dismiss both heads
merits-exam-q-local-first-a4 = Call the evacuation shuttle
# [Jobs/Command/HeadOfPersonnelSOP.xml]
merits-exam-q-hop-access = A scientist asks the Head of Personnel for access to Engineering. What is needed?
merits-exam-q-hop-access-a1 = The Chief Engineer's authorisation
merits-exam-q-hop-access-a2 = Nothing; access is the Head of Personnel's to give
merits-exam-q-hop-access-a3 = The Research Director's authorisation
merits-exam-q-hop-access-a4 = A fee paid into the station account
merits-exam-q-hop-security = No Head of Security is aboard. Who may authorise a transfer into Security?
merits-exam-q-hop-security-a1 = The Captain or the Warden
merits-exam-q-hop-security-a2 = The Head of Personnel, on their own judgement
merits-exam-q-hop-security-a3 = Any Security Officer
merits-exam-q-hop-security-a4 = Nobody until a Head of Security arrives
merits-exam-q-hop-captain-access = Who may the Head of Personnel give Captain-level access?
merits-exam-q-hop-captain-access-a1 = Only the Acting Captain
merits-exam-q-hop-captain-access-a2 = Any head of staff who asks
merits-exam-q-hop-captain-access-a3 = Themselves, for emergencies
merits-exam-q-hop-captain-access-a4 = The Blueshield Officer
# [StandardProcedures/FiringDemotion.xml]
merits-exam-q-dismiss-id = A crew member is fully dismissed. What happens to their ID?
merits-exam-q-dismiss-id-a1 = It is marked Terminated and cut down to maintenance access
merits-exam-q-dismiss-id-a2 = It is destroyed and they get none
merits-exam-q-dismiss-id-a3 = Nothing; they are simply told to stop working
merits-exam-q-dismiss-id-a4 = It keeps its access but loses the job title
merits-exam-q-dismiss-who = Who authorises a dismissal or demotion in ordinary circumstances?
merits-exam-q-dismiss-who-a1 = The relevant head of staff or the Captain
merits-exam-q-dismiss-who-a2 = Any two members of the department
merits-exam-q-dismiss-who-a3 = Security, after an arrest
merits-exam-q-dismiss-who-a4 = The Head of Personnel alone
# [Jobs/Command/CommandSOP.xml]
merits-exam-q-heads-arrest = A head who is not the Head of Security is attacked and overpowers the attacker. What may they do?
merits-exam-q-heads-arrest-a1 = Detain the attacker and hand them to Security; sentencing is not theirs
merits-exam-q-heads-arrest-a2 = Set a brig time themselves
merits-exam-q-heads-arrest-a3 = Nothing; only Security may restrain anyone
merits-exam-q-heads-arrest-a4 = Search the whole department for accomplices
# [Jobs/Command/ChiefEngineerSOP.xml, ChiefMedicalOfficerSOP.xml, QuartermasterSOP.xml, ResearchDirectorSOP.xml, HeadOfSecuritySOP.xml]
merits-exam-q-ce-first = The shift has just started and you are Chief Engineer. What comes before anything else?
merits-exam-q-ce-first-a1 = Getting the station's engine set up and supplying power
merits-exam-q-ce-first-a2 = Handing out building permits
merits-exam-q-ce-first-a3 = Setting up atmospherics yourself
merits-exam-q-ce-first-a4 = Taking the fire axe out of its case
merits-exam-q-cmo-mixtures = A chemist wants to make an explosive mixture. When may the Chief Medical Officer allow it?
merits-exam-q-cmo-mixtures-a1 = With the Captain's consent, or in a clear and urgent danger to the station
merits-exam-q-cmo-mixtures-a2 = Whenever the chemist promises to be careful
merits-exam-q-cmo-mixtures-a3 = Never, whatever the situation
merits-exam-q-cmo-mixtures-a4 = If Science asks for it in writing
merits-exam-q-qm-weapons = On a quiet shift someone asks Cargo to order Security weapons. Whose permission does the Quartermaster need?
merits-exam-q-qm-weapons-a1 = The Head of Security's or the Captain's
merits-exam-q-qm-weapons-a2 = None; the Quartermaster decides all orders
merits-exam-q-qm-weapons-a3 = The Head of Personnel's
merits-exam-q-qm-weapons-a4 = The person paying for it
merits-exam-q-rd-laws = The Research Director wants to change the station AI's laws. What approval is needed?
merits-exam-q-rd-laws-a1 = The Captain's and another head's; the Captain's alone if there is no other head
merits-exam-q-rd-laws-a2 = None; the AI belongs to Science
merits-exam-q-rd-laws-a3 = The AI's own agreement
merits-exam-q-rd-laws-a4 = A majority of the Science department
merits-exam-q-hos-overrule = May the Head of Security overrule the Captain?
merits-exam-q-hos-overrule-a1 = Only when the Captain's decision plainly breaks procedure or Space Law, and Central Command is then told
merits-exam-q-hos-overrule-a2 = Always, in matters of security
merits-exam-q-hos-overrule-a3 = Never, whatever the order
merits-exam-q-hos-overrule-a4 = Only on red alert
# [StandardProcedures/EarlyEvacuationSOP.xml]
merits-exam-q-early-launch = When may the evacuation shuttle be launched early?
merits-exam-q-early-launch-a1 = Only when there is an immediate threat to the shuttle itself
merits-exam-q-early-launch-a2 = As soon as all heads are aboard
merits-exam-q-early-launch-a3 = When most of the crew ask for it
merits-exam-q-early-launch-a4 = Whenever the Captain is tired of waiting
# [Resources/ServerInfo/_GraveShift/Guidebook/Command/ServiceRecord.xml, this design]
merits-exam-q-record-scope = You are Chief Engineer and saw outstanding work by a doctor. How can it reach their service record?
merits-exam-q-record-scope-a1 = Tell the Captain, the Head of Personnel or the Chief Medical Officer; you can only record entries for Engineering
merits-exam-q-record-scope-a2 = Record a merit yourself; any head may commend anyone
merits-exam-q-record-scope-a3 = Print a commendation form; the paper counts as a merit
merits-exam-q-record-scope-a4 = It cannot; only the AI records merits

# Department audit
ghost-role-information-merit-inspector-name = Department inspector
ghost-role-information-merit-inspector-description = Central Command has sent you to audit one department of the station. Watch it work, then commend it, reprimand it, or report no finding. A commendation or reprimand goes on the record of the department's head.
ghost-role-information-merit-inspector-rules = You are not an antagonist. You are an impartial official: do not take sides, do not do the crew's work for them, and judge only what you see during your visit.
merits-inspector-job-title = Department Inspector

merits-tab-audit = Audit
merits-audit-department = Department under audit: { $department }
merits-audit-wait = You may commend or reprimand in { $minutes } min.
merits-audit-commend = Commend the department
merits-audit-reprimand = Reprimand the department
merits-audit-none = No finding
merits-audit-done = Your verdict is on record.
merits-audit-ok = { $count ->
    [0] The verdict is announced, but the entry for the department's head could not be stored.
    [one] Recorded for the department's head.
   *[other] Recorded for the department's { $count } heads.
}
merits-audit-ok-no-head = The verdict is announced. The department has no head on record this shift, so no entry was recorded.
merits-audit-ok-none = Recorded: no finding.
merits-audit-fail-not-inspector = You are not conducting an audit.
merits-audit-fail-done = You have already given your verdict.
merits-audit-fail-early = Too early. You may commend or reprimand in { $minutes } min.

merits-audit-brief = You are auditing { $department }. Watch how the department works. After { $minutes } minutes, open your Service Record and give your verdict on the Audit tab. A commendation or reprimand goes on the service record of the department's head, and of nobody else. You cannot change it afterwards.
merits-audit-brief-none = No department can be audited this shift. You are free to look around the station.
merits-audit-announce-arrival = Central Command has sent Inspector { $name } to audit { $department }. Their findings will go on the service record of the department's head.
merits-audit-announce-commended = Central Command audit of { $department }: commended. A merit goes on the service record of the department's head.
merits-audit-announce-commended-no-head = Central Command audit of { $department }: commended. The department has no head on record this shift, so nothing is recorded.
merits-audit-announce-reprimanded = Central Command audit of { $department }: reprimanded. A demerit goes on the service record of the department's head.
merits-audit-announce-reprimanded-no-head = Central Command audit of { $department }: reprimanded. The department has no head on record this shift, so nothing is recorded.
merits-audit-announce-none = Central Command audit of { $department }: no finding.
merits-audit-roundend = Audit of { $department }: { $verdict } ({ $count ->
    [0] nothing recorded
    [one] recorded for the department's head
   *[other] recorded for { $count } heads of the department
})
merits-audit-roundend-no-head = Audit of { $department }: { $verdict } (no head on record, nothing recorded)
merits-audit-verdict-commended = commended
merits-audit-verdict-reprimanded = reprimanded
merits-audit-verdict-none = no finding

merits-reason-AuditCommended = Audit commendation
merits-reason-AuditReprimanded = Audit reprimand
merits-history-giver-audit = Recorded by Inspector { $name }, Central Command
merits-notice-audit-commended = Inspector { $name } commended { $department }. As its head, a MERIT is recorded for you; it is filed at the end of the shift.
merits-notice-audit-reprimanded = Inspector { $name } reprimanded { $department }. As its head, a DEMERIT is recorded for you; it is filed at the end of the shift.

cmd-merits_audit-desc = Starts a department audit: an inspector ghost role whose verdict moves the standing of one department's head by 1.
cmd-merits_audit-help = Usage: merits_audit [department]
cmd-merits-audit-running = An audit is already running.
cmd-merits-audit-no-round = No round is running.
cmd-merits-audit-failed = The audit could not start: the inspector has nowhere to arrive.
cmd-merits-audit-hint = [department]
