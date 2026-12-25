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

All seven answered on 2026-12-25; the answers are in `Docs/upstream-sync-review.md`, "Answers to the questions from the second round".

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
