# Owner decisions, 2026-12-22 (binding; they override any different default in the design files)

## Hardsuit injector
- D1 suits: Medical, security and command suits (design's recommended set).
- D2 special suits: response teams AND Syndicate suits get it.
- D3 start loaded: medical-type and special-forces suits start with an adrenaline cartridge; others empty.
- D4 recycle: 60 seconds.
- D5 any autoinjector cartridge fits (sabotage allowed, admin-logged).
- D6 supply: add 4 adrenaline cartridges to the NanoMed Plus inventory; no cargo crate.
- D7 rescue reload: fires when at least 10 seconds have passed since the suit's last shot.

## Station goal event
- frequency: every round (schedulers may roll it; safety net fires it otherwise). Never more than once per round.
- timing: middle (from minute 15; safety net at a random minute between 25 and 45).
- min crew: 5 players.
- tracking: tracked by the game. reward: 15000 credits.
- visibility: announce to everyone; paper at the Captain's fax (fallback to another station fax).
- difficulty: moderate (targets as designed, one scaling setting).

## Document printer
- D1 supply: everywhere from the start (HoP locker flat-pack, board printable at round start, 1500 cargo crate).
- D2 access: anyone may print any form.
- D3 printed wording is locked (only blanks, tick boxes, signatures, stamps change).
- D4 both joke forms included.
- D5 date: shift number, station clock, real date plus 1000 years.
- D6 house style: Last Light with roster touches.
- D7 look: recoloured (amber-tinted) fax machine sprite.

## Merits and demerits ("Service Record"), 2026-12-22
- D1 hours: merits only. The seven command jobs drop their hour requirements (`game.role_timer_override = GraveShiftMeritHeads`).
- D2 job lock: on from day one (`graveshift.merits.gate` true). A gated job stays open while fewer than 3 players qualify.
- D3 thresholds: command at 5 / 8 / 12, plus Warden, Atmospheric Technician, Chemist and Salvage Specialist at 3 in their own department.
- D4 budgets: standard (heads 3 merits and 2 demerits; Captain and Head of Personnel 4 and 2; at most 3 of each received per round; same giver to same player within 7 days: 2 merits, 1 demerit).
- D5 minimum crew: 5 living crew.
- D6 Station AI: yes, small budget (1 merit and 1 demerit per round).
- D7 antagonist rounds: everything counts (nothing is struck).
- D8 extras: build both the command exam (module C) and the department audit (module B; needs its short design pass first).
- Not yet answered: the 28 "things players will notice" defaults in section 9.1 of the design (it grew from 15 with the two extras). Built with the design's defaults until answered. Two of them came up in review and want a decision:
  - Department inspector and the bridge: built WITHOUT Command access (department doors and maintenance only), because that access also works the communications console and the teleporter console. Say so if the inspector should be able to enter the bridge.
  - Command exam and modified clients: built as an open-book, honour-system check; a modified game client can read off the right answers. Say so if it must resist that (a design change: answers kept on the server).

## Merits defaults and overnight items, answered 2026-12-22

Item numbers refer to `Docs/pending-decisions.md`.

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

## Merits: limits per person, viewing records, reassignment (2026-12-22)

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

## Merits: the seven questions about limits, records and reassignment, answered 2026-12-22

The questions are listed in full in `Docs/pending-decisions.md` ("The seven open questions") and in section 11.3
of `Docs/Designs/merits-demerits-final.md`. The owner answered four; three were not asked.

| | Question | Answer |
|---|---|---|
| Q1 | Raise the job thresholds? | **Keep** 3 (senior jobs) / 5 (heads) / 8 (Head of Personnel) / 12 (Captain) |
| Q2 | Should the floor of -3 be real? | **Display only.** The standing reads no lower than -3; the sum underneath keeps falling. `graveshift.merits.hard_floor` stays off |
| Q3 | Should a head demoted at the ID card console lose authority? | **Change: yes.** A head demoted at the ID card console loses the right to record entries and to open records (and to assign). The console can take authority away but never grant it. Writing the card back to the head job restores it. `graveshift.merits.console_demotes` is on by default |
| Q4 | Can the Captain, Head of Personnel and AI open people who cannot receive entries? | Not asked; stays as built (no) |
| Q5 | Are heads, the Captain and the AI never moved? | Not asked; stays as built (never moved) |
| Q6 | Keep the 10-minute wait for a department head after someone is moved into their department? | **Change: remove it.** `graveshift.merits.moved_in_wait` is off by default |
| Q7 | What an authority may read of another record | Not asked; stays as built |

Both settings remain settings. The defaults are the owner's answers; `MeritRulesPrototypeTest.DefaultsMatchOwnerDecisions`
pins them. Built the same day; see `Docs/pending-decisions.md` and `Docs/upstream-sync-review.md`.

## Standing points rebuild: owner answers (2026-12-22)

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

Earlier the same day: use the wiki's numbers; points gate only the command jobs plus Warden, Atmospheric Technician, Chemist and Salvage Specialist (and now the AI); existing jobs only; drop the command exam; keep the ghost-role inspector, restyled as a CentCom representative, with an audit console.

17. THE EXAM IS KEPT (owner, later on 2026-12-22; this overrides every part of this document that says the exam is removed, including section 1 "Deleted: the exam, completely", build stage 1 and the test deletions). It works as the behaviour file describes: it is needed for Captain, Head of Personnel, the five department heads and the station AI (not for Warden, Atmospheric Technician, Chemist or Salvage Specialist); it is offered in the Service Record once the player has the points for at least one of those jobs; one pass covers all of them and is never retaken; the existing question pool, 10 questions with 8 to pass, and the 30-minute retry stay. In a round where a seat is open to everyone because no ready player qualifies, neither points nor the exam are needed. A pass or fail must be stored in the new storage, since the old entry table that held exam rows is dropped. The authority powers of a head do not depend on the exam separately: whoever holds the seat under the rank rules has them.

## Standing points: owner answers (2026-12-23)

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

## Standing points: further owner answers (2026-12-23)

1. The limit of one author on one receiver within 48 hours counts what was ASKED for, not what the change moved
   after the counter limits or a later recount. As built, an overturned change keeps counting; an undone or voided one
   is not counted (open question S18 in `Docs/pending-decisions.md`).
2. An antagonist who writes a job onto their own ID card at the console changes the card (title, icon, access)
   only: the station record and the Service Record keep the old job and department, nothing else happens to them,
   and an admin log line says so. Everyone else, and an antagonist writing another card, is as before.
3. When more qualified ready players count for a gated job than it has round-start seats, the extra ones count for
   their next gated job, so that job stays reserved for a runner-up. A player still reserves one job at most.
4. Accepted: "may view" for an overturn is per account, so a former Captain who rejoins the same round as an
   ordinary crew member can have the earlier decision overturned by the Head of Personnel.
5. Confirmed as built: a demoted Captain or AI is an ordinary member; the ID card console stays free (no overturn,
   no job move); moving someone who is in no department stays console only; the record portrait is unchanged.

## Standing points: third set of owner answers (2026-12-23)

The numbers in brackets are those the questions had in `Docs/pending-decisions.md`.

1. (S14) The job a ready player counts for is their highest-priority gated job, even if it has no seat at round
   start. A round-start seat only breaks ties between equal priority, then the order of the rules.
2. (S15) Accepted as built: a contested seat goes to the lowest account id when all else is equal; the server does
   not search for the choice that reserves the most jobs.
3. (S16) The antagonist card-only rule covers any ID card in the antagonist's own name: any card linked to their own
   station record, replacement cards included, not only the card they joined with.
4. (S17) Accepted as built: only a current antagonist's own-card write is held back; a former antagonist's write
   moves them as usual.

## Standing points: fourth set of owner answers (2026-12-23)

The numbers in brackets are those the questions had in `Docs/pending-decisions.md`.

1. (S8) Accepted as built: the auditor's shuttle leaves 3 minutes after docking if empty and 10 minutes at the
   latest; a report is 40 to 1000 characters.
2. (R1) Accepted as built: writing Passenger at the ID card console onto a head's card that has no station record
   does not demote.
3. (S18) A change that was undone or voided still counts against its author's 48-hour limit for that person, for
   the amount asked. Built on 2026-12-24.
4. (S19) On an ID card console save with no job picked, the station record takes the card's title only when that
   save changes the card's title. This holds for every card, a card an antagonist wrote to themselves included.
   Built on 2026-12-24.

## Merit-based jobs (2026-12-24)

1. No job asks for playtime. Every job needs standing points or is open: the assistants, the Service and civilian jobs
   and the jobs of single stations are open, with their usual number of places.
2. Virologist: Medical 110. Shaft Miner: open to everyone. Nanotrasen Representative: Command 150 and the command exam.
3. Playtime for antagonist roles and some starting items stays.
4. A job with several places is open to everyone until three ready players qualify for it.
5. The Service Record always lists every exam, with what is still missing. Its icon is the personnel file.
