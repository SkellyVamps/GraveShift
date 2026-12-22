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
