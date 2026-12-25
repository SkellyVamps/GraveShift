# Pending decisions for the owner

Last revised 2026-12-25. The questions about merits and
demerits no longer apply: that system was replaced. Its answered questions are recorded in
`Docs/Designs/owner-decisions.md` and `Docs/upstream-sync-review.md`, and the earlier text of this file is in the git
history.

## Held questions of the night of 2026-12-25

All answered on 2026-12-25; the answers are in `Docs/upstream-sync-review.md`, "Owner's answers of 2026-12-25", and what was
built from them in the section "Answers of 2026-12-25 as built".

## Questions that came up while building those answers

All eight answered on 2026-12-25; the answers are in `Docs/upstream-sync-review.md`, "Second round of answers of 2026-12-25".

## Questions from building the second round

None of them blocks anything; what is built now stands in brackets.

1. Grinding a pack of syndicate cigarettes gives 200 omnizine for 5 telecrystals. Goob had limited it on purpose to 5 per ground
   cigarette, 50 per pack. Should that limit come back? (No limit, as in official.)
2. The blueshield's pack holds the same cigarettes, so it has the omnizine too. Is that fine? (Yes; its text promises a slow medication.)
3. The derelict cyborg list includes a hostile syndicate assault cyborg, which can now also come in Dynamic rounds. Is that fine?
   (It stays in the list, as in the other modes.)
4. Dynamic rounds can have one cyborg from that list and also Goob's separate syndicate cyborg. Is that fine? (Both are possible.)
5. Clown car: is a wait of 3 seconds between two presses of the cannon button right? (3 seconds.)
6. A lone cult leader with one helper gets the effect of the Glyph of Truth, but also its failure sound, and the cultists take no
   damage. Should it count as a full success? (Not changed.)
7. A cult leader who was alone once keeps the lower number at the Glyph of Truth (2 instead of 3) for the rest of the round, even
   after converting others. The code was meant to take it away when somebody joins, but that part never runs. Should it? (Not changed.)

## Standing points

No question is open. The answers on S18 and S19 were built on 2026-12-24.

## Department exams

No question is open. The 127 questions were approved and the exams built on 2026-12-24 (`Docs/editing-exams.md`).

## To check in a running game

- The Service Record and Crew Ledger pages, the lobby counters row, the notes on gated jobs and the audit terminal:
  nothing of the rebuild has been looked at on screen.
- The Exams tab: taking an exam on screen. Voice steps 1 and 1b with real microphones.
- The auditor's shuttle docking on the real station maps. It is tested only on a dock added to the test station; a
  map with no free dock that is not a priority dock uses the arrivals spawn point instead.
- A change, an overturn and a void written to a real Postgres database. The new migrations themselves were applied
  on an empty Postgres 17 database on 2026-12-23 (tests run SQLite only).

## Engine crash report: not posted

The owner decided on 2026-12-25 not to post it. The client setting workaround stays; its details are in
`Docs/upstream-sync-review.md`, "Client connect setting". The text of the report is in this file's git history.
