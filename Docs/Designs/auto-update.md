# Automatic updates of the live server

The server watches the releases of our GitHub repository, asks staff on Discord, and installs an approved release after a round. State: the scripts, the signed
releases, the checks before the database, the game's own part and the card on Discord are built and tested here ([auto-update-technical.md](auto-update-technical.md), all 6 parts). The whole chain was tried here with the real game and PostgreSQL 17. The owner's public key is in the project. The guide for
the owner is [server-updates-setup.md](../server-updates-setup.md). None of it has run on a real panel, and the card not on the real Discord. Staff can also approve with the command `serverupdate`. Everything is off by default.

## Decided by the owner (2026-12-28)

| Question | Answer |
|---|---|
| Which releases? | Only those that staff approve. The Night Clerk posts each new release in a staff channel with an Install button. The Server right is needed |
| When? | After the round and its end screen, before the next lobby. If nobody is online, a few minutes after the download. The new version is downloaded beforehand, in the background |
| The new version doesn't start properly | The server stays off and staff are told on Discord. It does not go back by itself |
| The database (PostgreSQL that the owner runs, outside Pelican) | Before an update that changes the database the server saves a copy of it into its own folder and keeps the last three. If the copy fails, the update isn't installed and staff are told |
| A newer release comes out after an approval | The approved one is installed. The newer one gets its own message and button, and replaces the first one if it is approved in time |
| What players hear | One line in the game's chat once the update is ready, a reminder at round end, and a line in the round's thread on Discord. No ping |

## Answers to the questions of the detailed plan (2026-12-29)

These beat anything else that the technical plan says or recommends.

| Question | Answer |
|---|---|
| The password, the user or the name of the database is wrong in the settings? (2026-12-29) | The server stays off and staff are told what to check. If the database only can't be reached, the server goes on trying. A new version is never blamed for it |
| Does "the server is off" ping staff? | Yes, the staff role for admin help |
| An approved update is ready, and the server crashes or somebody presses Restart in the panel. Install it then? | **Yes, at that start.** An update goes in at the next start of the server after it is approved and completely downloaded and checked, however the game ended: end of a round, empty server, crash, Restart, or Stop and Start. All checks, the copy of the database before it and Cancel stay as they are |
| How long are database copies kept? | The last three, deleted after 90 days, except the newest |
| Where is the signing key? | On GitHub, with one click of approval for each release |
| Does `clerkstop` survive a restart? | Yes, until somebody types `clerkstart` |
| Something outside that notices when the server is off? | The owner already has Uptime Kuma at home for that. Nothing to build. The guide names how long an update takes, so that it doesn't raise an alarm each time |

## Facts

- `ServerUpdateManager` (official) already shuts the server down after a round, or when it is empty, once it hears of an update. Today only the official
  watchdog program can tell it. We don't run that program.
- Releases are made by `.github/workflows/graveshift-release.yml` (started by hand). Each has the server and the client as a zip of about 1 GB. The repository is
  public, so no GitHub key is needed.
- Pelican starts a server again that ended by itself, unless that is switched off in the settings of its node (`detect_clean_exit_as_crash`, on by default) or the
  crash **before** it was less than 60 seconds ago; an ordinary end counts as a crash there. So the game needs no key for the panel. To be confirmed on the
  owner's panel.
- The game can't replace its own files while it runs. A small start script has to do it, so the start command in Pelican changes once.
- While the server is off, the bot is off too. The start script has to report a failed start through a webhook.

The feature stays off on the live server until an update and the way back have worked once on a second one.
