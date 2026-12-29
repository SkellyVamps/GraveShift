# Automatic updates of the live server

The server watches the releases of our GitHub repository, asks staff on Discord, and installs an approved release after a round. State: decisions made,
not built yet.

## Decided by the owner (2026-12-28)

| Question | Answer |
|---|---|
| Which releases? | Only those that staff approve. The Night Clerk posts each new release in a staff channel with an Install button. The Server right is needed |
| When? | After the round and its end screen, before the next lobby. If nobody is online, a few minutes after the download. The new version is downloaded beforehand, in the background |
| The new version doesn't start properly | The server stays off and staff are told on Discord. It does not go back by itself |
| The database (PostgreSQL that the owner runs, outside Pelican) | Before an update that changes the database the server saves a copy of it into its own folder and keeps the last three. If the copy fails, the update isn't installed and staff are told |
| A newer release comes out after an approval | The approved one is installed. The newer one gets its own message and button, and replaces the first one if it is approved in time |
| What players hear | One line in the game's chat once the update is ready, a reminder at round end, and a line in the round's thread on Discord. No ping |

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

The technical plan follows with the first part. The feature stays off on the live server until an update and the way back have worked once on a second one.
