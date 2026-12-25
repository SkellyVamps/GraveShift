# Standing points: design for the rebuild of the Service Record

Status: design only, 2026-12-22, revised after two reviews (rules and abuse; feasibility). Nothing here is built yet.

Source of the target behaviour: `Docs/Designs/standing-points-behaviour.md` and nothing else. The Imperial Space wiki
and repository were not opened for this design. All code, names, wording and art are our own; gameplay numbers are
the ones written in the behaviour file. Numbers the behaviour file does not give are marked **(proposed)** and are
listed again under "Owner questions". Where a rule waits for an owner answer, the design names the setting that
carries the choice, so that either answer can be built without a redesign.

Names used here: the PDA program stays **Service Record**; the points are **standing points**; the authority
program is **Crew Ledger**; the ghost role is the **CentCom Auditor** (the job ids `Inspector` and
`NanotrasenRepresentative` are already taken by Goob jobs); its device is the **audit terminal**.

---

## 1. Approach: rebuild in place

**Decision: rebuild inside the existing feature folders, keeping the `Merits` folder name, the `Merit*` class prefix,
the `graveshift.merits.` CVar prefix and `LogType.GraveShiftMerits`.**

Reasons:

- Six hooks in official or Goob files already point at this feature by name (`ServerGoobContentIoC`,
  `IdCardConsoleSystem`, `JobRequirementsManager`, `LobbyGui.xaml`, the two event tables, the guidebook entry).
  Rebuilding in place leaves all of them untouched or changes one line; a new folder means editing every one again.
- About half the code survives: fit-giver and body rules, roster tokens, viewing rules, the ID card console follow,
  console demotion, watch alerts, admin commands, the audit rule skeleton, the per-player cache in `MeritManager`,
  the test base class `MeritGameTest`.
- The owner already starts the server with `graveshift.merits.*` CVars; the prefix should not move.
- The feature is not pushed and the live database is empty, so there is no compatibility cost either way.

The price is that "merit" stays in identifiers although players never see the word.

### Kept (possibly with small edits)

| Piece | Note |
|---|---|
| `MeritSystem.cs` skeleton: `IsFitGiver`, `PassesBodyRule`, roster and tokens, spawn hooks, notices, round-end text | `TryGetJobAuthority` changes its source (3.2); `TryIssue`, storing and settle are rewritten |
| `MeritSystem.Viewing.cs` | Widened to Captain and AI as targets; exam parts removed |
| `MeritSystem.Reassignment.cs` | Becomes the job-change code (section 3.6) |
| `MeritSystem.Watch.cs` | Alerts re-pointed at the new limits |
| `MeritManager.cs` | Cache holds counters plus history; every read and write for an account goes through one queue (2.4) |
| `MeritGateSystem.cs` | Multi-department gates; the database count goes, the per-round fallback comes (4.3) |
| `MeritCommands.cs` | Minus `merits_exam`, plus new commands (section 7.2) |
| `Audit/*` | Rule and ghost role kept, verdict path replaced by the terminal |
| `MeritClientSystem.cs`, `MeritRecordUi.cs`, `MeritRecordWindow.cs`, `MeritsCommand.cs` | State and requests change shape |
| `IdCardJobWrittenEvent`, `MeritJobLockQueryEvent` | Unchanged |
| `MeritOpenWindowEvent` | Unchanged (the right-click option of 5.3 was removed, owner 2026-12-23) |
| `MeritDatabaseTest.PostgresSnapshotMatchesModel` | Unchanged; it catches a missing migration |

### Changed heavily or replaced

- `MeritMath.cs`: standing as a floor-clamped sum goes; a new pure `StandingMath` (clamp, replay, limits, gates) is
  written beside it first and replaces it in the core swap (section 8).
- `MeritRulesPrototype.cs` and `rules.yml`: new department list, gate shape, badge per department; limits stay in CVars.
- `MeritEvents.cs`: new state, change, overturn, job-change and ledger messages.
- `MeritRecordControl.xaml(.cs)`: deleted and replaced by new controls (section 5).
- `Model.GraveShift.cs`, `ServerDbBase.GraveShift.cs`, `ServerDbManager.GraveShift.cs` (all under
  `Content.Server.Database` / `Content.Server/Database`): new tables and queries.
- `audit.yml`, `merit_audit.yml`, `cartridge.yml`, `requirement_overrides.yml`, `merits.ftl`, `ServiceRecord.xml`.

### Deleted: the exam, completely

Code files (whole):

- `Content.Goobstation.Server/_GraveShift/Merits/MeritExamSystem.cs`
- `Content.Goobstation.Shared/_GraveShift/Merits/MeritExamPrototype.cs`
- `Content.Goobstation.Shared/_GraveShift/Merits/MeritExamEvents.cs`
- `Resources/Prototypes/_GraveShift/Merits/exam.yml`
- `Content.IntegrationTests/Tests/_GraveShift/Merits/MeritExamTest.cs`

Parts of files:

- `MeritMath.cs`: `ExamId`, `Exam`, `ExamDepartment`, `ExamPassedReason`, `ExamFailedReason`.
- `MeritEvents.cs`: `MeritEntryKind.Exam`, `MeritStateEvent.Exam`, `MeritViewData.ExamPassed`.
- `MeritRulesPrototype.cs`: `MeritJobGate.Exam`; `rules.yml`: every `exam: true` and its comment.
- `MeritCVars.cs`: `ExamRequired`, `ExamRetryMinutes`.
- `MeritSystem.cs`: `_exam` dependency, the two CVar subscriptions, `OnExamRequiredChanged`, `_exam.GetExamData` in
  `SendState`.
- `MeritSystem.Viewing.cs`: `HasPassedExam` call and the exam filter in `ViewableRows`.
- `MeritManager.cs`: `HasPassedExam` (both), `LastExamFail`, `GetExamPassers`.
- `MeritGateSystem.cs`: `NeedsExam`, the exam half of `Qualifies`, the exam part of `Recount`.
- `ServerDbBase.GraveShift.cs` and `ServerDbManager.GraveShift.cs`: `GetMeritExamPassersAsync`.
- `MeritCommands.cs`: `MeritsExamCommand`.
- `MeritClientSystem.cs`: `ExamQuestions`, `ExamResult`, their subscriptions and handlers, `StartExam`, `SubmitExam`,
  `ExamRetryMinutes`, `NeedsExam`, the exam line in `OnJobLockQuery`.
- `MeritRecordControl.xaml(.cs)`: `ExamTab`, `ViewExamLabel`, `PopulateExam` and the rest (the whole file goes anyway).
- `merits.ftl`: the exam block, all question strings, `merits-lock-exam`, `merits-gate-exam-*`,
  `merits-view-exam-passed`, `cmd-merits_exam-*`, `cmd-merits-exam-*`.
- `ServiceRecord.xml`: the exam section; `LobbyGui.xaml`: the comment and tooltip text that mention the exam.
- Tests: `ExamIsConsistent` and the exam parts of `DefaultsMatchOwnerDecisions` and `LocaleIsComplete` in
  `MeritRulesPrototypeTest.cs`; `HidesLapsedVoidedStruckAndExam` in `MeritViewTest.cs` (rewritten without exam);
  `ExamRowsAreIgnored` in `MeritMathTest.cs`; the exam mentions in `MeritGateTest`, `MeritClientTest`,
  `MeritCommandTest`, `MeritIssueTest`, `MeritLobbyTest`.
- State: exam results were rows of `Kind = 3` in `gs_merit_entry`. That table is dropped with no data carried
  over (2.7), so no old kind value can be misread by the new code. Open attempts lived only in memory.
- Docs: exam mentions in `Docs/claude-handoff.md`, `Docs/Designs/owner-decisions.md`, `Docs/pending-decisions.md`,
  `Docs/upstream-sync-review.md`.

With the exam gone, the only experience bar on a command job that is not yet on points is its playtime
requirement; section 4.3 depends on that.

### Other things removed with the old rules

Fixed reason lists (`meritReasons`, `demeritReasons`), note modes, the reciprocal rule, the hard floor, demerit lapse,
the standing floor of -3, the Pending/Filed/Struck settle step, the per-pair limit of 3, the `Civilian` tracked
department (subject to owner question 7), the server-wide `gate_min_qualified` count (4.3), the Audit tab and its
head-only verdict.

---

## 2. Data model and persistence

### 2.1 Departments

Eight counters, in display order: `Command`, `Security`, `Engineering`, `Medical`, `Science`, `Silicon`, `Cargo`,
`Service`. `Silicon` is the fork's department id; players see it as "Synthetics" through our own locale string.

A person **belongs to every tracked department whose role list contains their current job**. The test is this job
list and nothing else. It gives: heads belong to their own department and Command; the Captain to Command only; the
AI and cyborgs to Synthetics; Psychologist to Medical; Head of Personnel to Command and Service. Blueshield, NT
Representative and Career Trainer are listed in both `CentralCommand` and `Command`; being in `CentralCommand` does
not exclude them, so they belong to Command. A job in no tracked department (Radio Host is only in `Specific`)
belongs nowhere and can receive nothing. `Command` being `primary: false` no longer matters because the feature
stops using `TryGetPrimaryDepartment`. Passenger and Visitor: owner question 7.

Service has no department head in the new rank table: Service members are handled only by Captain, AI and Head of
Personnel, under the station limits.

The "header department" shown in the record is the first non-Command department the person belongs to, or Command if
there is none.

### 2.2 Tables

Three new tables, all with a foreign key to `player.user_id` and cascade delete.

**`gs_standing`**: the counter. One row per account and department, created on first change.

| Column | Type | Note |
|---|---|---|
| `gs_standing_id` | int, key | |
| `player_user_id` | guid, FK | |
| `department` | varchar(64) | department prototype id |
| `points` | int | 0 to the maximum; check constraint `points >= 0`; concurrency token |

Unique index on (`player_user_id`, `department`).

**`gs_standing_change`**: the history. Rows are inserted; afterwards only `status`, `applied` and the two
antagonist marks ever change.

| Column | Type | Note |
|---|---|---|
| `gs_standing_change_id` | int, key | also the order in which rows are replayed |
| `receiver_user_id` | guid, FK | |
| `author_user_id` | guid, null | plain column; null for Central Command and system rows |
| `department` | varchar(64) | |
| `amount` | int | what was asked for, signed; 0 for rows that move nothing |
| `set_value` | int, null | admin "set" rows only: the counter becomes this value |
| `applied` | int | what the row moves the counter by, as of the last replay |
| `kind` | int | Award 0, Deduction 1, JobChange 2, Audit 3, Overturn 4, Admin 5, AuditReport 6 |
| `status` | int | Applied 0, Overturned 1, Undone 2 (antagonist), Voided 3 (admin) |
| `antag` | bool | server-only mark: to be undone because of the receiver (2.6) |
| `author_antag` | bool | server-only mark: the author was an antagonist (2.6, owner question 6) |
| `related_id` | int, null | for an Overturn row, the id of the decision it reverses |
| `job_from`, `job_to` | varchar(64), null | job changes only |
| `reason` | varchar(200) | free text |
| `author_name`, `author_job`, `receiver_name`, `receiver_job` | varchar, null | as shown at the time |
| `round_id` | int | |
| `issued_at` | timestamp UTC | |

Indexes: (`receiver_user_id`, `department`, id) for the replay and the history; (`author_user_id`,
`receiver_user_id`, `issued_at`) for the 48-hour rule; (`round_id`, `status`) for the antagonist undo. The crash
recovery query keeps the existing "rounds of this server only" filter (a join on `Round.ServerId`, as
`FileStaleMeritEntriesAsync` does today).

**`gs_job_rounds`**: "rounds worked in the job" for the header. Columns: id, `player_user_id`, `job` varchar(64),
`rounds` int, `last_round_id` int; unique on (`player_user_id`, `job`). One is added when an account spawns in a job,
at most once per round and job (`last_round_id` guards the repeat). Counting at spawn is crash-safe and the number is
display only.

### 2.3 The counter is a cache of an ordered replay

"Awards past 230 are lost; it never goes below 0" makes the result depend on order. So the rule is:

> A counter always equals the result of walking that account's rows for that department in id order, taking only
> rows with status Applied, starting from 0, and limiting to 0..maximum after every row. A row with `set_value`
> sets the counter instead of adding. Each row's `applied` is the amount it moved the counter by in that walk.

- A normal change is the last step of that walk: read the counter, limit, write the counter and the new row.
- **Any reversal or restore** (overturn, antagonist undo, admin void, admin un-void) changes the status of the
  row or rows first and then **replays the walk** for that account and department, rewriting `applied` on later
  rows and storing the result in `gs_standing.points`. Rows per account and department are few, so the replay is
  cheap.
- This makes reversals independent of order and unable to create or destroy points. Two cases that a plain
  "counter minus applied" gets wrong, both required as tests:
  - Counter 0; award +10; deduction -8; reverse the award, then the deduction. Result must be 0 (not 8).
  - Counter 230; deduction -10; award +10; reverse the deduction, then the award. Result must be 230 (not 220).
- Admin command `merits_recount <player>` replays every department of an account and reports any difference from
  the stored counter.

### 2.4 Changes apply at once, one at a time per account

The behaviour file says the counter updates at once, so the **Pending/Filed settle step is removed**.

- One database call, `ApplyStandingChangeAsync`: load or create the tracked `gs_standing` row, limit in C#, add the
  history row, and call `SaveChangesAsync` once (one save is atomic on both providers; no explicit transaction is
  needed). The unique index stays; a `DbUpdateException` from a first-insert race or from the concurrency token on
  `points` is retried once. A reversal is the same shape: status change, replay, one save.
- `MeritManager` owns **one queue per account**. Every operation that reads or writes an account's counters goes
  through it: changes, reversals, the antagonist undo, the load at connect, and writes for an offline receiver.
  After any write the cache of an account that is loaded is refreshed from the value the database call returned,
  so a receiver who reconnects while a change is in flight cannot keep an old number.
- Changes, overturns and job moves are refused unless the round is running (`GameRunLevel.InRound`), as `TryIssue`
  does today. Nothing can land after the round-end undo.
- The manager then pushes state to the receiver, the author and anyone with that profile open. The job gate reads
  the same counter, so a change counts for the next job selection in the same round.

Allowances are reserved in memory before the database call and released if it fails (the existing reservation
pattern); the author is told when storing failed.

A change that would move nothing (an award at the maximum, a deduction at 0) is refused with a message and uses no
allowance. A change that is partly cut by the 0 or 230 limit is accepted. The asked amount must fit inside every
allowance (per employee, pool, 48 hours); the limits of the counter are the only thing that can cut it. The per
employee and pool allowances of the round count **what was applied**; the 48-hour limit counts **what was asked**
(2.5; owner, 2026-12-23). Worked case: counter 227, ask +10, all allowances have room for 10: accepted, applied 3,
3 used from the employee and pool allowances, 10 from the 48-hour limit.

### 2.5 Limits, and where each number comes from

- **Per employee per round** and **per department or station per round**: memory only, keyed by the **seat** (rank
  job, and department for a head), not by the account, so a second account in the same seat can never get a second
  pool. Plus and minus are summed separately (they do not cancel). Cleared at round restart. A server restart ends
  the round, so nothing has to be rebuilt.
- **X**: set to the floor (`x_floor`) at `RoundStartingEvent` and overwritten when the round-start jobs have been
  handed out (`RulePlayerJobsAssignedEvent`, which is not raised when nobody readied). Station X = players who
  spawned with a station job at round start, the author included. Department X = those of them whose job is in the
  department, not counting the head. Whether X may rise with late joiners is owner question 4; setting
  `x_mode` (`round_start` or `peak`).
- **48 hours to the same player**: per author account and receiver account, plus and minus separately, kinds Award
  and Deduction only, summed from `amount`, what was asked (owner, 2026-12-23; was `applied`). Rows with status Applied or Overturned count; Undone and Voided do not.
  The manager loads the author's given rows since the larger of `pair_hours` and the watch window (today it loads
  since `watch_window_days` alone, which would shorten the rule if that setting were below 2 days), and adds what
  is given during the round, so the rule survives a restart.
- **Overturned decisions still count** against the author's allowances for the round and the 48 hours, awards and
  deductions alike. Otherwise an author could repeat a decision the moment it is overturned. The cost (a Captain
  can use an overturn to block a head from rewarding one person for two days) is bounded by the overturn quota.
- **Overturn quotas**: memory only, per seat per round.
- Audit, admin and job-change rows never use anyone's allowance.
- A rank holder whose own counter is deducted below their job's threshold keeps their rank for the rest of the
  round (the job gate only acts at the next selection, 4.2).

Tests to state explicitly: a head alone in the department has X = 0, raised to the floor 1, pool +7 / -2 (less
than the +10 per-employee limit, which is correct); a station rank alone has X = 1, pool +4 / -1.

### 2.6 Antagonist undo at round end

A change counts from the moment it is made. At round end, changes an antagonist received are reversed (status
Undone, then the replay of 2.3). Kinds covered: Award, Deduction, Audit. Admin, JobChange, Overturn and AuditReport
rows are left alone.

Which changes are undone is owner question 5; setting `antag_undo`:

- `whole_round` (as the behaviour file reads): every change the **account** received in the round, if any mind of
  that account held a counted antagonist role at any time in the round, conversions included.
- `while_antag` (recommended): only changes received by a mind that held a counted antagonist role **at that
  moment**. A traitor loses everything of the round, as before. A crew member converted or turned later keeps what
  they earned or lost as crew, and a deserved deduction cannot be wiped by dying and taking an antagonist ghost role.
- `off`.

Counted antagonist roles are all antagonist mind roles except those in `ignoredAntagRoles`
(`MindRoleSubvertedSilicon` today).

Points an antagonist **gave**: owner question 6; setting `antag_given` (`stand`, `deductions`, `all`). The row's
`author_antag` mark is written when the author's mind holds a counted antagonist role at that moment.

How it is made safe against races and crashes:

- The marks are decided in memory at the moment of the request and written with the row. Under `whole_round`, an
  account that becomes an antagonist later is added to the in-memory set and its earlier rows of the round are
  marked through the account queue.
- At round end the undo runs through the same per-account queue as changes. It selects rows by round id and by the
  in-memory antagonist information; the database marks are only the crash recovery. One pass per account: mark the
  rows Undone, replay each department once.
- Pending audit verdicts are resolved before the undo (6.3).
- At **every round start** (not only at process start) leftover marked Applied rows of older rounds of this server
  are undone, as `RoundStartHousekeeping` does for stale rows today.
- During the round the antagonist sees the points like anyone else (no tell). After the undo the history shows the
  entries dimmed with the label "undone at round end". The label is visible to anyone who may see that history;
  the round-end screen has already published who the antagonists were.
- The CVar `antag_rule` is replaced by `antag_undo` and `antag_given`.

### 2.7 Migration plan

**Recommended: add new migrations and leave `GraveShiftMerits` untouched.**

- Two new pairs (Sqlite and Postgres each, timestamps after `20261222061905`), generated with the repository's
  migration script, because each model change must ship with its migration in the same build stage
  (`PostgresSnapshotMatchesModel` and `ServerDbSqliteTests` fail otherwise):
  - `GraveShiftStanding`: creates `gs_standing`, `gs_standing_change`, `gs_job_rounds`. Additive only.
  - `GraveShiftStandingDropMerits`: drops `gs_merit_entry`, in the stage that removes `MeritEntry` from the model.
- Why not edit or replace the old pair: it has never run on the live Postgres server, but it has run on the local
  development SQLite database and may have run on a Postgres proof database. An edited migration under the same id
  would be skipped there and the schema would silently differ; a replaced pair would leave an orphan
  `gs_merit_entry` on those databases. Neither breaks live, but both leave databases that disagree. A migration
  that has run anywhere is never regenerated under the same id.
- No data is carried over: the old rows are test data on a different scale.
- Before players (a manual step in the last stage, since the test suite runs SQLite only): run the server once
  against a real Postgres from an empty database and from one that already has `GraveShiftMerits` applied, and make
  one change, one overturn and one admin void there.

---

## 3. Rules engine

### 3.1 Ranks

| Rank | Jobs | May change | Per employee / round | Pool / round | Overturns / round |
|---|---|---|---|---|---|
| Top | Captain, Station AI | everyone, including each other | +12 / -10 | +4X / -X, X = station | 3 each |
| Personnel | Head of Personnel | everyone except Captain and AI | +12 / -10 | +4X / -X, X = station | 1 |
| Department head | CE, CMO, RD, HoS, QM | members of own department who hold no rank | +10 / -8 | +7X / -2X, X = department without head | 0 |

Everyone: at most +15 and -10, counted as asked, to the same player within 48 hours (undone and voided changes are
not counted, 2.5). Nobody can change their own points or those of
another character on their own account; "own" is always judged by account.

The Station AI holds the Top rank. Its job asks for points and the exam like the other gated jobs, and no playtime
(owner, 2026-12-23).

Which counter is changed: a department the target belongs to. A department head can only use their own department's
counter. Top and Personnel choose among the target's departments; for a head that is "own department" or "Command",
which is what lets them deduct Command first as the conduct guidance asks. The Silicon department has no head, so
cyborgs are handled by Captain, AI and Head of Personnel, and the AI by the Captain.

Following the behaviour file, there is no limit on what one person can receive in a round from several
authorities together (a head +10 and three station ranks +12 each make 46 in one department). Owner question 15.

### 3.2 Who holds a rank

- **Rank comes from a spawn record, never from the mind's current job.** In `OnPlayerSpawnComplete` the system
  stores, once per mind, the job the player spawned with and whether it was a late join
  (`PlayerSpawnCompleteEvent.JobId` and `.LateJoin`). `TryGetJobAuthority` reads that record. It must not use
  `MindTryGetJobId` as it does today: the mind's job role is overwritten when a brain is built into an AI core
  (`StationAiSystem`), when a ghost role with a job is taken, and by the admin role command, and a crew member
  whose brain went into an AI core would otherwise become Top rank. Test: "brain built into an AI core has no rank".
- Someone promoted at the ID card console, moved by the program, or acting as head has no record for that job and
  so no rank.
- **Round start or late join**: the behaviour file says "held the role from round start". Whether a late-joining
  head may hold the rank is owner question 2; setting `rank_late_join` (`never`, or `first_holder`: only the first
  account to spawn in that seat in the round). Because allowances are per seat (2.5), neither choice can multiply
  a pool.
- **Own PDA**: at spawn the system remembers the PDA in the person's ID slot (next to the existing
  `RememberSpawnCard`). The Crew Ledger cartridge is installed only on PDAs issued to rank holders. Every ledger
  request names the PDA it came from (the fragment knows it as the owner of its interface); the server accepts it
  only if that PDA is the one issued to the requesting mind, the mind is in its own living body, and this session
  has that PDA's interface open (`UserInterfaceSystem.IsUiOpen` with `PdaUiKey.Key`). On anyone else's PDA the
  program shows one line saying it answers only to the officer it was issued to. Points are changed from this PDA
  and nowhere else (the station AI has no PDA and uses its action).
- **Disk space**: a PDA holds 8 programs by default and refuses an install when full, silently. The Head of
  Security's PDA ships with 7, so with the Service Record it is full and the ledger would not install; the CMO,
  Warden and Detective PDAs are at 8 with the Service Record. So before installing, the system raises that PDA's
  `DiskSpace` in code to what is used plus what is needed (no edit to the official `pda.yml`), installs the ledger
  first, and logs an error if any install fails. Test: every rank job's spawn PDA holds both programs.
- The AI has no PDA: it keeps the existing action that opens the ledger window; the same server checks apply except
  the PDA one.
- A lost or destroyed PDA ends the person's ability for the round. Admin command `merits_rebind <player>` binds the
  PDA they hold.
- The existing fit-giver rule stays: borged crew, ghosts and visiting minds cannot act.
- `own_pda` CVar (default true) lets the owner switch the PDA rule off.

### 3.3 Who can receive

Anyone whose current job (spawn job, or the job they were moved to) is in at least one tracked department's job
list (2.1) and who did not enter as a ghost role. This now includes the Captain, the AI and cyborgs (today they
cannot receive). The roster keeps listing dead and departed crew of the round, and offline receivers still work
through the account queue. An account with several characters is listed once, as its newest character that can
receive points, the same one whose profile can be opened.

### 3.4 The change itself, in order

1. Feature on; round running; requester passes 3.2; target is in scope (3.1) and can receive (3.3); the target's
   account is not the requester's account.
2. Old safeguards if switched on (owner question 12): round age, minimum crew.
3. Amount is a whole number, not 0; reason is 3 to 200 characters after trimming.
4. The asked amount fits the per-employee, pool and 48-hour allowances; the smallest remaining allowance is what
   the dialog shows.
5. Apply (2.4), admin log, notice to the receiver with amount, department, author and reason, state refresh.

### 3.5 Overturning

- Captain and AI: 3 per round each. Head of Personnel: 1.
- What can be overturned: an Award or Deduction of the **running round** that is still Applied and was made by a
  lower rank (Top over Personnel and heads; Personnel over heads). Captain and AI can also overturn each other's
  decisions; the dialog then asks them to confirm that the matter was investigated, and the confirmation is logged.
  The Head of Personnel may too (owner answer 14). In every case the person the decision concerns must be someone
  the overturning officer may view, checked by the server: the Head of Personnel cannot overturn a decision about
  the Captain or the AI (owner, 2026-12-23).
- Refused: one's own decision; **any decision whose receiver is the overturner's own account** (so a Captain cannot
  lift the AI's deduction of the Captain); an audit; an admin correction; a job change; an Overturn row.
- Effect: the decision's status becomes Overturned and the counter is replayed (2.3); a new history row of kind
  Overturn (with `related_id`, the overturner as author and a required reason) records it. The Overturn row has
  amount 0.
- The original author's allowances are not given back (2.5). Both people are notified. Admins get an alert.
- An overturn made by an antagonist is taken back at round end under the setting that undoes an antagonist's
  deductions (`antag_given`): the decision counts again and the Overturn row is marked undone (owner, 2026-12-23).

### 3.6 Changing a job

Flow: Captain, AI and Head of Personnel pick a department, then a job; a department head picks a job inside their
own department for a member of their own department. Scope is the same as for points (a head cannot pull someone in
from another department; Head of Personnel cannot move the Captain or AI). The AI and cyborgs can never be moved.
Reason required.

What "moving a person to a job" does here (**recommended**, see owner question 11):

- The Service Record's own idea of the person's current job and department changes. This is what scope, department
  membership and the next head's authority read. It is the existing `_assigned` map, extended from "department" to
  "job and department".
- The **station record** is updated (job title, job icon, job prototype, departments) through
  `StationRecordsSystem`, using the key stored on the remembered spawn card (`StationRecordKeyStorageComponent`);
  skipped when there is no record. (`IdCardConsoleSystem.UpdateStationRecord` is private and is not called.)
- A history row of kind JobChange is written for the person ("from job, to job", author, reason).
- **Not changed**: the ID card (title, icon, access), the mind's job role, playtime tracking, objectives, loadout.
- Jobs offered: jobs of the chosen department that players can normally pick, **except the seven command jobs**
  (an acting head gets no rank anyway). Point-gated jobs below command (Warden and so on) can be given; the list
  marks them when the person does not meet the points.

Limits against misuse (numbers **proposed**, owner question 11):

- A two-second rate limit per author, and at most `moves_per_round` (10) job moves per seat per round.
- Moving a **rank holder** (which takes their rank away, see below) costs the mover one of their overturns for the
  round, so Head of Personnel can do it once and Captain and AI three times. Department heads cannot do it at all.
- A move is undone by moving the person back; that restores a rank holder's rank and is itself a logged move.
- The alert for many moves by one author stays (`watch_round_moves`).
- `moved_in_wait` is kept as a setting but defaults to 0 minutes: the new head can change the person's points at
  once, as the behaviour file says. The per-employee and 48-hour limits are per pair and survive any number of moves.
- Job-change rows survive the antagonist undo.

The existing code this replaces or keeps:

- **ID card console follow** (`OnIdJobWritten`): kept. When the console writes a new job to a known spawn card, the
  same job change is recorded with the console user as author, unless it already matches the record. The console
  reads the previous job from the station record first, so "program first, console afterwards" gives one history
  line, not two.
- **Console demotion** (`console_demotes`): kept and fed by both paths. A rank holder whose job is changed loses
  their rank until they are put back into the job they spawned with.
- **Department-only reassignment** (`MeritAssignRequestEvent`, the Assign control, `rules.assigners`): removed; the
  job change covers it.
- **An antagonist's own cards** (owner, 2026-12-23): a job an antagonist writes to a card in their own name, which
  is the card they joined with or any card linked to their own station record, changes the card only (title, icon,
  access). The station record and the Service Record keep the old job and department, and an admin log line says
  so. A later write by someone else that names no job (an access change, a rename, a typed title) leaves the
  title in the station record alone. A write that names a job is followed, and so is a job change made in the
  program; after either, the console shows the record's job again for every card linked to that record.

---

## 4. Job gate

### 4.1 Thresholds (all from the behaviour file)

| Job | Requirement |
|---|---|
| Captain | Command 200, Security 100, Medical 30, Science 30, Engineering 30, Cargo 30 |
| Head of Personnel | Command 150, Security 30, Medical 30, Science 30, Engineering 30, Cargo 30 |
| Head of Security | Security 200 |
| Chief Medical Officer | Medical 200 |
| Research Director | Science 200 |
| Chief Engineer | Engineering 200 |
| Quartermaster | Cargo 100 |
| Warden | Security 150 |
| Atmospheric Technician | Engineering 100 |
| Chemist | Medical 110 |
| Salvage Specialist | Cargo 30 |
| Station AI (since 2026-12-23) | Command 200, Synthetics 200, Security 100 |
| Nanotrasen Representative | Command 150 (and the command exam) |
| Blueshield Officer | Security 100, Medical 60 |
| Detective | Security 80 |
| Brigmedic | Security 40, Medical 30 |
| Security Officer | Security 30 |
| Station Engineer | Engineering 30 |
| Paramedic | Medical 130 |
| Virologist | Medical 110 |
| Medical Doctor | Medical 30 |
| Scientist, Roboticist | Science 30 |
| Cyborg | Security 30, Medical 30, Engineering 30 |

The rows from Nanotrasen Representative on were added on 2026-12-24 ("Merit-based jobs" in
`Docs/upstream-sync-review.md`). Every job that is not in the table is open to everyone; no job asks for playtime.

### 4.2 Implementation

- `MeritJobGate` becomes `Job` plus a map of department to points. A player qualifies when every listed counter is
  at or above its number. `rules.yml` carries the table above.
- Enforcement points do not change: `StationJobsGetCandidatesEvent`, `IsRoleAllowedEvent`, `GetDisallowedJobsEvent`
  on the server, `MeritJobLockQueryEvent` in the lobby. The lobby tooltip lists each requirement that is not met as
  "Security 40 / 100", one per line.
- **Replaced on 2026-12-24:** the playtime requirements were removed from the job files themselves, so the override,
  its file and the setting `replace_hours` are gone. As first built:
- Points replace playtime for all eleven jobs: `GraveShiftMeritHeads` in `requirement_overrides.yml` gains Warden
  (repeating its no-Felinid rule, which is one of the job's own requirements), the station AI, Atmospheric
  Technician, Chemist and Salvage Specialist (empty lists, which the override type accepts).
- **Losing a job**: the gate is evaluated every time a job is chosen, at round start and at late join, from the live
  counter. A player who drops below a threshold cannot take the job again from the next selection on. The design
  does not remove someone from the job they are playing in the middle of a round (owner question 13).
- An account whose rows are not loaded is still never locked (unchanged safety rule).

### 4.3 Empty seats: the start-up problem and the stall problem

Two facts force a fallback:

- On a new server every counter is 0, the head jobs need 200, and only heads can give points. One author can give
  one person at most +15 per 48 hours, so the first legitimate Head of Security is weeks away.
- Later, the same thing can happen again at any time: Command points come only from Captain, AI and Head of
  Personnel. If the few people who qualify stop playing, nobody can give the points anyone else needs.

The existing safeguard (`gate_min_qualified`: a job is open to everyone while fewer than three accounts **in the
database** qualify) is removed. It opens command to complete newcomers during the start-up, and afterwards it can
close a job for good: three accounts qualify once, stop playing, and the job is shut to everyone forever.

**Recommended replacement, decided per round and per job (setting `gate_fallback = playtime_round`):**

- When a round starts, for each point-gated job the server looks at the readied players. If none of them both
  meets the points and has that job switched on in their preferences, the job is **offered under its original
  playtime requirement for that round** (round start and late join). Otherwise it is on points for that round.
  The decision is made once at round start and does not change during the round.
- In the lobby a player who meets the points sees the job normally. A player who meets only the playtime
  requirement can switch the job on, with a note that they get it only when nobody with the points is ready. A
  player who meets neither is locked as today.
- The server sends the list of jobs on playtime for the running round to clients, for the late-join menu.
- Work: the gate must evaluate the job file's own requirements while the override is active, with
  `JobRequirements.TryRequirementsMet` (public static) on `job.Requirements` (not `GetRoleRequirements`, which
  returns the override), respecting `CCVars.GameRoleTimers`; the client has `JobRequirementsManager.GetPlayTimes`.
  Moderate; no database count and no recount timing to get wrong.
- Result: never open to complete newcomers, no manual switch-over, no permanent stall, and a qualified player who
  wants the seat always gets it ahead of everyone on playtime.

Other values of the setting: `none` (the seat stays empty when nobody qualifies; needs admins to seed points with
`merits_grant` or the server stalls) and `open` (open to everyone, as the old safeguard did). Owner question 1.

---

**Built (owner answers 1, 2026-12-23 and 2026-12-24), in place of the recommendation above:**

- A job is on points for a round when enough ready players count for it: three, or as many as it has places if that is
  fewer, and at least one (`qualifiedToLock` in `rules.yml`). Otherwise it is open to everyone that round, without
  points or the exam. Places are the most a job can have at round start, all stations added up: the second number in a
  station's job list, not the first.
- Each ready player counts for one gated job only, out of those they have switched on, qualify for and could be
  given: the one they set highest, whether or not a station has a place for it at round start. Of two set equally
  high, one with such a place comes before one with none, then the one listed first in `rules.yml` (the most
  senior) is counted.
- When too few count for a job, they count for their next gated job instead. Jobs are given up one at a time and
  everyone counts again after each: first the job with the fewest interested players measured against what it needs,
  of equals the one listed last in `rules.yml`. At the end each job given up is tried again, in the order of
  `rules.yml`, and is on points after all if it and every other job on points reach their number with it. This
  repeats until no job can be put back.
- When more players count for a job than it has places (a job with none keeps one player), the extra ones count for their next gated job instead, so that job stays reserved for a runner-up.
  The seats go to those who set the job highest, then to those with the fewest gated jobs left after it, then to
  the lowest account id. A player reserves one job at most.
- The character editor never locks a priority because of points. Under each gated job it shows a note with the
  points needed, the player's own, and that without them the job is theirs only in a round where too few qualified players ask for it.
  The late-join list locks the job in a round where it is on points.

---

## 5. User interface

The four-tab `MeritRecordControl` is removed. In its place:

| Old tab | Replaced by |
|---|---|
| Record | **Service Record** program: one page, section 5.1 |
| Exam | nothing |
| Audit | the audit terminal's own window, section 6.3 |
| Crew records (issue, view, assign) | **Crew Ledger** program: list, profile, change dialog, job screen, section 5.2 |

The lobby button, the `merits` command and the ghost window open the Service Record page only.

New client files under `Content.Goobstation.Client/_GraveShift/Merits/`: `StandingRecordControl.xaml(.cs)`,
`StandingHeader.xaml(.cs)` (shared header block), `StandingTile.xaml(.cs)`, `StandingHistoryEntry.xaml(.cs)`,
`StandingLedgerControl.xaml(.cs)`, `StandingChangeDialog.xaml(.cs)`, `StandingLedgerUi.cs` (the second cartridge
fragment), `StandingLobbyRow.cs`, `AuditTerminalBoundUserInterface.cs`, `AuditTerminalWindow.xaml(.cs)`.

### 5.1 Service Record (own record), top to bottom

**Header block** (`StandingHeader`), a framed panel:

- Left: portrait, a `SpriteView` at 64 by 64, scale 2, facing south (the pattern in `RoundIntroOverlay.xaml.cs`).
  In the round it shows the player's own body, which the client always has. In the lobby it shows the selected
  character built with `LobbyUIController.LoadProfileEntity`; that dummy is deleted when the window closes. As a
  ghost it shows a neutral placeholder.
- Right, four rows:
  1. Character name.
  2. Header department name and its points on the left; this round's net change on the right, green with a plus or
     red with a minus, blank when 0.
  3. Job name on the left; "Rounds worked: N" on the right (from `gs_job_rounds`).
  4. A two-line hint: the next job this department's points unlock on the left and "current / needed" on the
     right. The next job is the gate with the lowest requirement in that department that is still above the
     current points. If the counter is at the maximum the hint says the department maximum is reached. If no gate
     is left above the current points but the counter is below the maximum, it says no further post needs more
     points. Service has no gated job and says so. A job counts here only for the department it asks the most
     points of (since 2026-12-24), so the hint names a post of that department.

**Department tiles**: a `GridContainer` with four columns, two rows, in the order Command, Security, Engineering,
Medical, Science, Synthetics, Cargo, Service. Each tile: badge on top, department name, points. A counter at the
maximum is drawn in green. The tile border uses the department's own colour from its prototype.

Badges, from sprites already in the repository (no new art needed to ship):
`Resources/Textures/Structures/Wallmounts/signs.rsi`, states `bridge` (Command), `security`, `eng`, `medbay`, `sci`,
`ai` (Synthetics), `cargo`, `bar` (Service); all eight exist. They are SS14's own art, referenced in place so their
attribution file is untouched. Later, a set of our own badges can replace them under
`Resources/Textures/_GraveShift/Interface/standing_badges.rsi` without code changes (the badge per department is a
field in `rules.yml`). Owner question 16.

**History**, newest first, last 50, scrollable. Each entry, two lines:

- Line 1: signed amount in green or red; a short department tag from locale (CMD, SEC, ENG, MED, SCI, SYN, CRG,
  SRV); the author's job icon and name; on the right "this round" or "Round N".
- Line 2: the reason in italics.

Job icons come from the author's job prototype (`JobPrototype.Icon`, a `JobIconPrototype`, textures in
`Resources/Textures/Interface/Misc/job_icons.rsi`), the same pattern as `CrewManifestSection.cs`. Central Command
rows use `JobIconNanotrasen` (`Nanotrasen.png`), admin corrections use the `Admin.png` icon, unknown jobs
`Unknown.png`.

Job changes are listed in the same list: no amount, the tag of the new department, "old job to new job", the author
and the reason. Overturned and undone entries are **dimmed and carry a short label** ("overturned", "undone at round
end", "voided by an administrator"); the engine has no strikethrough text tag and none is added. Officers who may
see a person's history see the undone and voided entries too, as the person does (owner, 2026-12-23). Overturn rows read "overturned by" with the
reason. The auditor's accepted-report rows read "report accepted".

### 5.2 Crew Ledger (rank holders)

A second cartridge, `MeritLedgerCartridge`, installed only on PDAs issued to rank holders (3.2). While it is the
open program, the fragment sets the PDA window's own frame colour to amber (`PdaWindow.BorderColor` is public; set
on entering the tree, restored on leaving), so the whole frame differs from the Service Record as the behaviour
file describes, with no edit to `Content.Client`. If that proves fragile, the fallback is an amber border panel
inside the fragment. Program icon: a paper state from `Resources/Textures/Objects/Misc/bureaucracy.rsi` (it has no
folder state), distinct from the book icon of the Service Record.

**Screen 1, the list.** Department headings in tile order; a station-wide rank sees all eight, a department head
sees their own. Under each heading one row per person: points in that department, the job in brackets, job icon,
name, and a "profile" link on the right. Heads appear under their own department and again under Command. The
viewer's own row is marked and opens the Service Record page inside the ledger. A footer shows the viewer's
remaining pool for the round ("+28 / -7 left, X = 7"), remaining overturns and remaining job moves.

**Screen 2, the profile.** "Back" and "Change job" across the top (Change job is hidden for the AI and cyborgs and
for people the viewer may not move). Then the header block as in 5.1 with two differences: the job row shows rounds
worked, and each department line the viewer may change ends in a "change" link instead of the round's net change. A
head viewed by Captain, AI or Head of Personnel shows two such lines, department and Command. Then that person's
history, limited to the departments the viewer may see. Entries the viewer may overturn carry an "overturn" link
with the number left.

Portrait of another person: the server sends the body's network id; the client shows it if that body is currently
known to it, otherwise the placeholder with the person's job icon. The image may be a little out of date for a body
that has just left view. No character profile data is sent.

**Change dialog**, drawn over the dimmed profile inside the fragment: the name and "Department: current points";
a row with a minus-one button, the pending amount, a plus-one button; a reason box; Cancel and Apply. The buttons
stop at the smallest remaining allowance, and one small line under the row says what is left for this person. Apply
is disabled until the amount is not 0 and a reason is written.

**Overturn dialog**: the decision being reversed, a reason box, Cancel and Confirm; with the investigation
confirmation when Captain and AI overturn each other.

**Job screen**: for station-wide ranks a department list, then the job list of the chosen department; for a
department head the job list only; a reason box and Confirm. Moving a rank holder shows that it costs an overturn.

### 5.3 Right-click option (removed)

Removed by the owner on 2026-12-23: points are changed only from the Crew Ledger.

### 5.4 Lobby counters row

`HumanoidProfileEditor.xaml`, Jobs tab: one GraveShift-marked `BoxContainer` between the top row and the job list.
`RefreshJobs()` raises a client-local event carrying that container (same idea as `MeritJobLockQueryEvent`, so
`Content.Client` needs no reference to our client code); the merits client fills it with eight small chips: badge,
short name, points. A counter at the maximum is green and marked "MAX". It refreshes with the job list, which the
merits client already triggers through `JobRequirementsManager.NotifyUpdated()`.

### 5.5 Messages

Client to server: state request; change (PDA, token, department, amount, reason); overturn (PDA, entry handle,
reason, investigated flag); job change (PDA, token, job, reason); view (PDA, token). Server to client: state (own
counters, round net change per department, job, rounds worked, history, gates, the jobs on playtime this round,
and for a rank holder: rank, X, remaining pool, overturns and moves, roster with points per department); results
for each request; the open-window event with an optional token. Entry ids stay hidden from heads' views except as
opaque handles for the overturn link.

---

## 6. CentCom Auditor and the audit terminal

### 6.1 The ghost role

- Same station event as today (`MeritDepartmentAudit`: weight 5, earliest 20 minutes, 10 players, once per round),
  same ghost-role raffle. Role name and description rewritten as a CentCom Auditor sent to inspect the station.
- Gear: unchanged except the ID and one new item. The behaviour file asks for access everywhere. Giving
  `MeritInspectorIDCard` the `AllAccess` group plus `CentralCommand` also opens the communications console and the
  command teleporter, which `audit.yml` left out on purpose; owner question 10. The headset is already
  `ClothingHeadsetAltCentCom`, which hears every channel.
- Still mind-shielded and antagonist-immune. Still marked with `MeritInspectorComponent` when the role is taken;
  that mark plus the account is the "arrived in the role" test.

### 6.2 Arrival by shuttle with no map edits

- In `Started`, after the rule's own checks have passed, the rule loads
  `Resources/Maps/Shuttles/AdminSpawn/ERT-Small-Base.yml` onto a temporary map with `MapLoaderSystem.TryLoadGrid`.
  That file has a shuttle component, docking airlocks and no ghost-role spawners. (`LoadMapRule` is not used: it
  loads in `Added`, before the checks, so an abandoned rule and the rule start-and-end test would each load a
  grid. `arrivals_micro.yml` is unsuitable: it becomes a station and carries an arrivals timer.)
- The ghost-role marker is placed in code on an unblocked floor tile of the grid. The shuttle console is removed
  after loading so nobody can fly the shuttle away.
- When a player takes the role, the rule asks `DockingSystem.GetDockingConfig` for a free dock on the station,
  ignoring docks that carry `PriorityDockComponent` (so the arrivals and evacuation docks stay free). If there is
  one, the shuttle flies there (`ShuttleSystem.FTLToDock`) and the arrival is announced when it docks. If there is
  none, the fallback below is used; `FTLToDock` is never called without a dock, because it would otherwise leave
  the shuttle in open space.
- Three minutes after docking the shuttle leaves if nobody is aboard; ten minutes after docking it leaves in any
  case, after moving anyone aboard to the dock (**proposed** times). The shuttle and the temporary map are deleted
  when it leaves and when the rule ends.
- Fallback, automatic: if the grid cannot be loaded or no dock is free, the auditor appears at an arrivals spawn
  point as today. CVar `audit_shuttle` (default true) forces the fallback when off.
- Nothing has to be placed on any station map. Optional for the owner, later: build a dedicated small shuttle in
  the editor and point the rule's `gridPath` at it.

### 6.3 The audit terminal

Three ways to provide the console:

| Option | Map work | Verdict |
|---|---|---|
| A handheld terminal in the auditor's starting gear | none | **recommended** |
| A console on the arrival shuttle | needs a custom shuttle file | later, with the optional shuttle |
| A fixed console on the station | the owner places it on every map | not recommended |

The terminal (`MeritAuditTerminal`) is an item with its own window, modelled on our Document Printer (print delay,
paper spawned at the holder with `PaperSystem.SetContent`). It reuses the sprite of Goob's `HandheldFaxNTR`
(`_Goobstation/Objects/Tools/official_fax.rsi`, which has no in-hand states). Anyone else who opens it sees an
"authorisation required" line; the server checks the user's `MeritInspectorComponent` and account on every request.

Flow:

1. **Start audit.** The terminal draws a department (same rules as today: enough living crew, never a department
   the auditor's account belonged to this round, each department at most once per round), prints an order naming
   it, and the station hears that the department is under audit. One audit is open at a time, and at most
   `audit_max_per_round` (3, **proposed**) per round. **The list of members is fixed at this moment**: every
   account in that department in the round, the head included, dead and departed crew included. People moved in
   or joining afterwards are not affected, and people moved out still are.
2. **File report.** Not earlier than 5 minutes after the order **(proposed)**. The auditor picks one of five
   outcomes and writes the report (40 to 1000 characters **(proposed)**), then sends it.
3. **Verdict timer.** 2 minutes for the first report of the round, 2 more for each later one, 10 at most
   **(proposed steps; the behaviour file only gives the ceiling)**. The terminal shows the countdown; a new audit
   can start meanwhile.
4. **Verdict.** The terminal prints a verdict document, the station hears the outcome, and the points move.

Outcomes and amounts. The behaviour file gives no numbers; these are **proposed** (owner question 8):

| Outcome | Each member on the fixed list |
|---|---|
| No violations | +2 |
| Minor violations | 0 |
| Serious violations | -2 |
| Department obstructed the inspection | -4 |
| Inspection impossible | 0 |

Rows are kind Audit with Central Command as author, in the department's own counter. They use nobody's allowance,
cannot be overturned by station ranks, are undone for antagonists like any other received change, and can be voided
by an admin.

Lifetime of the rule: it stays active until the round ends, or until the auditor is gone and no verdict is pending.
Timers run in `ActiveTick`. When the round ends, verdicts still waiting are resolved at once, before the antagonist
undo, by the same rules as a timer running out.

### 6.4 Review, the auditor's power, and the auditor's reward

Without a check, one raffle winner could take 4 points from every member of several departments, far more than a
Captain's whole pool. So (**proposed**, owner question 9):

- When a report is sent, online admins get an alert with the department, the outcome and the full text, and can
  answer with `merits_audit_review <id> accept` or `reject` while the verdict timer runs.
- A report that **takes points away** (serious, obstructed) moves points only if an admin accepted it. If nobody
  reviewed it, the verdict is "noted, no change". A report that gives points or changes nothing is accepted when
  the timer ends, provided it passed the formal checks (time since the order, text length).
- A rejected report moves no points; the verdict document says the report was returned.
- The reward. The behaviour file: one Command point per three correct reports, not counting "impossible". A
  "correct" report is an accepted one. Each accepted report that is not "impossible" is stored for the auditor's
  account as a zero-point row of kind AuditReport. The auditor receives +1 Command (kind Audit) whenever the
  number of such rows that are not voided, divided by three and rounded down, is larger than the number of reward
  rows that are not voided; at most one reward per round. Counting this way cannot pay twice for the same three
  reports after a void. The count carries across rounds.
- The full report text goes to the admin log; the history row keeps only the short outcome. AuditReport rows
  survive the antagonist undo.
- The auditor's report and reward rows are shown to the account that played the auditor and to admins only, never
  in the profile another rank holder opens: they would tie that crew character to the auditor.

Removed: the Audit tab, `MeritAuditVerdictRequestEvent`, the Commended/Reprimanded verdict, head-only rows,
`MeritSystem.AuditReceivers`. `merits_audit [department]` stays; the department argument now fixes the first order.

---

## 7. CVars, commands, logging, guidebook, tests

### 7.1 CVars (prefix `graveshift.merits.`)

On the command line a CVar is given as one argument with an equals sign, for example
`--cvar graveshift.merits.min_crew=1`.

Kept: `enabled`, `gate`, `replace_hours` (removed on 2026-12-24), `min_crew`, `min_round_minutes` (defaults per owner question 12),
`watch_window_days`, `watch_round_moves`, `console_demotes`, `moved_in_wait` (default now 0), `roundend_summary`,
`audit_enabled`, `audit_min_department_crew`, `audit_wait_minutes` (how long the ghost-role offer stays open).

Removed: `note_mode`, `antag_rule`, `per_receiver_merits`, `per_receiver_demerits`, `hard_floor`,
`reciprocal_hours`, `demerit_lapse_days`, `standing_floor`, `exam_required`, `exam_retry_minutes`,
`gate_min_qualified`, `watch_pair_merits`, `watch_round_demerits`, `watch_receiver_merits`, `audit_min_minutes`.

New (defaults from the behaviour file unless marked):

| Name | Default |
|---|---|
| `points_max` | 230 |
| `head_employee_plus` / `head_employee_minus` | 10 / 8 |
| `head_pool_plus_per_x` / `head_pool_minus_per_x` | 7 / 2 |
| `station_employee_plus` / `station_employee_minus` | 12 / 10 |
| `station_pool_plus_per_x` / `station_pool_minus_per_x` | 4 / 1 |
| `pair_hours`, `pair_plus`, `pair_minus` | 48, 15, 10 |
| `overturns_top`, `overturns_personnel` | 3, 1 |
| `x_floor` | 1 (proposed, question 4) |
| `x_mode` | `round_start` or `peak` (question 4) |
| `rank_late_join` | `never` or `first_holder` (question 2) |
| `ai_rank` | true or false (question 3) |
| `antag_undo` | `whole_round`, `while_antag` or `off` (question 5) |
| `antag_given` | `stand`, `deductions` or `all` (question 6) |
| `own_pda` | true |
| `gate_fallback` | `playtime_round`, `none` or `open` (question 1) |
| `moves_per_round` | 10 (proposed, question 11) |
| `audit_shuttle` | true |
| `audit_max_per_round` | 3 (proposed, question 9) |
| `audit_negative_needs_review` | true (proposed, question 9) |
| `audit_report_min_minutes` | 5 (proposed) |
| `audit_points_clean`, `audit_points_serious`, `audit_points_obstructed` | 2, 2, 4 (proposed) |
| `audit_verdict_base_seconds`, `audit_verdict_step_seconds`, `audit_verdict_max_seconds` | 120, 120, 600 |
| `audit_reports_per_point` | 3 |
| `watch_pool_percent` | 80 (alert when one author has used this share of a pool) |
| `watch_receiver_round` | 25 (alert when one person has gained this much in one round; proposed) |

Job thresholds stay in `rules.yml`, not in CVars.

### 7.2 Admin commands (all `AdminFlags.Admin`)

- `merits_show <player>`: the eight counters and recent history with entry ids.
- `merits_grant <player> <department> <amount> <reason...>`: kind Admin, any signed amount, limited by 0 and max.
- `merits_set <player> <department> <value> <reason...>` (new): sets a counter exactly (a row with `set_value`).
- `merits_void <entryId>`: voids an entry and replays the counter; again to restore.
- `merits_void_given <player> <roundId>` (new): voids every Award and Deduction that account gave in that round.
- `merits_recount <player>` (new): replays the account's counters and reports differences.
- `merits_limits <player>` (new): rank, X, remaining pool, per-person and 48-hour use, overturns and moves left.
- `merits_stats`, `merits_given <player> [days]`, `merits_pairs [days] [min]`: kept, re-pointed at the new table.
- `merits_rebind <player>` (new): binds the PDA the player holds as their issued PDA.
- `merits_audit [department]`: kept. `merits_audit_review <id> <accept|reject>` (new).
- `merits_exam`: deleted.

### 7.3 Logging and alerts

Admin log type `GraveShiftMerits` (20001) is kept. One line each for: change (author, receiver, department, asked,
applied, new value, reason), refused change with the cause, overturn (with the investigated flag), job change,
antagonist undo (per account, count and net), audit order, audit report (full text), review, verdict, verdicts
resolved at round end, admin command. Admin chat alerts: an author passing `watch_pool_percent` of a pool; a pair
reaching the 48-hour cap; a receiver passing `watch_receiver_round`; every overturn; `watch_round_moves` job
changes by one author; every move of a rank holder; every audit report. The round-end summary lists the round's
changes and marks undone ones.

### 7.4 Guidebook

`Resources/ServerInfo/_GraveShift/Guidebook/Command/ServiceRecord.xml` is rewritten in our own words. Sections:
what standing points are and the eight departments; where to see them (PDA, lobby); which jobs need how many (the
table in 4.1) and when a job is open to everyone instead; who can change points and the limits; how to give
points well, written from the conduct guidance (reward on the spot, the amount shows how good the work was; deduct
only for deliberate misconduct, never for inexperience or honest mistakes; short specific reasons; one standard for
everyone; hear the other side first; superiors deduct Command before department points from a head); overturning;
changing a job and that the ID card still needs the console; antagonists; the CentCom Auditor and the five
outcomes. No exam section.

### 7.5 Tests

Delete: `MeritExamTest.cs`.

`MeritGameTest`, the base class of the game tests, lives inside `MeritIssueTest.cs` today; it moves to its own file
first, loses its exam and pending helpers and gains "set counter", "make head", "issued PDA" helpers.

- `MeritMathTest` (on `StandingMath`): clamp at 0 and max, applied amount, the replay and both order cases of 2.3,
  set rows, gate with several departments, limit arithmetic, X pools and floor, next-unlock hint, auditor reward
  count with voided rows.
- `MeritIssueTest`: each rank's scope (Captain and AI each other, Head of Personnel not them, heads own department
  only); per-employee, pool and 48-hour limits; the 48-hour rule with the watch window set to 0; X modes and the
  floor, X when nobody readied; pools per seat (a second account in the seat gets no new pool); immediate counter
  and history; refused zero-effect change; a partial clamp uses the applied amount of the round allowances and the
  asked amount of the 48-hour limit; failed store releases allowance; refused
  outside a running round; own account refused; own-PDA rule, stolen PDA, promoted head, late-join head under both
  settings, **brain built into an AI core has no rank**; borged head; offline receiver; reconnect during a change
  shows the new value; antagonist undo under each setting, run in both orders, after a crash at the next round
  start, and for given points under each setting; head belongs to Command; Blueshield can receive, Radio Host not.
- New `MeritOverturnTest`: quotas 3, 3, 1; who can overturn whom; not own decision; not a decision about one's own
  account; not audit; counter replayed; allowance not refunded; cannot overturn twice.
- `MeritAssignTest` becomes job-change tests: department then job; head only own department; AI and cyborgs never;
  station record updated, ID card untouched; console follow writes one line; rank lost and restored; moving a rank
  holder costs an overturn; moves per round capped; new head can change points at once; command jobs not offered.
- `MeritGateTest`: the eleven thresholds, Captain and Head of Personnel needing all six, losing the job below a
  threshold, per-round fallback (no qualified candidate ready gives playtime; one ready gives points; newcomer
  locked either way; decision fixed for the round), the other fallback settings, gate off, unknown user.
- `MeritViewTest`: Captain and AI as targets, heads' limited view, hidden statuses, no ids, offline read.
- `MeritClientTest` and `MeritLobbyTest`: state reaches client, tiles and header values, ledger only on the issued
  PDA, **every rank job's spawn PDA holds both programs**, lobby counters row, the note on a gated job,
  lock tooltip lines.
- `MeritAuditTest`, on the default test map: terminal only for the auditor, order draw, member list fixed at the
  order, five outcomes and their points, negative outcome without review moves nothing, growing timer, cap per
  round, review accept and reject and timeout, verdicts resolved at round end, reward at three accepted reports
  across rounds and once per round, "impossible" not counted. The dock choice and the fallback are tested as units;
  real docking on a real station map is left to the owner's play-test (it would be as slow and memory-hungry as
  `TestEventScheduler`).
- `MeritCommandTest`: grant, set, void and restore, void given, recount, limits, rebind, review.
- `MeritRulesPrototypeTest`: rules consistency, thresholds equal the behaviour file, no job asks for playtime, every
  job a station offers needs points or is on the open list, the other requirements are kept, locale completeness, cartridges and terminal spawn, badge sprites exist.
- `MeritDatabaseTest`: unchanged, plus a SQLite round trip of `ApplyStandingChangeAsync` and of a replay. The
  Postgres round trip is the manual step of 2.7.

The merit tests already take about 21 minutes; keep `GRAVESHIFT_TEST_TIME_LIMIT_MINUTES` set when running them.

### 7.6 Documents to update when building

`Docs/Designs/merits-demerits-final.md` (mark as superseded by this file), `Docs/Designs/owner-decisions.md`,
`Docs/pending-decisions.md`, `Docs/claude-handoff.md`, `Docs/upstream-sync-review.md` (each judgement call and each
owner answer; its exam mentions), and `CLAUDE.md` only if the owner asks (its Imperial rule now has the owner's
exception for the wiki's numbers).

---

## 8. Build plan

Each stage compiles on its own, ends with the three checks from `CLAUDE.md`, and leaves the game playable. A model
change always ships with its migration in the same stage.

| # | Stage | Contents | Size | How to verify |
|---|---|---|---|---|
| 1 | Remove the exam | Everything listed in section 1; gates keep working without it | small | build, linter, remaining merit tests |
| 2 | Storage, additive | Three new tables, queries, migration pair `GraveShiftStanding`, pure `StandingMath` beside the old code. Old code and old tests untouched | medium | new math tests, SQLite round trip, snapshot test |
| 3 | Core swap | Move `MeritGameTest` to its own file. Engine (spawn-record ranks, scope, receivers, limits per seat, X, immediate apply through the account queue, replay, antagonist undo, overturn), job gate with thresholds, override entries and per-round fallback, admin commands, CVars, a plain Service Record page and a plain roster with a change form, audit rule cut down to "the ghost role arrives, no verdict". Delete `MeritEntry`; migration pair `GraveShiftStandingDropMerits`. Rewrite the Issue, Overturn, View, Gate, Command, Math, Rules, Client and Lobby tests; cut the Audit tests to arrival only | very large | those tests |
| 4 | Own PDA and job change | Issued-PDA binding and disk space, ledger cartridge install, job change with station record, console follow, rank loss, move limits | medium | job-change tests, PDA tests |
| 5 | Full interface | Service Record page, Crew Ledger, dialogs, lobby row, locale | large | client tests, then a look in the running game by the owner |
| 6 | Auditor | Restyle, access, shuttle arrival, terminal, reports, timer, review, reward | large | `MeritAuditTest`, then one admin-started audit in the running game |
| 7 | Finish | Guidebook, document updates, full test run, Postgres proof (2.7) | small | full suite with the raised time limit |

Stage 3 is large because the old engine, gate, audit rule, commands, database code and client all use the old
table and the old math, and the old tests test the old rules; none of them can be changed halfway and stay green.

Work for the owner, none of it required to ship:

- Nothing must be placed on any map, and no map file changes.
- Optional: a dedicated auditor shuttle built in the editor; optional own badge art (eight 32 by 32 icons).
- Before going live: delete nothing; the new migrations run on their own.

---

## 9. Owner questions

1. **Seats nobody qualifies for.** Everyone starts at 0 and head jobs need 200, so for weeks nobody qualifies; and
   later, if the few who qualify are not playing, nobody can hand out the points others need. What should happen
   to a point-gated job in a round where no ready player has the points?
   - A: that round, the job is offered under its old playtime requirement; a player with the points always gets it
     first. **Recommended.** New players never get command, and the server cannot get stuck.
   - B: the seat stays empty. Closest to the behaviour file, but admins must hand out starting points by command or
     no one can ever qualify.
   - C: the seat is open to everyone that round.
   - With any of these, admins can still give trusted regulars a starting amount.
2. **Heads who join late.** The behaviour file says only someone who held the role from round start can change
   points. A Captain who joins five minutes in could then do nothing all round.
   - A: round start only, as written.
   - B: also the first person to take that seat in the round, if it was empty until then. A second person in the
     same seat never gets powers, and the round's allowance belongs to the seat, so it cannot be doubled.
     **Recommended**, because rounds here often start small.
3. **Station AI.** The AI has the same powers as the Captain (anyone's points, including the Captain's), but the AI
   job needs only five hours as a cyborg. You put the AI's points requirement out of scope.
   - A: leave it: full powers, five-hour job.
   - B: give the AI job its points requirement after all (Command 200, Synthetics 200, Security 100, from the
     behaviour file), with the same playtime fallback as question 1. **Recommended.**
   - C: the AI cannot change points or jobs at all.
4. **How many points a head can hand out in a round (X).** The pools are multiples of X, the number of players,
   and the behaviour file fixes X at round start. A round that starts with 3 players and fills to 40 leaves the
   Captain with +12 and -3 for the whole round.
   - A: fixed at round start, as written.
   - B: X is the highest number of crew reached so far in the round. **Recommended** for a server that fills by
     late joining.
   - Either way, proposed: X is never less than 1, so a head who started alone can still reward a late joiner.
5. **Antagonists: which changes are undone.** The behaviour file: if a player was an antagonist in a round, every
   change they received that round is undone.
   - A: exactly that, per account, conversions included. Side effect: a crew member who is deducted, then dies and
     takes an antagonist ghost role (or gets converted), has the deduction wiped.
   - B: only changes received while that character was an antagonist. A traitor still loses everything; a crew
     member converted later keeps what they earned or lost as crew. **Recommended.**
6. **Antagonists: points they gave.** A traitor Captain can deduct 10 from every head, and a head sitting just
   above 200 then loses the job next round.
   - A: what an antagonist gave stands (the behaviour file only mentions received changes); admins can void it by
     command.
   - B: deductions given by an antagonist are undone at round end; their awards stand. **Recommended.**
   - C: everything an antagonist gave is undone.
7. **Passenger and Visitor.** There is no "Civilian" counter among the eight. Should they earn nothing, or count as
   Service? Recommendation: count as Service, so a helpful passenger can be rewarded; Service points unlock no job.
8. **Audit amounts and times.** The behaviour file gives no numbers. Proposed for every member of the audited
   department (the head included, in the department's counter): no violations +2, minor 0, serious -2, obstructed
   -4, impossible 0; the report can be filed 5 minutes after the order; the verdict takes 2 minutes for the first
   report and 2 more for each later one, up to 10; the shuttle leaves 3 minutes after docking when empty, 10 at
   the latest. Accept, or give other numbers?
9. **How much power the auditor has.** The auditor is whoever wins the ghost-role raffle. Unchecked, one player
   could take 4 points from every member of every department in one round.
   - Proposed, **recommended**: at most 3 audits per round; a report that takes points away only counts when an
     admin accepts it (with no admin answering, the verdict is "no change"); reports that give points or change
     nothing go through on their own; an accepted report is a "correct" one for the auditor's own reward
     (1 Command point per three), at most one reward per round.
   - Alternative: every report goes through on its own, admins can only reject in time. More life in rounds without
     admins, more room for abuse.
10. **Auditor access.** "Access everywhere" also opens the communications console and the command teleporter, which
    the current auditor card leaves out on purpose. Full access as described, or everywhere except those?
    Recommendation: full access, since the auditor is shielded from being an antagonist and every report is logged.
11. **What a job move does.** Proposed: the crew manifest and station record show the new job, the person's
    Service Record moves to the new department, and the ID card is not touched (title and access still need the ID
    card console). Also proposed: an authority may put someone into Warden, Atmospheric Technician, Chemist or
    Salvage Specialist without the points, never into a command job; at most 10 moves per authority per round;
    moving a head out of their job (which ends their powers until they are moved back) uses up one of the mover's
    overturns. Accept, or change any of these? Recommendation: accept.
12. **Old safeguards.** Today nobody can give points in the first 10 minutes of a round or with fewer than 5 crew.
    The new rules say to reward on the spot. Recommendation: default both off (0 minutes, 1 crew) but keep the
    settings.
13. **Dropping below a threshold in the middle of a round.** Proposed: the player keeps the job (and, for a head,
    the powers) for the rest of the round and cannot pick the job again afterwards. Alternative: remove them at
    once, which needs a mechanism that does not exist and is harsh after one deduction. Recommendation: proposed.
14. **Overturning the Captain or AI.** The behaviour file lets a decision of the Captain or AI be overturned "with
    an investigation" but does not say by whom. Proposed: only Captain and AI can overturn each other; Head of
    Personnel cannot. Alternative: Head of Personnel can too, using their single overturn. Recommendation: proposed.
15. **Total a person can gain in one round.** Following the behaviour file there is no cap across authorities: a
    head and three station ranks can together give one person 46 in a round, so 200 is reachable in about five
    rounds with four cooperating officers. Leave it (admins get an alert at 25 in a round, **recommended**), or
    add a hard cap per person per round?
16. **Department badges.** Ship with the existing department sign sprites as badges (no new art), or wait for a set
    of our own drawn badges? Recommendation: ship with the signs; own art can replace them later without code
    changes.

## Owner answers (binding; they override the options and recommendations above)

Answers given by the owner on 2026-12-22 to the sixteen questions in `Docs/Designs/standing-points-design.md`:

1. Seats nobody qualifies for: the job is OPEN TO EVERYONE that round (not the playtime fallback). A player with the points still gets it first.
2. Late heads: round-start holders plus the first person to take a seat that was empty until then.
3. Station AI: gate the AI job (Command 200, Synthetics 200, Security 100) with the same rule as answer 1.
4. X: fixed at round start, never less than 1.
5. Antagonist undo: only changes received while that character was an antagonist.
6. Points an antagonist gave: their deductions are undone at round end; their awards stand.
7. Passenger and Visitor: earn nothing.
8. Audit numbers: accepted as proposed (+2 / 0 / -2 / -4 / 0; report 5 minutes after the order; verdict 2 minutes plus 2 per later report, up to 10).
9. Auditor power: at most 3 audits a round; a report that takes points away counts only when an admin accepts it; others go through.
10. Auditor access: full access.
11. Job moves: accepted as proposed.
12. Old safeguards: off by default (0 minutes, 1 crew), settings kept.
13. Dropping below a threshold mid-round: keep the job for that round.
14. Overturning the Captain or AI: the Head of Personnel may too, with their single overturn.
15. Total gain per round: no cap; admin alert at 25.
16. Badges: existing department sign sprites.

Earlier the same day: use the wiki's numbers; points gate only the command jobs plus Warden, Atmospheric Technician, Chemist and Salvage Specialist (and now the AI; replaced on 2026-12-24, see below); existing jobs only; drop the command exam; keep the ghost-role inspector, restyled as a CentCom representative, with an audit console.

17. THE EXAM IS KEPT (owner, later on 2026-12-22; this overrides every part of this document that says the exam is removed, including section 1 "Deleted: the exam, completely", build stage 1 and the test deletions). It works as the behaviour file describes: it is needed for Captain, Head of Personnel, the five department heads and the station AI (not for Warden, Atmospheric Technician, Chemist or Salvage Specialist); it is offered in the Service Record once the player has the points for at least one of those jobs; one pass covers all of them and is never retaken; the existing question pool, 10 questions with 8 to pass, and the 30-minute retry stay. In a round where a seat is open to everyone because no ready player qualifies, neither points nor the exam are needed. A pass or fail must be stored in the new storage, since the old entry table that held exam rows is dropped. The authority powers of a head do not depend on the exam separately: whoever holds the seat under the rank rules has them.

## Owner answers (2026-12-23)

1. The right-click "change standing points" option is removed. Points are changed only from the PDA Crew Ledger.
2. The station AI job no longer needs 5 hours as a cyborg: the same rule as the other gated jobs.
3. The character editor keeps a point-gated job selectable and shows a note: the points needed, the player's own,
   and that without them they get the job only in a round where no qualified player takes it.
4. Entries undone at a round end and entries voided by an admin are both visible, with a label, to officers who may
   see that history and to the person.
5. Each ready player counts for one gated job only: their highest-priority one that they could be assigned.
6. An award an antagonist officer overturned is restored at round end, under the setting for an antagonist's
   deductions.
7. A department named in the audit command never overrides that the auditor's own department is not drawn.
8. An overturn is refused unless the person the decision concerns is one the overturning officer may view. So the
   Head of Personnel cannot overturn a decision about the Captain or the AI, and can still overturn a decision the
   Captain or AI made about crew they may view.

## Owner answers (2026-12-24)

1. No job asks for playtime any more. Jobs need points (table in 4.1) or are open to everyone. Playtime for antagonist
   roles and starting items stays.
2. A job with several places is open to everyone until three ready players qualify for it (4.3).
3. The Exams section of the Service Record is always shown and lists every exam, with what is still missing. This
   replaces "offered in the Service Record once the player has the points" in answer 17 as far as showing goes; who may
   sit an exam did not change.

Details and judgement calls: "Merit-based jobs (2026-12-24)" in `Docs/upstream-sync-review.md`.
