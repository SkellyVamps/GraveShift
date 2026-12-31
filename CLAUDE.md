# GraveShift: working notes for Claude Code

GraveShift is a fork of Goob Station (Space Station 14) that has been brought up to official
`space-wizards/space-station-14` master (engine RobustToolbox v300.0.0) while keeping Goob's changes and its voice chat.

**Start here:** read `Docs/claude-handoff.md`. It lists what is done, what is in progress and what comes next.

## Standing rules from the owner

- Work on branch `claude/practical-ritchie-wt9twk`. Never commit to or force-push `master`.
  Changes reach `master` only through a pull request that the owner has agreed to. Standing exception (owner, 2026-12-30): a pull
  request that only changes text on the website's own pages (`Website/src/content/docs/`), plus notes about it in `Docs/`, may be
  opened and merged without asking once GitHub's checks pass.
- Keep licence headers (AGPL/MIT) and asset attribution files intact.
- Before committing: `dotnet build --configuration Release`, the YAML linter, and `Content.IntegrationTests` must pass.
  Never skip, disable or weaken a test to get green.
- Every push must pass the GitHub workflow "Run Pre-Commit Checks" (owner's rule, 2026-12-27). It only starts after a push, so run
  the same check on the committed state first and push only when it passes, see "Checks". After the push, confirm that the
  workflow passed.
- Ask the owner before deciding a balance number, a choice between Goob and official behaviour, or a new or changed
  player-facing feature or rule. Small details inside something the owner has already agreed (wording, window layout,
  log text) can go ahead; say what was chosen in the report. Record each judgement call and each answer in
  `Docs/upstream-sync-review.md`.
- Keep Goob's deliberate reverts and its paid/Patreon features.
- **Imperial Space is all rights reserved.** Never copy, port, translate or adapt its code, text, names or art, and do
  not read its repository when designing or implementing. Features inspired by it are designed only from behaviour
  descriptions: `Docs/imperial-feature-inventory.md`, and summaries we write in our own words from its public wiki
  (for example `Docs/Designs/standing-points-behaviour.md`). By the owner's decision (2026-12-22) gameplay numbers
  published on that wiki (scales, thresholds, limits) may be used. Code, wording, names and art are always our own.
- No model identifiers in commits, code or docs.

## Conventions for GraveShift-original code

- C#: `Content.Goobstation.{Common,Shared,Server,Client}/_GraveShift/<Feature>/`, namespaces follow folders, new files
  start with `// SPDX-License-Identifier: AGPL-3.0-or-later`.
- Data: `Resources/Prototypes/_GraveShift/`, `Resources/Locale/en-US/_GraveShift/`, `Resources/Textures/_GraveShift/`,
  `Resources/Audio/_GraveShift/`, guidebook under `Resources/ServerInfo/_GraveShift/Guidebook/`.
- Tests: `Content.IntegrationTests/Tests/_GraveShift/`.
- Edits to existing (official or Goob) files are minimal and marked with a `GraveShift` comment.
- The owner edits maps in the in-game editor. Do not hand-edit map files for feature work; if a map file must change,
  tell the owner to pull before their next save.

## Checks

```
dotnet build --configuration Release
dotnet run --project Content.YAMLLinter --configuration Release --no-build
dotnet test Content.IntegrationTests --configuration Release --no-build -- NUnit.ConsoleOut=0 NUnit.MapWarningTo=Failed
```

Before every push, after committing (`BASE` is the base commit of the open pull request):

```
pre-commit run --from-ref BASE --to-ref HEAD
```

It repairs files itself when it finds something. Commit those repairs and run it again until it passes.

Keep `NUnit.MapWarningTo=Failed`: without it, a check that fails on the server's thread in a test that reuses a server is
reported as "Skipped" instead of "Failed".

The test project stops a run after 20 minutes in total and every later test then fails in set-up with "Pool manager
has not been initialized". The full suite takes longer than that (the GraveShift tests alone take about 7 minutes), so set
the environment variable `GRAVESHIFT_TEST_TIME_LIMIT_MINUTES` (for example to `120`) before `dotnet test`:
`$env:GRAVESHIFT_TEST_TIME_LIMIT_MINUTES = '120'` in PowerShell. The default stays at 20 by the owner's decision.

The `TestEventScheduler` cases load one station each and can exhaust memory in a single process; if the test host
crashes, run them separately with `-- NUnit.Where="test =~ TestEventScheduler"` and the rest with
`-- NUnit.Where="test !~ TestEventScheduler"`.
