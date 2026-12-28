# Upstream sync: summary

Branch `claude/practical-ritchie-wt9twk` now carries official Space Station 14 up to
`cb2b29f75c2` (2026-12-21) on top of GraveShift's Goob Station base, on engine v299.2.1.
`master` was never touched.

Since 2026-12-28 it carries official up to `eafebf9b7d4` on engine v300.0.0. What came with that is only in the review document.

The full log of every judgement call, by month, is in `Docs/upstream-sync-review.md`.
This file is the short version.

## Size of the gap that was closed

- Common ancestor of Goob and official: `7aa1986209c` (2025-05-31).
- Official commits brought in: 6,391 (6,199 without merge commits).
- Engine: RobustToolbox v297.0.1 to v299.2.1.
- How: monthly merges from June 2025 to September 2026 (17 steps), then one merge for
  October to December 2026, then the last eight official commits.

## What came over

Everything in official that does not replace a system Goob owns. The main groups:

- **Engine and core:** v299 content updates, prototype variants, shared game ticker and
  station events, the new placement system, toolshed and networking fixes.
- **Atmos and power:** pipe layers, gas shunting, delta pressure, container air, predicted
  APCs and batteries on official's own devices, network-powered emitters.
- **Chemistry and medical:** the solutions refactor, new reagents (mapped to Goob's
  metabolism groups), defibrillator moved to shared code, cryo changes, status effects
  rework, hunger and thirst moved to the new satiation system.
- **Security and antagonists:** the stun rebalance, ninja and nukeops additions, zombie
  changes (zombies keep hands), official's round-end behaviour for nukeops and revolution,
  the Dynamic game mode with Goob's events added.
- **Cargo, science, service:** cargo request changes, artifact and research additions,
  borg module rework, botany and kitchen changes, structure durability rework.
- **Interface:** character setup changes, clickable names in ghost chat, radial menu and
  guidebook updates, the new welding mask overlay, smooth puddles (IconSmooth 2.0).
- **Maps:** official's updates to the maps this fork carries; Sushi, Tram2 and Hike added
  to the rotation.
- **Art and audio:** official's sprite updates and its August art cleanup.
- **Tests:** official's new tests (stereo audio, lathe recipes, event scheduler, borg hands
  and others) run and pass here.

## What was kept from Goob

- **Voice chat** (`Content.Goobstation.*/VoiceChat`): intact; only small adaptations to
  engine and API changes.
- **Goob's own systems**, kept in place of official's versions: the damage model, the
  Shitmed body (surgery, wounds, limbs), vehicles and mechs, antag selection, uplink and
  its telecrystal economy, weather, world generation, Goob's Changeling, Goob's TEG,
  Goob's Vulpkanin, Goob's wizard, the game director and SecretPlus.
- **Goob's deliberate balance**, including ethanol and Aloxadone healing, medicines,
  armour values, mob health, nukeops gear, Space Law, food nutrition, accents, and the
  other items in the decision tables of the review document.
- **Patron features.**
- **License headers and attribution files.** Checked before every commit. Attribution
  lines changed only where official changed them, or where a sound was converted to mono
  (the credit is kept and the conversion noted).

## What was skipped, and why

| Skipped | Why |
|---|---|
| Official's Changeling antagonist and store | Goob has its own Changeling; you chose Goob's only |
| Official's body system ("Nubody") | Goob's Shitmed body is kept; official content that needs the new body was converted or left out. Moving Shitmed onto it is follow-up 7 |
| Official's TEG rework | You chose Goob's TEG |
| Official's Vulpkanin species | Skipped then. Its body and rules came on 2026-12-28 (follow-up 6), with all of Goob's markings |
| Official's vehicle system and mech changes | Goob's vehicles and mechs kept; follow-up 12 |
| Official's rewritten antag selection | Goob's selection and its fairness rules kept; follow-up 14 |
| Official's entity-based weather | Goob's weather (Lavaland) kept; follow-up 15 |
| Official's wizard's den and round-start wizard preset | Goob's wizard kept (the Wizard is enabled in Dynamic) |
| Parcel wrap | Left out by your decision |
| Fland and Oasis maps, clockwork and bananium structures, Neurotoxin drink, janitor service light | Removed, following official, by your decisions |
| Engine pointer at official's tip (v297.0.4) | Official's last backport merge carried the stable branch's engine pointer into master; official's own content at that tip needs v299. This branch stays on v299.2.1 |
| Official's Marathon map fixes (last eight commits) | They apply to official's Marathon file, which is disabled here; Goob's Marathon is a separate file |

## Decisions you made along the way

All recorded in `Docs/upstream-sync-review.md` under the "Decisions" and "Owner decisions"
headings, with what was changed for each. Open items that still need you:

- **Hike bridge:** the NT Representative and Blueshield lockers stand in the bridge aisle.
  `Docs/Mapping/hike-editing-guide.md` explains how to fix this in the map editor.
- **Goob-only jobs** are still missing on Sushi, Tram2, Exo and Snowball.
- **Saved locker air and device lists in maps** are ignored by official's new code (the
  same is true on official). Lockers start with empty internal air.

## State of the branch

- `dotnet build --configuration Release`: 0 errors.
- YAML linter: no errors.
- `Content.IntegrationTests`: see the last entry of the review document for the counts on
  the final commit.
- Not done here: no play-testing in a running game. Automated tests load every map and
  spawn every entity, but they do not exercise rounds the way players do.

## What comes next

Listed in order in the review document ("Follow-up projects"). In short: warnings as
errors, the ports onto official's newer systems (batteries, guardian, vehicles, antag
selection, weather, body), the rebrand to "The Grave Yard Shift", the six original
features (voice radio, job skills, document printer, merits and demerits, station goals
event, hardsuit injector), and last the integrated-voice fork features.
