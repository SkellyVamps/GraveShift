# GraveShift: working notes for Claude Code

GraveShift is a fork of Goob Station (Space Station 14) that has been brought up to official
`space-wizards/space-station-14` master (engine RobustToolbox v299.2.1) while keeping Goob's changes and its voice chat.

**Start here:** read `Docs/claude-handoff.md`. It lists what is done, what is in progress and what comes next.

## Standing rules from the owner

- Work on branch `claude/practical-ritchie-wt9twk`. Never commit to or force-push `master`.
- Keep licence headers (AGPL/MIT) and asset attribution files intact.
- Before committing: `dotnet build --configuration Release`, the YAML linter, and `Content.IntegrationTests` must pass.
  Never skip, disable or weaken a test to get green.
- Ask the owner about gameplay decisions (Goob vs official behaviour, balance, anything players would notice). Record
  each judgement call and each answer in `Docs/upstream-sync-review.md`.
- Keep Goob's deliberate reverts and its paid/Patreon features.
- **Imperial Space is all rights reserved.** Never copy, port, translate or adapt its code, text, names, numbers or art,
  and do not read its repository when designing or implementing. Features inspired by it are designed only from the
  behaviour descriptions in `Docs/imperial-feature-inventory.md`, with our own code, names, numbers and art.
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
dotnet test Content.IntegrationTests --configuration Release --no-build -- NUnit.ConsoleOut=0
```

The `TestEventScheduler` cases load one station each and can exhaust memory in a single process; if the test host
crashes, run them separately with `-- NUnit.Where="test =~ TestEventScheduler"` and the rest with
`-- NUnit.Where="test !~ TestEventScheduler"`.
