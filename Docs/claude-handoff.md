# Handoff: where the GraveShift work stands (2026-12-24)

This file lets a new Claude Code session (for example on the owner's own computer) continue the work. Read it together
with `CLAUDE.md` (standing rules) and the documents it points to.

## Documents

| File | What it holds |
|---|---|
| `Docs/upstream-sync-summary.md` | What came over from official, what was skipped and why. |
| `Docs/upstream-sync-review.md` | Every judgement call and owner decision, month by month; the follow-up list; known flaky tests. |
| `Docs/imperial-feature-inventory.md` | Behaviour descriptions (only) of the features that inspired follow-ups 17-22. |
| `Docs/Designs/*-final.md` | Final designs of the hardsuit injector, station goal event and document printer. |
| `Docs/Designs/standing-points-design.md`, `standing-points-behaviour.md` | Design and target behaviour of standing points ("Service Record"). |
| `Docs/Designs/merits-demerits-final.md` | Superseded design of merits and demerits. |
| `Docs/Designs/voice-and-exam-notes.md` | The owner's answers for the voice work and the department exams. |
| `Docs/Designs/owner-decisions.md` | The owner's answers for those designs (binding). |
| `Docs/pending-decisions.md` | Open owner questions and checks. |
| `Docs/Mapping/hike-editing-guide.md` | How to edit maps for Goob-only jobs. |
| `Docs/Branding/graveyard-shift-concepts.md` | Rebrand concepts ("The Grave Yard Shift", "Last Light" house style). |

## Done

- 2026-12-30: the work branch is merged into `master`, and releases are made from there. The website is in `Website/`, see `Docs/website.md`.
- Official master merged through `eafebf9b7d4` (2026-12-28, engine v300.0.0), Goob's changes and voice chat kept. See "Merge of
  official through eafebf9b7d4" in the review document.
- The owner's map commits (tile variants, Hike bridge, vehicle saving, Goob jobs on Exo/Sushi/Tram2/Snowball) were
  reviewed; follow-up fixes are in `7b1640c874f` (see the last sections of the review document).
- Debug-build crash fixes: forensic scanner / network configurator / node scanner UI, and delay resets on mapping maps.

## In progress: the Discord bot "Night Clerk" (since 2026-12-28)

Owner's decisions: `Docs/Designs/discord-bot.md` (binding). Set-up guide for the owner: `Docs/discord-bot-setup.md`. Judgement calls:
`Docs/upstream-sync-review.md`, "Discord bot Night Clerk". The bot runs inside the game server; code in `Content.Goobstation.Server/_GraveShift/Discord/`
(core and features) and `Content.Server/_GraveShift/Discord/` (network side), tests in `Tests/_GraveShift/Discord/`.

- **Built, and tried by the owner on a real Discord up to stage 5:** stage 1 (connection, commands, buttons, forms, rights, staff log, stop switch, account linking), stage 2 (`Ahelp/`,
  `AdminChat/`; the game's side is in `Content.Server/_GraveShift/Administration/BwoinkSystem.Discord.cs`), stage 3 (`Rounds/`: round messages, round thread
  with OOC, ping for a new lobby), stage 4 (`Lookup/`: `/record` and `/lookup`; `Standing/`: roles and posts for standing; `Notices/`: private messages) and
  stage 5 (`Commands/`: staff commands).
- **Staff actions:** every action goes through `Core/ClerkActions.cs`: right, staff channel, stop switch, confirm click, staff against staff,
  limits per hour, staff log. New actions, those of ban appeals too, use the same way.
- **The stop switch survives a restart** (owner, 2026-12-29): `clerkstop` makes the file `clerk-stopped` in the server's data folder, only `clerkstart` deletes it.
- Stage 2 brings the database migration `GraveShiftDiscordAhelp`, stage 4 `GraveShiftDiscordStanding`, stage 5 `GraveShiftDiscordActions`, stage 7 `GraveShiftPatronGrace`, stage 6 `GraveShiftBanAppeals` (after stage 7). The owner should back up the database before the first start.
- **Nothing about standing may show on Discord before a round is settled.** New features ask `ClerkStandingSystem.PointsAreFinal`, or wait for its event `RoundDone`.
  What has to work during a round too, such as "Show my standing here", takes `ClerkStandingSystem.GetCountedStanding`, which leaves out rounds that are not settled.
  `MeritSystem.RoundSettled` only comes when the points of antagonists were really taken back in the database.
- **Built after stage 5 by the owner's decision of 2026-12-29:** a mode set from Discord is hidden from players until the round is over. Every text for players that names the mode before that uses
  `ServerGameTicker.ShownPreset`. `/round mode` offers all modes, `/warn` appears at once for somebody in the game.
- The ban screen no longer names the admin (done with stage 5, it was planned for stage 6).
- **The staff menu is built and not tried on a real Discord** (`StaffMenu/` for the frame, the message in each staff command channel, the first page and the choice of a player). What the buttons do
  stands beside the commands, in the partial files `*.Menu.cs` and in `Lookup/` and `Linking/`. A page is added with `ClerkStaffMenuSystem.AddPage`, a button on the card of a player with `AddPlayerButton`.
  Buttons fill in options with `ClerkCall.Give` and call the handler of the slash command, never the services of the game.
  Their routes come from `ClerkStaffMenu.Act`, `ActOnPlayer` or `LookBelow`, which count and log them like the command. `Look` is only for turning pages and reading. A new game mode needs a text in `game-modes.ftl` (`clerk-mode-about-<id in small letters>`) and, if it is not mixed, its kind in `ClerkGameModes`. The bot remembers nothing about an open menu, everything stands in the
  ids. No page may name a game mode, mark staff, or say who can't be touched because of their rank. Tests: `ClerkStaffMenu*Test` on top of `ClerkMenuTest`.
- **Only stage 8 is left,** the end of the guide and the trial. The owner has set the bot up on their own Discord and tried stages 1 to 5 there (2026-12-29). Stages 6 and 7 and the staff menu still need a try. Stage 7, patron perks, is silent until a role
  number is filled in. The rule for the 7 days is `Patrons/PatronGrace.cs`.
- All Discord tests in one process can run out of memory. Run them in five parts: `ClerkCoreTest`, `ClerkDispatchTest`, then `ClerkRound`, `ClerkOoc`, `ClerkAhelp`,
  `ClerkAdminChat` and `ClerkBridge` together, then `Appeal` and `DatabaseTest`, then the rest. The relay of admin help to a webhook only works in Release builds, so its tests do too.
- **Stage 6, ban appeals, is built and not tried on a real Discord:** `Appeals/` (`ClerkAppealSystem` in several files: `Forms` for the player, `Posts`, `PostTexts` and `Appellants` for what stands on Discord, `Decisions` for staff),
  the codes of the ban screen in `Content.Server/_GraveShift/Connection/AppealCodeManager.cs`, migration `GraveShiftBanAppeals`. The row in `gs_ban_appeal` is the truth: whoever changes it calls `WorkSoon`, which
  brings the ban and the posts to that state and is safe to repeat. The heartbeat does the same once a minute. Off until all three channels are set.
  Tests: `ClerkAppeal*`, `AppealCodeTest` and `DiscordAppealsDatabaseTest`.

## In progress: automatic updates of the live server (since 2026-12-29)

Decisions: `Docs/Designs/auto-update.md`. Plan and parts: `Docs/Designs/auto-update-technical.md`. All 6 parts are built and tested here, nothing of it has run on GitHub, on a panel or on the live server yet. Part 1: the scripts in `Tools/_GraveShift/pelican/`, with their tests
(`TEST_ALL=1 bash Tools/_GraveShift/pelican/tests/run.sh`, about 35 minutes; needs a PostgreSQL). Raise `SCRIPT_VERSION` in `start.sh` with every change to it. Part 2: the release workflow
`.github/workflows/graveshift-release.yml` signs releases, because `release-key.pub` holds a key (without one it makes normal releases). Its tests: `tests/release.sh` and the workflow
`graveshift-update-scripts.yml`. Guide for the owner to the key and to making a release: `Docs/release-signing-setup.md`. Part 3: the checks before the
database is changed, `Content.Server/_GraveShift/Database/`. Their tests need `GRAVESHIFT_TEST_POSTGRES` (a connection string), otherwise the most important ones are left out. Whoever takes a database step out of the code again enters it in
`DatabaseGate.WithdrawnSteps`. With wrong database settings the server stays off (reasons `wrong-login`, `no-database`, `no-rights`, `cannot-change`). The live PostgreSQL is version 17, so try database changes with 17 and with a password too. A live database that did not come from our own releases has to be compared before the first release with part 3 (`Docs/Designs/auto-update-technical.md`, 15). Part 4: the game itself,
`Content.Goobstation.Server/_GraveShift/Updates/` (watching GitHub, approvals, download, order, trial, command `serverupdate`) and `Content.Server/_GraveShift/ServerUpdates/` (the end of the game after a round).
Off by default. The tests (`/_GraveShift\.Updates/`) replace GitHub, Discord and the scripts by stand-ins; `ReleaseMaker` signs with a key of its own.
Part 5: the card on Discord, `Content.Goobstation.Server/_GraveShift/Discord/Updates/`, tests in `ClerkUpdateTest`. It only shows what `ServerUpdateSystem` says and calls its methods; how it was built stands in 3.12 of the plan.
Part 6: the owner's public key is in, so **every release from this branch is signed and needs his click**. The guide for him is `Docs/server-updates-setup.md`; change it whenever a message, a setting or a step changes. The egg file is made outside the project from his export, which holds a private address and must never be committed; it has a copy of `egg-install.sh` in it, so make it again after every change of that script. What it must contain: `Docs/Designs/auto-update-technical.md`, 10.
The workflow runs each signed release once with the real game and PostgreSQL before it asks for the click (`tests/try-game-in-image.sh`, `tests/try-game.sh`). `try-game.sh` looks for texts and files of `start.sh`, so run it by hand after changing them. Try both kinds of release, `--client github` and `--client server`: they answer the launcher differently. What was tried and measured: the plan, 7 and 11.3; what was not: 15.
**Next: the first signed release, made and approved by the owner.** Before he approves it he has to set **Release** to `graveshift-9` in the panel, or a Reinstall with the old egg changes his database without a copy. Then a trial on a second server (recommended), then the live one, with the guide.

## Built and play-tested once: three GraveShift-original features

Built and committed. Tried on 2026-12-24 with one server and four clients (log in `Docs/upstream-sync-review.md`, "Live
play-test"). Not seen live: a station goal being completed and paid out. The list below is what the owner may still check.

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

## Built, awaiting the owner's play-test: standing points ("Service Record", follow-up 20)

The merits and demerits system was rebuilt as standing points. Code is still under
`Content.Goobstation.{Shared,Server,Client}/_GraveShift/Merits/` (the class prefix `Merit` and the
`graveshift.merits.` settings were kept). Eight department counters from 0 to 230, officers change them under
per-round and 48-hour limits, points gate the jobs (no job asks for playtime; some also need an exam), officers move people between jobs with the
Crew Ledger, and a CentCom Auditor audits departments. The migrations `GraveShiftStanding` and
`GraveShiftStandingDropMerits` exist for both database providers; old merit rows are dropped, not converted.

- Design: `Docs/Designs/standing-points-design.md`; its "Owner answers" section (17 answers, the exam is kept) is
  binding, as are all the answers of 2026-12-23 in `Docs/Designs/owner-decisions.md` (three sets: eight, five, then
  four on S14-S17). Target behaviour:
  `Docs/Designs/standing-points-behaviour.md`. `merits-demerits-final.md` is superseded.
- Judgement calls made while building (the newest under "Merit-based jobs"): `Docs/upstream-sync-review.md`, from "Standing points rebuild: judgement calls
  made during the build" to the end of the file (the three sets of 2026-12-23 answers and their calls follow it).
- Open questions: `Docs/pending-decisions.md`.
- Not done: the Postgres proof of the new migrations, and any look at it in a running game.
- Owner's follow-on: a separate exam for each department head (`Docs/Designs/voice-and-exam-notes.md`).

## Goals of 2026-12-24

1. **Done:** S18 and S19 are built (calls made: `Docs/upstream-sync-review.md`, end of the fourth set of answers).
2. **Department exams:** built (one exam per department, heads sit only their own; how to edit:
   `Docs/editing-exams.md`). Not yet play-tested in a running game.
3. **Voice:** steps 1 (whisper, talk, shout) and 1b (walls, doors, windows, vacuum, in person or radio) are built and
   wait for the owner to try them with two microphones. Do not start step 2 (radio, handheld radio and intercom,
   channels menu, headset rule) before the owner's go-ahead. Answers: `Docs/Designs/voice-and-exam-notes.md`; plan:
   `Docs/Designs/voice-step1-plan.md`.

The standing points work is committed and pushed (full checks green; both new migrations applied on an empty
Postgres 17 database). It has not been tried in a running game.

**2026-12-25:** voice step 2 (the Headset channels panel) is built and waits for the owner's play-test; see the end of
`Docs/Designs/voice-and-exam-notes.md`. Questions held for the owner: `Docs/pending-decisions.md`.

Voice step 3 (the disguiser) is built and tested, but nobody has heard it with a real microphone. Its open questions are at
the end of `Docs/upstream-sync-review.md`.

Voice step 4a (windows, talk key and speaker volume of handheld radios and intercoms) is built and tested, but not heard with a
real microphone. Choices are in `Docs/upstream-sync-review.md`, "Voice step 4a". Left for later: the station AI talking into intercoms.

**2026-12-26:** voice channels for ghosts are built and tested, but not heard with a real microphone: admin ghosts talk on every
channel, all ghosts share the Dead channel, and `voice.ghost_channels` sets what ordinary ghosts hear. Choices
are in `Docs/upstream-sync-review.md`, "Voice channels for ghosts".

## Next, in the order the owner chose

**Later answer, recorded in `Docs/Designs/voice-and-exam-notes.md`:** voice comes next (talking modes, radio,
disguiser) and job-based skills after it. That file holds the locked voice plan and overrides the order below.
**2026-12-24:** the owner had job skills started while voice step 2 waits for their play-test of steps 1 and 1b.
Design and binding answers: `Docs/Designs/job-skills-design.md`.
All nine steps are built (levels, timed work, surgery, guns, flying and mechs, machines, hacking and engine controls,
handbooks and teachers, job moves, apprentices). Still to do: a round with real players; the open numbers are in
`Docs/pending-decisions.md`.
The warnings clean-up is done: no warning is left in our own projects except notices about packages. Since 2026-12-25 a new warning
in our own projects stops a Release build (`MSBuild/Content.props`, with the same exceptions as official). Map faults for the
owner to fix in the editor: `Docs/map-faults.md`.

Design first (clean-room, from `Docs/imperial-feature-inventory.md` and our own summaries of the public wiki only), put the choices to the owner, then build:

1. **Job-based skills** (follow-up 18): skills by job affecting guns, machines, chemistry and piloting; learned from
   the library or from a teacher.
2. **Voice radio** (follow-up 17): two voice channels at once, per-ear routing, PDA calls, voice through holopads and
   announcements. Settings live in a PDA app and open by pressing E on the equipped headset (no extra top tab). Builds
   on Goob's `VoiceRadioSystem`, `VoiceRadioMixer`, `VoiceBroadcastSystem` under `Content.Goobstation.*/VoiceChat`.
3. **Integrated voice fork features** (follow-up 16, last): from `SkellyVamps/space-station-14`, branch
   `feature/integrated-voice`. The owner named the whisper, talk and shout ranges as the part they want, and on
   2026-12-22 agreed that this repository of theirs may be read from GitHub (fetch it into a folder outside this
   repo) and its code ported.

The owner confirmed on 2026-12-22 that the order above stands (skills before the voice work), and restated what the
voice work is for: move Goob's voice chat settings into a PDA tab, listen to two channels with one in each ear, and
the whisper, talk and shout ranges.

Added by the owner the same day for the voice work:
- Bring over the colour coding their voice chat showed for whisper, talk and shout.
- Build the voice connection (the websocket) into the game client, so no browser has to be opened and everything is
  controlled in game. Check first how their other repo and Goob's voice chat each connect today.

**Now (since 2026-12-26):** the full move to official's body system (follow-up 7), stage by stage as in
`Docs/Designs/body-system-port.md`. The faults that the merge had caused on today's bodies are repaired. Stage 0, the safety
tests, is done; "Safety tests for the body system" in `Docs/upstream-sync-review.md` lists the game faults they found that are not
repaired yet. Stages 1 to 9 are done too: bodies are stored
official's way, and `body_layouts.yml` is where a body is written. The looks of a character lie on its limbs and eyes, saved characters,
the character editor, both mirrors, the admin window and character files use official's form (markings by organ, then layer), and the old
types are gone. "From stage 8" in the design says how it works. The owner play-tests stages 6 and 8. **Before stage 8 goes live** on the
real server: make a copy of the database, then a host types `checksavedlooks` in the console there; it lists what would look different and
changes nothing. Stage 9 is done too: 18 species blink, see "Body system, stage 9" in `Docs/upstream-sync-review.md`. Stage 10, the clean-up,
is done as well.
Vulpkanin (follow-up 6) have official's body and rules since 2026-12-28, see "Vulpkanin with official's body" in `Docs/upstream-sync-review.md`.
They also have official's sulfur blood, see "Vulpkanin: sulfur blood" there. With that, the ordered big features are done.

**Next (since 2026-12-28):** the Discord bot, `Docs/Designs/discord-bot.md`, with all decisions of the owner.

Then the other follow-ups in `Docs/upstream-sync-review.md` that are not struck out. Guardians (follow-up 10) and antagonist selection (follow-up 14) were done on 2026-12-26, see their sections there.
The rebrand (follow-up 8) is done, see "Rebrand" in `Docs/upstream-sync-review.md`.

## Left for the owner in the map editor

- Core: the Chief Engineer's and Chief Medical Officer's desks have no chair (Goob's holopads are on those tiles).
- Snowball: three shaft miner spawn points without a job slot; no parallax or map light on the map entity; run
  `synchronizedevicelists` before the next save.
- Hike: a proper office for the NT Representative and Blueshield (their lockers stand in the bridge aisle).

## How earlier sessions worked (history, not rules)

The rules are in `CLAUDE.md`. These notes only describe what earlier sessions did:

- Gameplay choices went to the owner as short multiple-choice questions, with a recommendation.
- Large features were split between helper agents and reviewed by a second agent before the build and tests. Small
  changes were not.
- Map files were changed only by script, with the result checked cell by cell or entity by entity, and only after
  the owner agreed to the change.
