# Handoff: where the GraveShift work stands (2026-12-22)

This file lets a new Claude Code session (for example on the owner's own computer) continue the work. Read it together
with `CLAUDE.md` (standing rules) and the documents it points to.

## Documents

| File | What it holds |
|---|---|
| `Docs/upstream-sync-summary.md` | What came over from official, what was skipped and why. |
| `Docs/upstream-sync-review.md` | Every judgement call and owner decision, month by month; the follow-up list; known flaky tests. |
| `Docs/imperial-feature-inventory.md` | Behaviour descriptions (only) of the features that inspired follow-ups 17-22. |
| `Docs/Designs/*-final.md` | Final designs of the hardsuit injector, station goal event and document printer. |
| `Docs/Designs/owner-decisions.md` | The owner's answers for those three designs (binding). |
| `Docs/Mapping/hike-editing-guide.md` | How to edit maps for Goob-only jobs. |
| `Docs/Branding/graveyard-shift-concepts.md` | Rebrand concepts ("The Grave Yard Shift", "Last Light" house style). |

## Done

- Official master merged through `cb2b29f75c2` (engine v299.2.1), Goob's changes and voice chat kept.
- The owner's map commits (tile variants, Hike bridge, vehicle saving, Goob jobs on Exo/Sushi/Tram2/Snowball) were
  reviewed; follow-up fixes are in `7b1640c874f` (see the last sections of the review document).
- Debug-build crash fixes: forensic scanner / network configurator / node scanner UI, and delay resets on mapping maps.

## Built, awaiting play-test: three GraveShift-original features

Built and committed: build 0 errors, YAML linter 0 errors, 6,627 integration tests passing (52 of them new). They
have NOT been play-tested in a running game; that is the next step for these three.

1. **Hardsuit injector** (follow-up 22): `Content.Goobstation.{Shared,Server}/_GraveShift/HardsuitInjector/`.
2. **Station goal event** (follow-up 21): `Content.Goobstation.Server/_GraveShift/StationGoals/`.
3. **Document printer** (follow-up 19): `Content.Goobstation.{Shared,Server,Client}/_GraveShift/DocumentPrinter/`.

Things only a person in the game can confirm (please play-test and report):
- Injector: action buttons on worn suits, loading with the compartment open, strip-style open by another player,
  automatic injection at critical, the 10-second rescue reload.
- Station goal: directive prints at the Captain's fax between minutes 15 and 45, progress strip on examine, reward
  payout, round-end line; `Midnight Buffet` ignores bagels, miso soup and birthday cakes (vendor/cargo items).
- Document printer: the window, filling blanks, tick boxes and signatures on printed forms; the reviewer changed three
  rich-text tag handlers under `Content.Client/_Starlight/UserInterface/RichText/` by reading only.

## Next, in the order the owner chose

Design first (clean-room, from `Docs/imperial-feature-inventory.md` only), put the choices to the owner, then build:

1. **Merits and demerits** (follow-up 20): role progression by points other players award or take away.
2. **Job-based skills** (follow-up 18): skills by job affecting guns, machines, chemistry and piloting; learned from
   the library or from a teacher.
3. **Voice radio** (follow-up 17): two voice channels at once, per-ear routing, PDA calls, voice through holopads and
   announcements. Settings live in a PDA app and open by pressing E on the equipped headset (no extra top tab). Builds
   on Goob's `VoiceRadioSystem`, `VoiceRadioMixer`, `VoiceBroadcastSystem` under `Content.Goobstation.*/VoiceChat`.
4. **Integrated voice fork features** (follow-up 16, last): from `SkellyVamps/space-station-14`, branch
   `feature/integrated-voice`.

Then follow-ups 1-15 in `Docs/upstream-sync-review.md` (warnings as errors, predicted batteries, Nubody, vehicles,
antag selection, weather, ...) and the rebrand (follow-up 8).

## Left for the owner in the map editor

- Core: the Chief Engineer's and Chief Medical Officer's desks have no chair (Goob's holopads are on those tiles).
- Snowball: three shaft miner spawn points without a job slot; no parallax or map light on the map entity; run
  `synchronizedevicelists` before the next save.
- Hike: a proper office for the NT Representative and Blueshield (their lockers stand in the bridge aisle).

## How the cloud session worked (useful habits)

- Gameplay choices were always put to the owner as short multiple-choice questions, with a recommendation.
- Larger tasks were split between helper agents, and every change was checked by a second, independent agent before
  the build and tests.
- Map files were only changed mechanically (scripted, verified cell by cell or entity by entity), never by hand.
