# SPDX-License-Identifier: AGPL-3.0-or-later
guide-entry-service-record = Service Record
merits-program-name = Service Record
merits-ledger-program-name = Crew Ledger
merits-window-title = Service Record
merits-lobby-button = Service Record
merits-lobby-button-tooltip = Your standing points and the command exam.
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
merits-view-exam-passed = Command exam: passed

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
merits-lock-exam = Pass the command exam first (Service Record button in the lobby, or console command: merits).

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
cmd-merits-show-exam-passed = Command exam: passed ({ $note }), { $attempts } attempts
cmd-merits-show-exam-not = Command exam: not passed, { $attempts } attempts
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
cmd-merits-stats-row = { $job }: { $count } accounts qualify, needs { $need }{ $exam ->
    [true] { " " }and the exam
   *[false] { "" }
} - { $state }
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

# Command exam
merits-tab-exam = Command exam
merits-exam-intro = { $questions } questions on how this station is commanded. { $pass } right answers pass. Everything asked is in the Standard Operating Procedures of the guidebook, and you may read them while you answer.
merits-exam-status-passed = You have passed the command exam. One pass covers every command job and the station AI.
merits-exam-status-wait = You can try again in { $minutes } min.
merits-exam-status-need = A passed exam is part of qualifying for the Captain, the Head of Personnel, the five department heads and the station AI.
merits-exam-status-optional = The exam is not required at present.
merits-exam-status-points = The exam is offered once you have the standing points for at least one of those jobs.
merits-exam-start = Start
merits-exam-submit = Hand in
merits-exam-passed = Passed: { $score } of { $total }.
merits-exam-failed = Not passed: { $score } of { $total }. You can try again in { $minutes } min.
merits-exam-failed-now = Not passed: { $score } of { $total }. You can try again at once.
merits-exam-fail-loading = Your record is still loading. Try again in a moment.
merits-exam-fail-passed = You have already passed.
merits-exam-fail-wait = You can try again in { $minutes } min.
merits-exam-fail-points = The exam is offered once you have the standing points for a command job or the station AI.
merits-exam-fail-incomplete = Answer every question first.
merits-exam-fail-storage = Your result could not be stored. You may sit the exam again.

cmd-merits_exam-desc = Marks the command exam as passed for a player, or clears their exam record.
cmd-merits_exam-help = Usage: merits_exam <player> <pass|reset>
cmd-merits-exam-bad-action = The action must be pass or reset.
cmd-merits-exam-passed = The exam now counts as passed.
cmd-merits-exam-already = That player has already passed.
cmd-merits-exam-reset = The exam record is cleared.
cmd-merits-exam-reset-none = That player had no exam record.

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
merits-exam-q-record-scope = You are Chief Engineer and saw outstanding work by a doctor. How can it earn them standing points?
merits-exam-q-record-scope-a1 = Tell the Captain, the Head of Personnel or the Chief Medical Officer; you can only change the points of Engineering
merits-exam-q-record-scope-a2 = Award the points yourself; any head may reward anyone
merits-exam-q-record-scope-a3 = Print a commendation form; the paper counts as points
merits-exam-q-record-scope-a4 = It cannot; only the AI changes points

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
merits-lobby-note = Needs { $needs }. Without these points you only get this job in a round where no qualified player takes it.
merits-lobby-note-need = { $need } { $department } points (you have { $have })
merits-lobby-note-exam = The command exam is needed too.
