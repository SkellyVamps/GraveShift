# Pending decisions for the owner

Written overnight on 2026-12-22. Each item has a recommendation. Until you answer, the test branch uses the
recommended option for every item.

## 1. Merits and demerits: 28 player-visible defaults

The full list is in `Docs/Designs/merits-demerits-final.md`, section 9.1 ("Things players will notice"). Each line
there names the setting that changes it. Your eight earlier answers are already applied.

- **Recommended:** accept all 28 as built.
- **Alternative:** name the numbers you want changed; most are a one-line config change.

The ones most worth a look:

| # | Default as built | Why you might change it |
|---|---|---|
| 2 | Merits are listed publicly at round end; demerits never | Some servers prefer both private |
| 5 | Demerits stop counting after 30 days; merits never expire | Shorter or longer memory |
| 6 | A department's standing never reads below -3 | Deeper hole means longer lockout |
| 13 | No entries in a round's first 10 minutes | Short rounds get less time to award |
| 18 | Failed exam can be retried after 30 minutes | Longer wait makes the exam matter more |
| 20 | In the lobby the exam opens only with the console command `merits` (no button) | A lobby button is a small follow-up |
| 23 | Audit is occasional: at most one per round, from minute 20, with at least 10 players | Raise or lower how often |
| 27 | Audit verdict gives one merit or demerit to everyone in the department, outside all budgets | Biggest single swing in the system |

## 2. Command exam: question wording

25 questions with four answers each, written from this repo's Standard Operating Procedures pages. They are in
`Resources/Locale/en-US/_GraveShift/merits/` and listed in the design, section 2.18.3.

- **Recommended:** ship as written and correct individual questions as players report them.
- **Alternative:** read through and send corrections before it goes live.

## 3. Forensics: DNA from touch is now time-stamped

The blood DNA fix also stamps DNA left by drinking, syringes, vomit and gibs with the time it was left, and keeps one
entry per DNA string on an item. This goes slightly beyond the bug you asked me to fix.

- **Recommended:** keep it; scan results show an age for every DNA line.
- **Alternative:** revert to stamping blood only.

## 4. Committing and pushing

Nothing from tonight is committed on `claude/practical-ritchie-wt9twk`. Pending there: the DNA time stamp fix and the
whole merits and demerits feature (record, PDA app, job lock, command exam, department audit).

- **Recommended:** commit both as separate commits and push, once you have looked at the morning report.
- **Alternative:** play-test first on the test branch, then commit.

## 5. Not checkable without you

- How the Service Record window, the exam tab and the audit tab look on screen.
- The Station AI's button for opening the record.
- The inspector's gear and which doors the inspector's ID opens on a real map.
- The Postgres migration against a real Postgres database (only matters if the live server uses Postgres).

## 6. Engine: client can crash while connecting to a dual-stack host name

Found by the overnight round simulation (run `20261222-073816-full-c12`, details in `B:\SS14\gs-sim-runs\CRASHLOG.md`).
One headless client out of about 45 launches died with `InvalidOperationException: Collection was modified` in
`NetManager.ProcessPackets`. When the server address is a host name with both an IPv6 and an IPv4 address (the
simulation used `localhost`), the engine starts the second connection attempt from a background thread 25 ms after
the first and adds it to a list the main thread is reading. This is unmodified upstream engine code (RobustToolbox
v299.2.1), in every build configuration, so a player can hit it too; it is rare and only costs that player a
restart of the client. Nothing in the game source was changed; the simulation now connects to `127.0.0.1`.

- **Recommended:** leave the engine alone and report it upstream (space-wizards/RobustToolbox); pick the fix up
  with the next engine update. Carrying our own engine patch means maintaining an engine fork.
- **Alternative:** patch it in our own engine fork now (a few lines: queue the new peer and add it on the main
  thread at the start of `ProcessPackets`).
- **Workaround available today, no code:** setting the client CVar `net.happy_eyeballs_delay` high (for example 5)
  makes the second attempt start only if the first has not answered in that time. Not tested tonight.

### 6.1 Built: the client setting workaround (2026-12-22)

The owner chose the workaround. What was built, and what it does and does not do:

- **Setting:** `net.happy_eyeballs_delay` (engine CVar `CVars.NetHappyEyeballsDelay`, a number of **seconds**,
  client only, engine default `0.025`). The GraveShift client now ships the default **5** seconds
  (`Content.Goobstation.Client/_GraveShift/Network/ClientNetworkDefaults.cs`, applied from the Goob client entry
  point). It is a default only: a value a player sets in their config file, on the command line
  (`--cvar net.happy_eyeballs_delay=...`) or in the console still wins. The server is not affected.
- **How the engine uses it** (read in `NetManager.ClientConnect.cs` and `HappyEyeballsHttp.cs`, engine not
  changed): the client connects to the first address of the host name (IPv6 when the name has one). Only if that
  attempt has neither connected nor failed after the delay does it also start the second attempt (IPv4), and it
  starts it from a background thread; that start is the faulty step (it adds to the list the main thread reads in
  `ProcessPackets`). If the first attempt fails earlier, the second attempt is started at once, also from a
  background thread.
- **What 5 seconds achieves:** a player whose first address works connects well inside 5 seconds, so the second
  attempt is never started and the faulty step is never reached. With 25 ms it was reached on every connect to a
  host name with both kinds of address that took longer than 25 ms, which over the internet is the usual case. The race is **narrowed, not closed**: a player whose first address is
  dead or slow still gets the second attempt from a background thread, with the same small chance of the crash as
  before.
- **The price:** a player whose IPv6 route is dead (the address exists but nothing answers) now waits 5 seconds
  before IPv4 is tried, on every connect, instead of 25 ms. A player without any IPv6, and anyone connecting to a
  plain IP address or to a host name with only one kind of address, is not affected at all.
- **Why 5 and not less or more:** the first attempt resends its opening packet after 3 seconds
  (`net.handshake_interval`), so 5 seconds lets one lost packet be repeated and answered before IPv4 is brought in;
  the first attempt gives up on its own after 15 seconds (5 tries), so 5 seconds still leaves IPv4 as a real
  fallback and not as something that only starts when all is lost. Under 3 seconds a single lost packet would
  already start the second attempt; much above 5 only lengthens the wait of players with dead IPv6.
- **Test:** `ClientNetworkDefaultsTest` (a started client has 5, a value set by the player wins, the server has no
  such setting, and the test fails if the engine's own default ever changes, as a reminder to look again).
- **The engine fault itself remains.** It should still be reported upstream; the report text is below.

**Upstream bug report (for space-wizards/RobustToolbox, ready to post):**

> **Title:** Client can crash with "Collection was modified" in NetManager.ProcessPackets while connecting to a
> dual-stack host name
>
> **Version:** RobustToolbox v299.2.1 (unmodified), Windows, seen in a Debug build; the code path is the same in
> Release.
>
> **What happens:** Rarely (once in about 45 client launches in our test runs), a client connecting to a host name
> that resolves to both an IPv6 and an IPv4 address dies with:
>
> ```
> System.InvalidOperationException: Collection was modified; enumeration operation may not execute.
>    at System.Collections.Generic.List`1.Enumerator.MoveNext()
>    at Robust.Shared.Network.NetManager.ProcessPackets()   NetManager.cs:644
>    at Robust.Client.GameController.Input(FrameEventArgs)  GameController.cs:579
>    at Robust.Shared.Timing.GameLoop.Run()                 GameLoop.cs:195
> ```
>
> Last log lines: `First attempt IP address is ::1, second attempt 127.0.0.1`, then
> `"[::1]:1312": Status changed to InitiatedConnect`. The host name was `localhost`.
>
> **Cause:** `NetManager.CCHappyEyeballs` passes `AttemptConnection` to `HappyEyeballsHttp.ParallelTask`.
> `ParallelTask` awaits `Task.WhenAny(whenAnyDone, timeoutTask).ConfigureAwait(false)`, so after
> `net.happy_eyeballs_delay` (25 ms), or after the first attempt faults, the loop continues on a thread-pool thread
> and calls the task builder there. `AttemptConnection` then runs `_netPeers.Add(peerData)`
> (NetManager.ClientConnect.cs, in `CCHappyEyeballs`) on that thread, while the main thread may be inside
> `foreach (var peer in _netPeers)` in `ProcessPackets`. `_netPeers` is a plain `List<NetPeerData>`.
>
> **To reproduce:** connect clients repeatedly to a host name with both address families (for example `localhost`
> with a server listening on both); it needs the second attempt to start, which with the 25 ms default is the
> usual case. Raising `net.happy_eyeballs_delay` makes it much rarer because the second attempt is then seldom
> started, which supports the diagnosis.
>
> **Suggested fix:** do not touch `_netPeers` off the main thread: either build the task with the main thread's
> synchronization context (drop `ConfigureAwait(false)` for the path that calls `taskBuilder`, or post the builder
> call back to the main thread), or have `AttemptConnection` put the new peer in a concurrent queue that
> `ProcessPackets` drains into `_netPeers` before it enumerates.

## Owner answers, 2026-12-22 (morning)

Items 1 to 4 and 6 of this file are answered; item 5 still needs the owner's play-test.

| Item | Answer |
|---|---|
| 1, default 2 (round-end listing) | Merits public, demerits private (as built) |
| 1, default 5 (demerit life) | 30 days (as built) |
| 1, default 6 (standing floor) | -3 (as built) |
| 1, default 13 (round delay) | 10 minutes (as built) |
| 1, default 18 (exam retry) | 30 minutes (as built) |
| 1, default 20 (exam in the lobby) | **Change:** add a Service Record button to the lobby |
| 1, default 23 (audit rate) | As built |
| 1, default 27 (audit verdict) | **Change:** only the department head receives the merit or demerit |
| 1, the other 20 defaults | Accepted as built |
| 2, exam wording | Ship as written |
| 3, DNA time stamps | Keep for all sources |
| 4, committing | Play-test first on `test/overnight-recommended`; merge and push afterwards |
| 6, engine connect crash | **Change:** ship the client setting workaround (`net.happy_eyeballs_delay`); no engine patch |

To build: the lobby button, the head-only audit verdict, the client setting default.

## Built after the owner's answers (2026-12-22)

The three changes of the table above are built on `test/overnight-recommended` (uncommitted until the checks and the
play-test are through). The judgement calls made while building them, for the owner to confirm or veto:

**Lobby button (item 1, default 20)**

- The button is labelled "Service Record" and sits in the header row of the lobby's right-hand panel, before
  "Links". It runs the `merits` console command, so there is one code path; the command stays.
- It was put in the header and not under "Observe", because the block with the Ready and Observe buttons is moved
  into the character editor while that is open, and its height is tight there.
- The locked job's tooltip now reads "Pass the command exam first (Service Record button in the lobby, or console
  command: merits)." The guidebook page names the button too.
- Not looked at in a running game: whether the header row is too crowded at narrow window widths. The server name
  is the part that gives way (it clips).

**Audit verdict to the head only (item 1, default 27)**

- "The head" is the job that the rules already name as head of a department for recording entries: Chief Engineer,
  Chief Medical Officer, Research Director, Head of Security, Quartermaster, and the Head of Personnel for Service.
- **No head in the round:** the verdict is still given and announced, nothing is recorded, and the announcement
  says so. Nobody stands in: not an acting head, not the Captain, not the crew.
- **Head dead, gone or ghosted:** still gets the entry. Leaving the round is not a way out of a reprimand.
- **Head joined less than 10 minutes before the verdict, or was turned into a cyborg:** gets nothing, and the
  announcement reads as for no head. (Both rules existed before and were kept.)
- **Two players held the head's job in one round** (one left, another was hired): each gets the entry.
- **Acting heads** (an ID upgraded in the round) do not count: the job a player joined as decides, as everywhere
  in the Service Record.
- **Captain and Command:** Command is not an audited department and the Captain is head of none of the audited
  ones, so the Captain never gets an audit entry. Civilian is not audited either.
- **A department without a head can still be drawn** for an audit (the draw only asks for 3 living crew). Its
  verdict is then an announcement and nothing more. Alternative if the owner prefers: only draw departments that
  have a head. Left as it is because it is the behaviour the owner was shown as the recommendation.
- The announcements now say where the entry goes ("A merit goes on the service record of the department's head."),
  so the crew are not left thinking they were each commended or reprimanded.

**Client connection setting (item 6):** see 6.1 above: 5 seconds, and the engine fault itself remains.

**Test for the round-restart crash fix** (`ESForcedFacingSystem`, found overnight): added
(`ForcedFacingDeletionTest`). See `Docs/upstream-sync-review.md` for what it can and cannot show.

## Owner answers, 2026-12-22 (later): limits per person, viewing records, reassignment

Owner request: limits should be per person per round instead of a budget per giver ("if the entire team does a good
job, you give the best 3 merits, and everyone else 1, and if someone just sat at the bar the whole shift they get a
few demerits"), and authorities should be able to look at other people's records in the PDA app.

| Question | Answer |
|---|---|
| Who may open another crew member's record in the PDA app | Authorities only: heads their own department; Captain, Head of Personnel and Station AI everyone |
| Giver budgets per round | Removed |
| Merit limit | 3 per person per round, separate for each giver |
| Demerit limit | 3 per person per round, separate for each giver |
| One entry per giver per receiver per round | Removed (a giver may give one person up to 3 of each) |
| Shared receiver cap of 3 per round from all givers | Removed (replaced by the per-giver limit) |
| 7-day limit for the same giver and receiver | Removed |
| Station AI | Same limits as everyone (replaces the earlier small budget, D6) |
| Moving someone to another department | Both: a job change at the ID card console moves them, and Head of Personnel, Captain and AI get an Assign department control in the app |
| Entries after a move | Count toward the new department; earlier entries stay where they were |

This replaces answer D4 (budgets) and D6 (AI budget) above. Not asked, kept as built unless the owner says otherwise:
the rule that a merit cannot be given to someone who gave the giver a merit in the last 72 hours.

### Built so far: server, shared code, data and tests (2026-12-22)

The window in the PDA and the lobby is the next step and is not built: the client only compiles against the new
messages (the Record entry form sends an amount of 1 and shows the new limit line). Everything below is decided
and enforced by the server.

- Limits: 3 merit points and 3 demerit points per giver, per person, per round, in one entry or several. An entry
  is worth 1 to 3 and is one stored row. Budgets, the one-entry rule, the shared cap of 3 and the 7-day pair limits
  are gone, with their settings and texts. The Station AI has the same limits as everyone.
- Records of others: an authority opens the record of anyone they may record an entry for, and nobody else. A
  department head is shown their own department's entries and standing only; Captain, Head of Personnel and AI the
  whole record. Not shown to others: lapsed demerits, voided and struck entries, exam results, and the name and
  note on an administrative entry.
- Reassignment: a job change at the ID card console moves the owner of the card (two marked edits in the official
  console code), and Head of Personnel, Captain and AI can assign a crew member to a department or back. Entries
  from then on count toward the new department; earlier ones stay. Heads, Captain and AI are never moved.
- Admins: alerts (9 merit points from one giver to one account in 7 days, 9 demerit points by one giver in a round,
  9 merit points received by one account in a round, the third move of one person, 6 moves by one player), the
  commands `merits_given <player> [days]` and `merits_pairs [days] [min]`, the round's numbers in `merits_stats`,
  and the true sum in `merits_show` where it is below what the standing reads.

Judgement calls made while building (say so if any should be different):

1. A head waits 10 minutes (the existing `min_round_minutes`) before recording for someone just moved into the
   department; Captain, Head of Personnel and AI do not. See Q6. **(Removed by the owner on 2026-12-22: there is
   no wait now. See "Owner answers to the seven questions" at the end of this section.)**
2. A console move tells the moved person that their ID was reassigned and names nobody (a stolen ID must not
   unmask its user); a move with the Assign control names the assigner. The heads of the department left and the
   department joined each get one line.
3. A card whose station record is gone carries no job, so the first write to it at the console moves nobody (the
   console's window sends its default job with every save, a rename included); the next job change does.
4. Only the card a character spawned with moves its owner. A job title typed by hand moves nobody.
5. Of two characters of one account in a round only the newest can be opened, so that two roster lines never show
   the same history.
6. A person is not told that their record was opened; admins see the number of views per round in `merits_stats`.
7. `merits_given` covers 30 days unless a number of days is given; `merits_pairs` 30 days and 6 points.

### Open questions (each built at the default named, each one switch)

**Answered 2026-12-22:** Q1 keep, Q2 display only, Q3 yes (the default of `graveshift.merits.console_demotes` is
now on), Q6 remove the wait (the default of `graveshift.merits.moved_in_wait` is now off); Q4, Q5 and Q7 were not
asked and stay as built. See "Owner answers to the seven questions" at the end of this section. The table below
is kept as it was while the questions were open; its "Built default" column is out of date for Q3 and Q6.

| | Question | Built default | Where to change it |
|---|---|---|---|
| Q1 | Raise the job thresholds (3 / 5 / 8 / 12) now that 3 per giver per person is possible? | Unchanged | The `standing:` numbers of the gate lines in `Resources/Prototypes/_GraveShift/Merits/rules.yml` |
| Q2 | Should -3 be a real floor (refuse a demerit that would take the sum below it)? | No; the sum keeps falling, admins see it in `merits_show` | `graveshift.merits.hard_floor` (true: refused with "Their standing in ... is already as low as the record goes.") |
| Q3 | Should a head whose own card is rewritten at the console lose the right to record and to open records? | No; the job joined as decides | `graveshift.merits.console_demotes` |
| Q4 | Can Captain, Head of Personnel and AI open people who cannot receive entries (Captain, AI, cyborgs)? | No; openable means can receive | The one marked condition in `MeritSystem.Viewing.cs`, `CanView` (this one is more than a switch: such a record has no department) |
| Q5 | Heads, Captain and AI are never moved. Right? | Never moved | `IsMovable` in `MeritSystem.Reassignment.cs` |
| Q6 | Keep the 10-minute wait for heads after a move into their department? | On | `graveshift.merits.moved_in_wait` |
| Q7 | What an authority may read of another record (reason, note, giver's character name; not lapsed, voided, struck, exam, admin names and notes) | As listed | `ViewableRows` in `MeritSystem.Viewing.cs` |

### Built: the Crew records window, the guidebook and the design document (2026-12-22)

This finishes the build of the three owner answers above ("Built so far" was written when only the server side
existed; its first paragraph, which says the window is not built, is out of date). Uncommitted on
`test/overnight-recommended`, like the rest.

What players now have in the Service Record (PDA program, the lobby button and the `merits` command share it):

- **Crew records tab** (it was "Issue"): one column that scrolls. Top to bottom: the limit line ("Per crew member,
  each shift: up to 3 merits and 3 demerits from you."), the crew list, the picked person's record, "Given by you
  this shift: 1 of 3 merits, 0 of 3 demerits.", the form (Merit or Demerit, amount, reason, note, "Record it"), the
  Assign department control, and the answer line.
- **No budgets anywhere.** A name on the list gets the tail "+2 / -0" once this giver has given them something, and
  "moved from Engineering" when they were reassigned.
- **Amount:** one button per point up to the limit (1, 2, 3). Those above what is left for the picked person are
  greyed out; 1 is picked to begin with and again after each entry and each new name. With nothing left "Record
  it" is greyed out and a line says "You have given them all 3 merits this shift."
- **The picked person's record** opens above the form when a name is picked: "Fetching the record...", then their
  department, "Command exam: passed" when it is, standing, progress toward the jobs that need standing, and the
  history. A department head is told "Showing Engineering only." and sees no total and only that department's
  gates. After the giver's own entry, and after a move, the record is fetched again without a click. It is cleared
  the moment the person leaves the list (moved out of the department, round over), when the name is let go, and
  when the window closes.
- **Assign department** (Head of Personnel, Captain, AI): a drop-down with "Back to (their own department)" first
  when the person is assigned elsewhere, then the other departments, and the button "Assign". It is not offered
  for a picked head. The answer ("(name) now counts toward Medical.", or why not) appears in the answer line.
- **My record** gets a first line "Entries this shift count toward: Medical (moved from Engineering)" when the
  player has a department this round.
- **Station AI:** nothing separate. Its action button opens the same window, so it has the list, the records and
  the Assign control.

Small choices made while building the window (say so if any should be different):

1. The amount goes back to 1 after every entry and every newly picked name.
2. The Assign control offers the person's own department only as "Back to ...", never a second time in the list.
3. The record panel shows "Command exam: passed" only when it is; it never says "not passed" (an authority is not
   shown exam failures).
4. A department head's panel has no "Total" line: they are shown one department, and a total of one would mislead.
5. When two service record windows are open at once (the PDA program and the `merits` window) they share one open
   record: picking a name in one makes the other let go of its own.
6. A closed window lets go of the picked name; reopening starts with nobody picked.
7. The answer line is now a wrapping text line, because the new answers are long and a PDA is narrow.
8. One new text: `merits-view-exam-passed` ("Command exam: passed").

Not looked at in a running game (no live or simulated-client testing, as instructed): how the Crew records tab
looks at a PDA's width and how tall it gets, and pressing the amount buttons, "Record it" and "Assign" by hand.
The tests send what those buttons send. A deleted setting left in a live server's config was not tried.

Checks: Release build of the whole solution 0 errors; YAML linter "No errors found"; merit tests
(`test =~ Merit`) 174 of 174 passed in 20 m 23 s; the other GraveShift tests (`test =~ GraveShift and
test !~ Merit`) 57 of 57 passed. The merit tests now run a little over the test project's 20-minute limit for one
run (`PoolManagerTestEventHandler`): two earlier runs were cut off there (6 and 13 tests failed in set-up with
"Pool manager has not been initialized", none on an assertion), and the passing run was made with the existing
switch `GRAVESHIFT_TEST_TIME_LIMIT_MINUTES=60`. Run the merit tests with that variable set, or in two parts.
The full integration suite was not run.

### The seven open questions: recommendation and what is built now

**Answered 2026-12-22**, see "Owner answers to the seven questions" at the end of this section. The table is kept
as it was put to the owner; its "Built now" column is out of date for Q3 (now on) and Q6 (now off).

Each is built at the default in the fourth column and can be changed in the place named in the fifth. Nothing
waits for the answers.

| | Question | Recommendation | Built now (the default) | Where to change it |
|---|---|---|---|---|
| Q1 | **Job thresholds.** 3 (senior jobs), 5 (heads), 8 (Head of Personnel) and 12 (Captain) were set for about one merit every other round. With 3 per giver per person a liked regular reaches a senior job in one round, a head job in two, and Captain in one round if four givers agree. Raise them? | Keep them for the play-test, look at `merits_stats` and `merits_pairs` after two weeks, and if the gates mean too little double them (6 / 10 / 16 / 24) | Unchanged: 3 / 5 / 8 / 12 | The `standing:` number on each gate line of `Resources/Prototypes/_GraveShift/Merits/rules.yml` (the test `MeritRulesPrototypeTest.DefaultsMatchOwnerDecisions` pins them and changes with them) |
| Q2 | **Should the floor of -3 be real?** Today -3 is only how the number reads; the sum underneath keeps falling. With up to 3 demerits per giver per round one giver can bury a player (ten rounds are -30), who then reads -3 for a month whatever they earn. | Make it real when a demerit is recorded: refuse a demerit that would take that department's sum below -3, with "Their standing in (department) is already as low as the record goes." No change to stored data | Off: arithmetic unchanged. Admins see the true sum in `merits_show` and get an alert at 9 demerit points from one giver in a round | Setting `graveshift.merits.hard_floor` (true = the recommendation; as built it only judges receivers who are connected) |
| Q3 | **Should a head who is demoted at the ID card console lose the right to record entries and open records?** Today authority follows the job a player joined as, so a fired head whose ID was taken can still give -3 to every member of the department and read their records until the round ends. | Yes: the console can take authority away but never grant it (a head whose own spawn card is rewritten to another job stops being an authority until it is written back) | No change: the joined job decides | Setting `graveshift.merits.console_demotes` (true = the recommendation; can be flipped during a round) |
| Q4 | **"Captain, Head of Personnel and AI for everyone": does that include people who cannot receive entries?** As built they open everyone who can receive, the six heads included. Nobody can open the Captain's, the AI's or a cyborg's record in the app. | Keep it that way (those records get no entries in a round; admins have `merits_show`) | Openable = can receive | The one commented condition in `CanView`, `Content.Goobstation.Server/_GraveShift/Merits/MeritSystem.Viewing.cs`. Not a minutes change: such a person has no department in the record, so widening it needs one |
| Q5 | **Heads, Captain and AI are never moved**, by the console or the Assign control: a Chief Engineer whose card is rewritten to Medical Doctor stays the head of Engineering in the Service Record. Right? | Yes, together with Q3 (a demoted head then loses authority but is still not turned into an ordinary member of another department) | Never moved. The Assign control is not offered for them | `IsMovable` in `MeritSystem.Reassignment.cs` (one condition for both paths); the window follows through `MeritClientSystem.IsAuthorityJob` |
| Q6 | **The 10-minute wait.** A department head cannot record an entry for someone moved into their department less than 10 minutes ago (Captain, Head of Personnel and AI can). Nobody asked for it; it stops a friend being walked through several departments to collect 3 merits from each head. | Keep it | On, 10 minutes (the existing `graveshift.merits.min_round_minutes`) | Setting `graveshift.merits.moved_in_wait` (false = no wait) |
| Q7 | **What an authority may read.** The reason, the note and the name of whoever recorded each entry; not lapsed demerits, not entries an admin voided, not exam failures. A department head sees only their own department's entries and standing of a crew member; Captain, Head of Personnel and AI the whole record. The person is not told their record was opened. | As designed | As designed | `ViewableRows` in `MeritSystem.Viewing.cs`, the single place that hides rows and blanks admin names and notes; the head's department filter is there too |

### Fixes after the independent review (2026-12-22, later still)

Reviewers read the build above and reported twelve points (one of them twice). What changed for players and
admins:

1. **Who is told of a move.** "You were assigned to ..." and "Your ID card was reassigned ..." now reach only a
   player who is that character at that moment. Before, a player who had come back as someone else (or sat in the
   lobby, or played a ghost role) was told about a character they no longer play. A head who makes a transfer at
   the ID card console is now told "X was moved from A to B" like the other head; only the assigner in the app is
   skipped, because the window answers them.
2. **Event jobs at the ID card console.** Security Clown, Party Maker and Command Maid are not in the console's
   job list, so the console shows "Passenger" for their cards and sends it with every save, a rename included.
   Such a save moved the person to Civilian. Now it moves nobody (one low admin log line); a second, deliberate
   job change does, and the Assign control always works.
3. **`merits_void` on a voided entry of the running round** makes it open again instead of filing it at once, so
   it counts at round end like every other entry. The command now answers "Entry N is restored." Entries of
   earlier rounds and administrative grants are filed at once, as before.
4. **Admin numbers.** The round's settle line in the admin log counts ordinary entries only, as `merits_stats`
   does, and names audit verdicts apart. An entry that could not be stored no longer counts its receiver in the
   giver's "to k people".
5. **A kind switched off** (`per_receiver_merits` or `per_receiver_demerits` set to 0): the form hides the Amount
   row and says "Recording merits is switched off on this server." It said "You have given them all 0 merits this
   shift." One new text, `merits-issue-off`.
6. **The design document** no longer describes the removed pair limits and budgets as current (2.3, 2.8, 2.17),
   and the stale copies of the locale file and guidebook page in it were removed; a new 11.4 lists these fixes.

Left as built, with the reason:

- **The Assign control needs an authority.** The specification says a job in `assigners` is enough. As built the
  job must also be a head's or a station-wide job, and the control travels in the authority's state. With the
  shipped rules all three assigners are station-wide (a test pins it), so nothing differs today. If a job is ever
  added to `assigners` alone it gets nothing; add it to `stationWide` or `heads` too. Say so if a job should be
  able to assign without being able to record or read.

**One thing for the owner to decide (not changed):** the merit tests alone now take about 21 and a half minutes
(178 tests), and the test project stops every run after 20 minutes (`PoolManagerTestEventHandler`; the tests after
that point fail in set-up with "Pool manager has not been initialized"). The checks in `CLAUDE.md` therefore only
pass in one go with `GRAVESHIFT_TEST_TIME_LIMIT_MINUTES=60` set, or in parts. Two ways out: raise the default
limit in that file (one number), or write the variable into the check commands in `CLAUDE.md`. Neither was done
here; no test was dropped or shortened.

Checks after these fixes: Release build of the whole solution 0 errors; YAML linter "No errors found in 74279
ms."; merit tests (`test =~ Merit`, with `GRAVESHIFT_TEST_TIME_LIMIT_MINUTES=60`) 178 of 178 passed in 21 m 26 s;
the other GraveShift tests (`test =~ GraveShift and test !~ Merit`) 57 of 57 passed in 40 s. New tests:
`MeritAssignTest.HiddenJobIsNotMovedByARename`, `MeritAssignTest.MoveNoticeFollowsTheCharacter`,
`MeritIssueTest.RestoredEntryWaitsForRoundEnd`, `MeritIssueTest.FailedStoreGivesThePersonBack`; added assertions
in `MeritAuditTest.CommendWritesRowForHeadOnly` and `MeritClientTest.PickingANameShowsTheirRecord`. The full
integration suite was not run, and nothing was tried in a running game.

### Owner answers to the seven questions (2026-12-22), and what was built for them

| | Question | Owner's answer | Shipped now | Where to change it |
|---|---|---|---|---|
| Q1 | Raise the job thresholds (3 / 5 / 8 / 12)? | Keep 3 / 5 / 8 / 12 | Unchanged | The `standing:` numbers of the gate lines in `Resources/Prototypes/_GraveShift/Merits/rules.yml` |
| Q2 | Should -3 be a real floor? | Display only | Off: the sum keeps falling, the standing reads -3 | `graveshift.merits.hard_floor` |
| Q3 | Should a head demoted at the ID card console lose the right to record and to open records? | **Yes.** They lose the right to record entries, to open records and to assign. The console can take authority away but never grant it. Writing the card back to the head job restores it | **On** (it was off) | `graveshift.merits.console_demotes` (false: the job joined as decides, whatever the card says) |
| Q4 | Can Captain, Head of Personnel and AI open people who cannot receive entries? | Not asked | As built: openable means can receive | `CanView` in `MeritSystem.Viewing.cs` |
| Q5 | Heads, Captain and AI are never moved? | Not asked | As built: never moved | `IsMovable` in `MeritSystem.Reassignment.cs` |
| Q6 | Keep the 10-minute wait for heads after a move into their department? | **No, remove it** | **Off** (it was on): the new head records at once | `graveshift.merits.moved_in_wait` (true: the wait is back, `min_round_minutes` long) |
| Q7 | What an authority may read of another record | Not asked | As built | `ViewableRows` in `MeritSystem.Viewing.cs` |

Nothing is open with the owner about these seven any more. Both settings are still settings; only the defaults
changed, and the other side of each is still tested.

What players get from Q3:

- A department head, Head of Personnel or Captain whose **own** card (the one they joined with) is written to
  another job at the ID card console can no longer record entries, open crew records or assign departments. The
  Crew records tab leaves their Service Record at once, and a record they had open closes.
- They are told in chat: "Your ID card was written to another job at the ID card console. Until it is written
  back to Chief Engineer, you cannot record service record entries or open crew records." A Head of Personnel
  or Captain reads "..., open crew records or assign departments." The line names nobody, like the other
  console notice.
- They are not moved: their department, their own record and what others may record for them stay.
- Only writing that same card back to the job they joined as gives it all back ("Your ID card was written back to
  Chief Engineer. You can record service record entries and open crew records again."; for a Head of Personnel
  or Captain "..., open crew records and assign departments again."). A card written to
  another head's job gives nothing, to them or to anyone: the console never grants authority.
- Taking a head's ID away without rewriting it changes nothing. The station AI has no ID card and cannot be
  demoted this way.
- Admins get one admin log line for the demotion and one for the write-back.

What players get from Q6: the head of the department someone was just moved into can record for them at once.
The 10-minute rule for a new arrival ("That crew member joined too recently.") is a different rule and stays.

Judgement calls made while building these two answers (say so if any should be different):

1. **The demoted head is told in chat** (two new texts, `merits-demote-notice` and `merits-demote-restored`).
   Nobody asked for the line; without it the only sign was a tab that disappeared.
2. **Another head's job does not restore.** "Writing the card back to the head job" was read as the job the
   person joined as. A Chief Engineer whose card goes to Medical Doctor and then to Chief Medical Officer is
   still demoted and is not the head of Medical.
3. **A department audit still answers to the head who joined as one, demoted or not**, as it does for a head who
   has died or left. Not asked, not changed.
4. **A demoted head can be given entries by another head of their own department**, should there be one, as well
   as by the Captain, Head of Personnel and AI. It follows from "no authority"; with one head per department it
   changes nothing in practice.
5. **Flipping `console_demotes` during a round tells nobody in chat**; the windows update.
6. With the wait gone, walking a friend through several departments to collect 3 merits from each head is
   limited only by each head taking part, the admin log line of every move, and the two move alerts.

Was the Q3 path complete before? Yes for the rules: recording, opening records, assigning, the state sent to the
client and the write-back were all behind one check and were already built behind the switch. Added now: the two
chat lines, the two admin log lines, and the tests of the default settings.

Guidebook ("Service Record"): the sentence "A head waits ten minutes before recording an entry for someone who
just joined their department." is gone; in its place "The head of your new department can record entries for you
as soon as you are moved." The sentence "An ID card says nothing here." became "No ID card makes anyone a head:
a card written to a head's job, or a head's card in someone else's hands, gives no right to record entries." A
new section "Demotion" says what is listed above.

Tests: four new ones at the default settings (`MeritAssignTest.DemotedHeadLosesAuthorityUntilWrittenBack`,
`MeritAssignTest.DemotedAssignerCannotAssignUntilWrittenBack`, `MeritAssignTest.HeadRecordsForNewlyMovedAtOnce`,
`MeritClientTest.DemotedHeadLosesCrewRecords`). Three tests that assumed the old defaults now set the setting
themselves and keep every assertion (`HeadsAreNeverMoved`, `ConsoleDemotesSwitch`, `MovedInWaitForHeads`), so
both sides of both switches stay covered. No test was removed, skipped or weakened.

Checks: Release build of the whole solution 0 errors; YAML linter "No errors found in 75499 ms."; merit tests
(`test =~ Merit`, with `GRAVESHIFT_TEST_TIME_LIMIT_MINUTES=60`) 182 of 182 passed in 21 m 26 s (178 before, four
new). The other GraveShift tests and the full integration suite were not run for this change, and nothing was
tried in a running game.

### After the review of the two answers (2026-12-22): two questions for the owner

Fixed without a question: a demoted head whose station record went missing afterwards (Clerical Error event,
cryostorage, admin erase) is now restored by the write-back like anyone else; the chat lines name "assign
departments" only to a Head of Personnel or Captain, and the restore line says the same as the demotion line.

Built at the side that changes least, and open:

| # | Question | Built now |
|---|---|---|
| R1 | A head's card whose station record is gone is written to **Passenger** at the ID card console. The console's window sends Passenger with every save of such a card, a rename included, so the server cannot tell a demotion from a rename. Should it demote? | No. Nobody loses anything, the admins get one Medium log line, and writing any other job demotes. A job other than Passenger written to such a card demotes at once |
| R2 | A crew member whose brain is built into an AI core gets the Station AI job from the game, and with it the AI's rights here (records for anyone, opens any record, assigns), although they did not join as the AI. Should they? | Yes, as before this change (not touched). If yes stays, their old ID card should stop counting, so that it cannot demote the AI at the console |

Checks: Release build of the whole solution 0 errors; YAML linter "No errors found in 74769 ms."; merit tests
(`test =~ Merit`, with `GRAVESHIFT_TEST_TIME_LIMIT_MINUTES=60`) 184 of 184 passed in 21 m 57 s (182 before, two new). The other
GraveShift tests and the full integration suite were not run for this change, and nothing was tried in a running
game.
