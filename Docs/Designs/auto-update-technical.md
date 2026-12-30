# Automatic updates: technical plan

How the decisions in [auto-update.md](auto-update.md) are built. If the two differ, that page wins. Part 1 (the scripts in `Tools/_GraveShift/pelican/`) is built and tested here, but not yet
on a real Pelican panel. Part 2 (the release workflow, section 7) is written, but has not run on GitHub yet. Part 3 (the checks before the database, section 5.2), part 4 (the game itself) and part 5 (the card on Discord) are built. Part 6 (the trial of the finished release in the workflow, the guide and the egg file) is built and tested here too. **All parts are built.** What is missing is the first signed release, a trial on a second server, and the change of the live server. What the scripts expect from the game is written at the top of `start.sh`; where it differs from this page, the script counts.

**Marks.** [S] read in source, [D] read in documentation, [T] tried in a small stand-in, [I] follows from source but not run, [A] assumed. Everything without a mark is a decision of this plan.
`RT` = `RobustToolbox`, `CS` = `Content.Server`, `CG` = `Content.Goobstation.Server`, `W` = the source of Pelican's Wings.

## 1. Short version

1. **Nothing is ever overwritten.** Each version has its own folder `versions/graveshift-N`. `versions/current.txt` holds the name of the one in use. An update is this one small file with another name in it,
   so a power cut leaves the old version or the new one, never a mixture.
2. **The game** watches GitHub, checks the signature of a release, asks staff, and leaves an order (`update/ready`). **The script carries the order out at the next start, however the game ended** (the owner's decision). `update/leaving` only says that the game ended on purpose.
3. **`fetch-update.sh`** downloads and unpacks during the round, at low priority.
4. **`start.sh`** is the new start command. It copies the database, switches, runs the game, counts failed starts, notices hangs, tells staff, and goes back when the owner asks for it. All of this happens in the same
   container, so an update doesn't depend on the crash settings of Pelican.
5. **PostgreSQL's own programs** (`pg_dump`, `psql`) travel in the release.
6. **Before it changes the database, a version checks** that it is the right database, that it knows every step in it, and that a copy was made. Otherwise it refuses to start (section 5.2).
7. The owner changes the egg and the start command once, then does one Reinstall.

`--config-file` and `--data-dir` are arguments [S `RT/Robust.Server/CommandLineArgs.cs`], everything else is looked for beside `Robust.Shared.dll` [S `RT/Robust.Shared/ContentPack/PathHelpers.cs:16-36`]. A relative
`log.path` counts from the program folder [S `BaseServer.cs:219-227`], so the script passes `--cvar log.path=/home/container/logs`, **unless the owner's config sets `path` under `[log]`**.

**What this can't protect against:** whoever may write files in the server folder already has everything. They can exchange a program file today, and the database password and bot token are in `server_config.toml`.
The guide says: give rights for files, startup and Reinstall only to people you trust like yourself.

## 2. The folder

```
/home/container/
    start.sh, start.sh.before    start command: bash start.sh
    server_config.toml           the owner's. Pelican writes port, name, disk limit into it before each start
    data/                        live data, survives a Reinstall
        database-copies/         20270103-201500_before_graveshift-41.sql.gz, 20270103-201500_going-back.txt
        updates/last             the last update in plain text: version, previous, copy, DATABASE_FROM (who changed the database last), proven
        updates/blocked          versions that failed or were taken back
        updates/cards.json       where the cards on Discord are (only the game, 3.12)
        clerk-stopped            the stop switch of the bot (3.5)
    logs/
    versions/
        current.txt              graveshift-40
        graveshift-40/           a complete release; .verified holds the SHA-256 of its zip
        graveshift-39/           the last proven one before it
    update/                      orders and marks, mode 700. A Reinstall deletes it
        approvals.json           who approved what, and how far it is (only the game)
        ready                    the order: VERSION, SHA256, COPY (yes/no), CONFIG, DATABASE, LIMIT_MB, MADE, and with a copy COPY_MB, COPY_SECONDS
        leaving                  "update graveshift-41" or "uptime": the game ended on purpose
        db, webhook, settings    mode 600; settings: PING, COPY_DAYS
        go-back, try-again       made by the owner. A folder with that name counts too
        result                   what became of an order (only the script)
        off, told                when the script went off, and what it told staff last (against repeating)
        fetch.lock, game.pid, db-error.log
        trial/                   info, db, try1, try2, not-started, not-proven, where, ended, refused, cut-off, taken-back
```

- **Deleted:** only version folders that are not in use, not ordered, not approved and not named as PREVIOUS in `trial/info`, and never during a trial or a trial copy. **The game passes the list of folders to keep**; the download script doesn't guess it.
- The owner's own files in `Resources/ConfigPresets/` are copied into the new version, just before the switch and from the version then in use, subfolders too. **A file that the release has as well is taken from the release**, so the guide says: give own presets a name of their own.
- `data/updates/*` is only information, for the install script and the guide. Orders are never read from there, because `savemap` can write anywhere below `data/` with the right Mapping [S `MapLoaderSystem.cs:52-58`, `engineCommandPerms.yml:86`].
- **Files that show success are deleted, not made.** `not-started` and `not-proven` are made by the script and deleted by the game, so a full disk can't make a healthy version look broken.
- Every value read from a file must match a pattern: version `^graveshift-[0-9]{1,9}$`, checksum 64 hex digits, copies only directly below `data/database-copies`. Numbers in calculations with `10#`.

## 3. From release to restart

### 3.1 Watching

- `ServerUpdateSystem` asks `GET /repos/{owner}/{name}/releases?per_page=20` every 10 minutes: 6 of 60 allowed requests per hour and address [D]. With 403 or 429 it waits until `x-ratelimit-reset`, otherwise one minute, doubling up to one hour. Neutral `User-Agent`. No key.
- Own `System.Threading.Timer` that calls `ITaskManager.RunOnMainThread`, because entity systems stand still on an empty, paused server [S].
- A release counts as ours only if: no draft, no prerelease, tag `graveshift-<number>`, higher than the running one, and these files in state `uploaded`: `SS14.Server_linux-x64.zip`, `graveshift-update.json`, `graveshift-update.json.sig`.
- **The signature decides who made it.** The checksum alone proves nothing, because it lies in the same release as the zip. `graveshift-update.json` is signed (ECDSA P-256, section 7); repository, tag, commit, size, SHA-256 and the list of database steps are inside the signed text.
  The public key is compiled into the game, with room for a second one so that it can be changed. Checked before the card, at the confirm click, and before `ready` is written. Missing or wrong: no Install button, one notice to staff.
- The repository name is compiled in as well. Only addresses of exactly the form `https://github.com/<repository>/releases/download/<tag>/<file>` are used.
- Answers are cut off at 1 MB, texts and lists at fixed lengths, the commit must match `^[0-9a-f]{40}$`.

It is **switched off**, with one line in the log, if `graveshift.update.watch` is off, `build.json` or `release-info.json` is missing, or `GRAVESHIFT_START_SCRIPT` isn't in the environment (start command not changed yet).

### 3.2 The database question

New method on `IServerDbManager`: applied migrations and, on PostgreSQL, the major version. Compared with the signed list:

| Result | Meaning |
|---|---|
| Same set | "Changes the database: no" |
| The release has more | "yes, N steps", a copy is made |
| The database has steps that the release doesn't know (except `DatabaseGate.WithdrawnSteps`, see 5.2) | An older or different line of code. **Install is refused**, the card says why |
| Same names, other contents than in the running version | A warning on the card, and a copy (`20260120200503_BanRefactor` is such a case [S]) |

Asked again when the order is written. SQLite: updates with database steps are refused.
[S] Every step on `master` is also on today's branch (78 of 88), so the third row doesn't stop the first change if the live server runs a build of either. Which build it runs is not known.

### 3.3 The card

In a staff channel `discord.update_channel_id`, one message per release, no ping. The message number is kept in the file `data/updates/cards.json`, see 3.12.

```
New version: graveshift-41                                   (running: graveshift-40)
What changed
  + You can link your game account with your Discord account ...
  and 6 more
Changes the database     yes, 2 steps. The server saves a copy first
Download                 310 MB
Built from               branch ..., commit 4b0a048
[Install]  [All changes on GitHub]
```

- "What changed" comes from `Resources/Changelog/GraveShift.yml` (rising `id` [S]); the release file carries the last 60 entries. The link compares the two **commits**; tags can't be used [S]. Texts go through `ClerkText.ToDiscord`.
- **Install:** `ClerkRoute { Need = AdminFlags.Server, StaffAction = true }`, then `Confirm.Ask`. The whole checksum is kept in the waiting confirmation, not in the button. On confirm the release is read again and compared.
- **Cancel:** `ClerkRoute { Need = AdminFlags.Server, WhileStopped = true }`, **not** a `StaffAction`. With `StaffAction` the stop switch or a broken staff log would block Cancel [S `ClerkSystem.Interactions.cs:261-277`]. The handler writes to the staff log if it can and cancels in any case.
- After approval the card is edited, at most every 20 seconds: *Approved by X. Downloading 40 %*, *Checking*, *Ready. Installs after this round*, *On hold: ...*, *Installing*, *Installed*, *Not installed: ...*, *Taken back*.
- The staff log gets each approval with the name and the earliest time of installation, then ready, held, failed, installed, and at **every** start which version runs and whether it was approved.

**A newer release** gets its own card. If it is approved too, the first one stays ready until the second is completely prepared; then the order is exchanged.

### 3.4 An approval counts once

```
approved -> preparing -> spent -> (ready written) -> installed | not installed | taken back
                 cancelled at any time before "leaving"
```

- **`spent` is written before `ready`.** After a restart the game goes on only with `approved` and `preparing`; for `spent` it looks at `ready`, `result`, `trial/` and `current.txt`. Spent and nothing to be found: "was interrupted, please approve again".
- A version that failed or was taken back goes into `blocked`. It can be approved again only through a second, red confirmation that says what happened the last time. So going back never leads to the same version being installed again by itself.
- An approval and an order are valid for 7 days. This also stops an old order that comes back with a restored Pelican backup.
- **Before `ready` is written, and every minute while it is there,** the game checks: does the person who approved still have the right Server and a confirmed link? Is the bot's stop switch off and the staff log working (for approvals from Discord)?
  Is there enough disk space? If not, the flag is taken back and the card says "on hold" and why. The webhook is asked every 10 minutes (3.5). Nothing is asked at round end itself, because `RoundEnded()` can't wait.

### 3.5 Stop switch, webhook

- `/clerk stop` and `clerkstop` hold back every update that was approved on Discord. Today the switch comes back on by itself with each restart [S `ClerkCVars.cs:29`; said so in `Docs/discord-bot-setup.md`], so the update itself would free a thief. New: the stop is kept in `data/clerk-stopped` until `clerkstart`.
- **Webhook:** in a channel of its own, used for nothing else. The game accepts an approval only after it has read the address with the **same pattern** as the script and asked Discord for it (GET, sends nothing). Allowed are `discord.com`, `discordapp.com`, `ptb.` and `canary.`, with or without `/v10`.
  Is it gone: updates are on hold, notice through the bot. Whoever has the address can delete the webhook without signing in [D Discord].

### 3.6 Without the bot

Command `serverupdate`, right Server, also in the panel's console: no argument = state; `check`; `install graveshift-41` (typing the name replaces the confirm click; for a blocked version `install graveshift-41 again`); `cancel`; `webhook` = test line.
Same methods as the card, written to the admin log.

### 3.7 Download and preparation

Started by the game through one small class (`UpdateHost`): `setsid nice -n 19 bash versions/<running>/fetch-update.sh`, all three streams redirected.
Cancel (`start.sh cancel graveshift-41`) and the start script end **everything that has the lock file open**, that is the script, `curl` and `unzip`. A stored process number could belong to somebody else after a restart. In order:

1. Lock. Code 7 (already running) = the game tries again in a minute. Delete leftovers, and the versions that are not on the list to keep.
2. **Space** (section 3.8).
3. `curl -q --proto '=https' --proto-redir '=https' --max-filesize ... -C - ... --url`: `-q` first, or a planted `.curlrc` in the server folder counts [T]. 8 MB/s, ends when nothing comes for 2 minutes, 5 tries. If the server refuses to continue a part: delete it and start afresh, once.
4. Size and SHA-256 as signed. If they are wrong and a part was continued: once from the beginning. A full disk ends it at once, without a part left.
5. Before unpacking: refuse if the zip contains links, absolute paths or `..`, or if the total of `unzip -l` differs from the signed unpacked size. The files are counted again after unpacking, because a zip can lie about sizes. Then into `versions/graveshift-41.new`, set the run flags.
6. `release-info.json` equals the signed list, `build.json` names this version, both scripts pass `bash -n` and their self-test, the needed .NET is in the image.
7. **`.verified` with the checksum, flush, then rename.** "Already there" counts only if `.verified` equals the approved checksum; otherwise the folder is fetched again (never the running one). `start.sh` compares it once more with `SHA256` in the order.
8. Delete the zip, and on **every** failure also `.new`.

Repeats after 1, 2, 4 ... minutes, at most five times; none for wrong checksum, contents, .NET or space. **Cancel deletes the prepared folder.**

**Trial copy.** If the database changes, the game writes `update/db` from the values **it started with** (a setting changed at runtime could send the password elsewhere) and runs `start.sh try-copy`: a complete `pg_dump` that is only counted.
Missing rights or a missing program show now, and size and time are known. `pg_dump` doesn't block a running game [D].

**New settings the owner lacks** are listed on the card by name, never with values. The config is never changed.

### 3.8 Disk space

- Above Pelican's limit Wings stops the **running** server, by force after a minute [S `W/server/listeners.go:49-56, 118`], and refuses every start [S `W/server/power.go:268-282`]. Then the script can't even send a message.
- **Correction: the limit can be known.** The panel offers it to the egg as `{{server.build.disk_space}}` [S panel `ServerConfigurationStructureService.php`, `EggConfigurationService.php:142-184`; not documented, not tried]. The egg gets one more line, `disk_limit_mb: 'disk_limit_mb = {{server.build.disk_space}}'`,
  and Wings writes the number into the config before each start, in MB, 0 = no limit. It replaces lines that begin with that word [S], so the line must be in the config once.
- Default in the game: **-1 = unknown, approvals are refused**, with a text that says what to enter.
- Counted with `du --apparent-size`, since Wings adds up file sizes [S `W/server/filesystem/disk_space.go:225-279`]. Needed: rest of the download + unpacked + copy measured in the trial x 1.2 + the present partial files + 1 GB for logs and replays until round end.
- Checked before the download, every minute while an order waits, and again by the script before the copy. Too little: on hold or not installed, with a message.

### 3.9 Players

| When | Where | Text (draft) |
|---|---|---|
| Ready | game chat, and the round's thread on Discord (no ping) | "A new version of the server is ready. It will be installed after this round. The server will be gone for a few minutes." |
| End screen | game chat | "The server restarts for the update after this screen." |
| Shutdown | disconnect text | existing `server-updates-shutdown` |

A copy longer than 3 minutes is named in the first line. If it is cancelled or held after the first line, one line says that it has been put off. `ClerkRoundSystem.OpenThread` is null during a round [S], so it gets a method `AddLine(string)`; that the bot may write in a locked thread is [A].

### 3.10 Shutdown

`ServerUpdateManager` does the rest: after the end screen, or when empty [S `ServerUpdateManager.cs`]. Needed there:

- `SetUpdate(bool, TimeSpan emptyDelay)` in a partial file: sets or takes back `_updateOnRoundEnd`, clears `_restartTime`, starts the check for an empty server. 5 minutes for our updates.
- **At the top of `DoShutdown` the mark `update/leaving` is written at once** (flush, rename). If that fails, an update shutdown doesn't happen; the server goes on and staff are told. From this moment Cancel answers "too late".
- One marked line in `Update()` reports the first call.
- **Trap:** `RestartRound` also runs at server start [S]. The flag is raised only after the first `Update()`, and only if the version differs from the running one.

**Crash, Restart in the panel, Stop: the update goes in at the next start** (owner's answer). The script can't check who approved, so **the game must delete `ready` when an update is cancelled or put on hold**, and write it again when the reason is gone.

### 3.11 As built (part 4)

- **Approving:** only a version that GitHub lists as published can be approved, also by typing its name. The signed files alone would also be there for a prerelease.
- **Database settings:** they count as they were when the server started, also if the updates are switched on later. If somebody has changed them since, the update waits until the next restart.
- **Over a trial:** `approvals.json` notes in `over_trial` that somebody has confirmed an update over a version on trial, so that this is not lost in a restart.
- **Order and restart flag** always change together: Cancel and hold delete `ready` first and then take the flag back; the other way round `ready` is written first. An order that is still there when the game starts is deleted and made anew after all checks.
- **Holds:** while an order waits, a short loss of the bot's connection or one unanswered question about the webhook takes nothing back. An answer that says no does.
- **Switching `watch` off** cancels what is approved.
- **`sudo`:** `install`, `cancel` and `webhook` are refused if an admin types them with `sudo`. The engine then shows no person, and the approval would count as one of the console, whose right is never asked again.
- **Rejected releases:** without our key anybody who controls the page on GitHub could make any number of them. So staff hear of the first, then of new ones in one line at most once a day, and `Found` never comes for them. The command lists them.
- **Branch and commit** from the signed file are shown. If the branch is another than that of the running version, a second confirmation is needed, because "prerelease" on GitHub is not signed.
- **Going back** ends every other approval that was given before (`went-back`), also one of a newer version that was still being prepared. The start at which an approval becomes "taken back" is the first one after going back, so nothing given later is touched.
- **Stop** in the panel is a SIGINT for the programs beside the game too. `UpdateHost` believes a failure only after 3 seconds without Stop, and after Stop nothing: approval and order stay as they are for the next start.
- **`clerkstop`** takes an order that was approved on Discord away at once, not only at the next check.
- **For part 5:** `ServerUpdateSystem` has `Found` and `Changed` (events), `GetReport`, `GetOverview`, `Ask`, `Install`, `Cancel`, `CheckNow` and `TestWebhook`. The card only shows a report and calls these.

### 3.12 As built (part 5)

- **Where:** `Discord/Updates/ClerkUpdateSystem`. Every 5 seconds, and early after `Found` and `Changed`, it compares what each card should say with what it says, and changes those that differ, at most every 20 seconds each.
- **Where each card is** stands in `data/updates/cards.json`: Discord server, tag, channel, message, closed or not. Not in the database: going back can load a copy from before a card, and then the bot would post it again and leave the first one with its button. Not in `update/` either, because a Reinstall deletes that. A card is closed once the version runs and has proved itself, or a newer one runs. A closed card comes back to life if the server goes back.
- **After a start** a card keeps its text until GitHub has answered, because its details can't be read from Discord. Once the version runs, the card is short: state, last approval, branch and commit.
- **Posted once:** the outbox repeats the same post with the same mark until it works. Not covered: the program is killed between the post and the file, or somebody deletes the file. Then there are two cards, and both work. If the file can't be written, the bot takes the new card away again and tries later.
- **At the end of the server** the card of a version that is ready says that it goes in at the next start, whatever the server ends for. It is prepared at each change, so Cancel and hold take it back at once.
- **Install:** `Ask` at the first click. At the second one the core checks everything, and `Install` gets the warning that was shown (`shown`). If another one counts by now, nothing is approved, and the person has to press Install again.
- **Cancel** is one click, no staff action, and works while the stop switch is on and without a staff log. It writes both of its lines into the staff log if that works, and into the admin log of the game in any case.
- **The buttons** only work in the channel of the setting. If it is changed, the old card loses its buttons and a new one is posted. A deleted card does not come back.
- **`/clerk check`** names the channel and missing rights, and below that the webhook, the disk limit and errors of GitHub.
- **New in `ServerUpdateSystem`:** `UpdateReport.Warning`, `UpdateOverview.RunningInfo`, and the last argument of `Install`. The logic is the same.

## 4. The start script

An ordinary parent of the game: console and Stop reach the game, and the script goes on after it [T]. The game runs in the foreground, in `( echo "$BASHPID" >update/game.pid; exec ... )`, so that its number is known although the image has no `ps`; ending it from outside and going on works [T].

```
loop
    end a download that is still running, take its lock, delete *.part copies
    server_config.toml missing, empty or unreadable?         tell, stay off
    go back, if update/go-back is there                      (section 6)
    ready there?                                             check it, install (4.2)
    on trial?     try-again there? two new tries. Then take one of two tries away; none left: tell, stay off
    make the marks, start the watcher, run the game, note its code in trial/ended
    Stop pressed?                                            give the try back, end
    leaving there?                                           give the try back; update: loop; uptime: end as today
    refused there?                                           give the try back, tell why; unreachable: loop; else stay off (wrong settings too)
    on trial?                                                counted as failed, wait 10 s, loop
    otherwise                                                end with the game's code; Pelican does what it does today
```

After it went off, Pelican starts the script once more by itself. A start within 30 seconds of that ends at once (mark `off`), so the game doesn't run again.

### 4.1 Cut off at any point

| Killed during | State | Next start |
|---|---|---|
| Download, unpacking | `.part` or `.new` | the game continues, nothing in use was touched |
| Copy | `ready`, `.part` | `.part` deleted, copy from the beginning |
| After the copy, before the switch | the same, old name in `current.txt` | again, one more copy with a new name |
| After the switch, before cleaning up | names are equal | puts `trial.new` in place, deletes `ready`, `leaving`, `result`, **`db`**, starts the new version |
| First start of the new version | one try used | second try. If the version had started and `trial/ended` has no code (forced end, power cut), the try is given back. After 5 times in a row staff get one message, since it may be too little memory |
| Going back | `go-back` still there | continues; the new database is empty or complete (section 6) |

- **After every failed write of `current.txt` the script reads it again** and goes by what is there. The rename may have worked although the flush failed [T].
- **Stop also kills the small programs the script is just using** (`mv`, `tr`, `sync` ...), and bash goes on with the next line. So the steps that belong together (switch and marks, going back, summary, refusing an order) run in a subshell that ignores SIGINT,
  and everywhere else the script asks whether Stop was pressed before it draws a conclusion, tells anybody, or starts the game. Tried with Stop before and after every step.
  Bash 5.2 has a fault here: with two `$( )` in one command it loses a Stop that comes during the first, or breaks off [T]. So the script never has two in one command outside a subshell.
- **Stop during the start of a version on trial** never uses up a try, also when the game doesn't end within Pelican's 10 seconds: the watcher notes it.
- **Stop** during script work: SIGINT also reaches `pg_dump`, because `timeout` is called with `--foreground`. Without it `timeout` makes a process group of its own [T], which `tini -g` doesn't reach [A]. After 10 seconds Pelican kills [S].
- The script never prints "Server Version", the text by which Pelican sees that the server is up [S].
- **A newer script** is taken over only from a proven version, only with a higher `SCRIPT_VERSION`, after `bash -n` **and** `bash new/start.sh self-test` (reads the real files, changes nothing). The old one stays as `start.sh.before`; the guide says how to use it.

### 4.2 The database copy

- Before it: space again; `CONFIG` in the order (checksum of the `[database]` lines) must equal the present file, or it is "not installed: the database settings were changed".
- `timeout --foreground LIMIT pg_dump --no-owner --no-privileges --lock-wait-timeout=60s --dbname="keepalives_idle=30 keepalives_interval=10 keepalives_count=3"`, with LIMIT = three times the measured trial, at least 10 minutes. Name, user and password come from the environment.
  Without this a locked table or a silent network means waiting for ever while the players are already gone [T].
- Good only if: exit code 0, readable to its end, closing line there. Its checksum goes into `trial/info`.
- **The script chooses the name, one that is not in use.** With a time from the order, an old order out of a restored backup could replace or delete the good copy.
- **No `PG...` variable of the panel reaches `pg_dump`.** Only the values from `update/db` count.
- **Failed: not installed.** The `.part` file and `update/db` are deleted at once, the old version starts, staff are told.
- **Old copies never go during a trial** or when a new copy is made, but at each start of a version that is not on trial: more than three, or older than 90 days (`COPY_DAYS`). The newest and the one named in `trial/info` stay. This also holds after a Reinstall and after going back.
  Repeated attempts can't push out good copies, since a failed one leaves nothing. The lists of section 6 go after the same time, `db-error.log` after 7 days.
- The **same major version** of `pg_dump` as the server's [D]; the release brings several.
- Error output goes to `update/db-error.log` (mode 600), the console only shows our own sentence. `psql` with `-v VERBOSITY=terse -v SHOW_CONTEXT=never`. Otherwise a row with player data can appear in the console.
- Password only in the environment of the child, never on a command line.

**Encryption.** Without a setting both the game (Npgsql, `Prefer` [D]) and `pg_dump` (`prefer` [D PostgreSQL]) fall back to no encryption and don't check who answers. New setting `database.graveshift_ssl_mode` (`prefer`, `require`, `verify-full`) with an optional root certificate, used by both (section 13).

**Privacy.** The copies contain addresses, hardware numbers and notes in plain text, readable for everybody with file rights, and contained in the panel's backups. The guide tells the owner to exclude `data/database-copies` and `update` from backups. Erasing a player shows a line that copies still contain them. They go after 90 days.

## 5. A version that doesn't start

### 5.1 What counts

Exit codes don't help: failed starts can end with 0 [S], and after 5 failed round starts the server also shuts down with 0 [S `ServerGameTicker.RoundFlow.cs:428-433`, `CCVars.Game.cs:381`]. So during a trial **everything counts as failed except Stop, `leaving` and `refused`.**
The engine's console command `shutdown` therefore uses up a try. The console says so, and the trial goes on.

- `not-started` is deleted by the game at the first `ServerUpdateManager.Update()`: migrations and first lobby have worked by then [I].
- `not-proven` is deleted after **10 minutes of running and one round that has run for 5 minutes.** An empty lobby at night proves nothing.
- Second failure: message, off. **It does not go back by itself.** The message says where it ended: at the start, in the lobby, in the round (the game writes `trial/where`).
- An empty file `update/try-again` gives two more tries, for example after a crash that had nothing to do with the version. Without it going back would be the only way out, and that loses data.

**A trial can't block a repair.** A version may run without anybody being able to start a round; then it never becomes proven. So:

- While on trial no order is written and nothing is cleaned up. Install answers "wait until this version has had its first round".
- After 10 minutes of running, staff can install another version over it with a second, red confirmation.
- `trial/info` then keeps `PREVIOUS` (the last **proven** version) and its copy, if there was one. If there was none, the new copy is the right one, since the database hadn't changed. So the way back never leads to a version that was not proven.

### 5.2 Checks before the database is changed

At one marked place before `MigrateAsync` (`ServerDbPostgres.cs:46-57`), PostgreSQL only:

| Check | If not |
|---|---|
| Can the database be reached? It waits up to 10 minutes, asking every 5 seconds. A wrong password, user or name doesn't wait, see below | reason `unreachable`: **no try is used**, one message "the database can't be reached", and the script starts the same version again, so it goes on waiting until the database is back or Stop is pressed |
| Has `server_config.toml` a mistake? (since 2026-12-29, `ConfigFileCheck`, before the database is opened) | reason `wrong-config`: **no try is used, the server stays off**, and the console names the mistake. Also without `start.sh` the game ends with code 1 |
| Does PostgreSQL say that a setting is wrong? (since 2026-12-29) | reasons `wrong-login`, `no-database`, `no-rights`, and `cannot-change` while it makes its steps: **no try is used, the server stays off**, and the message says what to check |
| Does the database have steps that this version doesn't know? | reason `newer-database`. Covers an old release through Reinstall, a restored backup, and a name changed by hand in `current.txt` |
| On trial: is it the same database (checksum of host, port, name) as in `trial/info`? | reason `other-database`. Also covers settings from `ROBUST_CVARS` or `--cvar`, which win over the file [S `BaseServer.cs:200-207`], and a lost config that would mean SQLite |
| On trial: are there steps to do, but `COPY=none`? | reason `no-copy`. The version's own list decides, not the word of the release |

The reason goes into `trial/refused` or `update/refused`. The game ends without having touched the database (with `cannot-change` finished steps stay), the script says it on Discord and, except for `unreachable`, stays off. A setting `database.graveshift_allow_newer = true` switches the second check off, for somebody who knows what he does.
The check for `other-database` runs before the choice between PostgreSQL and SQLite.

As built (`CS/_GraveShift/Database/`):

- `DATABASE` in the order and in `trial/info` comes from `DatabaseGate.Identity`: the SHA-256 of `postgres`, host in small letters, port and name, each on its own line. For SQLite it is `sqlite` and the path. **Part 4 must use this method.**
- Only the check for `newer-database` also runs without `start.sh`. Then nothing waits and no file is written, and a missing database is made by the game as before. Under `start.sh` a missing database counts as a wrong name: `no-database`, without waiting.
- **Wrong settings** (the owner's decision of 2026-12-29). PostgreSQL's own code decides, so that a database that is only away is never taken for a wrong setting:

  | Code | Reason | Settings to check |
  |---|---|---|
  | class 28: `28P01` wrong password (or no such user), `28000` user missing, may not log in, or not let in by `pg_hba.conf`. Also when PostgreSQL wants a password and none is set, which Npgsql finds out itself | `wrong-login` | `pg_username`, `pg_password` |
  | `3D000` no database with this name | `no-database` | `pg_database`, `pg_host`, `pg_port` |
  | `42501` the user may not connect, or not read the list of steps | `no-rights` | `pg_username`, `pg_database` |
  | `42501` while the steps are made: the user may read, but does not own the tables or may not make new ones | `cannot-change` | `pg_username` |
  | `57P03` and all of class 57, 08, 53 and 58, no answer, host not known | waits 10 minutes, then `unreachable` | |
  | everything else, such as `55000` (takes no connections at the moment) or no encryption where it is wanted | `unreachable` without waiting, and the script tries again, as before | |

  On trial the try is given back, the version isn't blocked, and the message says that the update is not the reason: the settings are not part of an update. After Start the trial goes on. Only `cannot-change` doesn't say so, because the new version may want to change more than the old one.
  On trial a wrong host, port or name is found by `other-database` first, before PostgreSQL is asked. Its message says what to check too. So `no-database` on trial can only mean that the database was renamed or deleted in PostgreSQL, and the message says that instead.
  With several hosts in `pg_host`, the server waits if at least one of them can come back by itself.
  Host, user, database and password are in no message, neither on the console nor on Discord; only the names of the settings are.
  A version from before this change writes `unreachable` for all of it, and the script goes on trying. A script from before (`SCRIPT_VERSION` 2) doesn't know the new words: it stays off and says "it refused to use the database".
- Without `start.sh` all this stays as it was: the error itself comes out, and a missing database is made.
- The game ends with code 1, after Stop with 0.
- **Withdrawn steps** don't count as unknown: `DatabaseGate.WithdrawnSteps`. Until now it is one, `20250705002611_SpiderFriend`, which Goob had from 2025-07-13 to 2025-09-10. It has only made a table that nothing uses.
  It is the only step since 2022 that was on Goob's `master` or ours and is gone today [S]. Two steps that only official builds have (`20250314222016_ConstructionFavorites`, `20260118084629_OrganMarkings`) stay unknown on purpose: such a database doesn't fit ours.
- `trial/migrating` is made before the first step and **stays there after success**, until the next start. The script counts from the start of the game, so if the mark went away, it would end a healthy version right after long steps.

**Time limits.** A single command normally ends after 30 seconds [D Npgsql], and each step has its own transaction [D], so a long step would fail at every try with earlier ones already applied. For migrations the limit becomes 60 minutes.

### 5.3 Hangs

A small watcher runs in the background beside the game, with its streams closed, and ends with it. The game stays in the foreground.

| Case | After | What happens |
|---|---|---|
| `not-started` still there | 11 minutes, since the game itself waits 10 for its database and reports that | message: it has been starting for more than 10 minutes, the server waits up to 30, or 2 hours |
| the same | 30 minutes, or 2 hours if the game had to change the database (`trial/migrating`, from the first step until the next start). Both count from the start of the game | message, then the game is ended; counts as a failed try |
| `leaving` there, but the game hasn't ended | 3 minutes | SIGINT once more (a second one ends it at once [S]), after 10 seconds SIGKILL; the update goes on |

Ending it during a step loses only that step [D, I]. Staff have heard of it before.

### 5.4 The message

> **The server is off.** The update to **graveshift-41** ended early twice, the last time in the round. The console of the panel says what to do. Please do **not** press Reinstall.

- **The script ends only when the message is out.** Otherwise it stays, tries every minute, after 10 minutes every 5, and Stop works. If it ended first, Pelican would stop after the second time and nobody would ever hear of it [T].
- Answer 401 or 404 (webhook deleted): no more tries, the console says so without the address.
- The same message at most once an hour. The game later edits the card from `result`, `trial/` and `current.txt`.
- Also told: wrong name in `current.txt`, missing config, all reasons in 5.2.
- When the script ends, Pelican starts it once more, it finds the same state, ends, and Pelican stops because that is less than 60 s later [I]. With `timeout: 0` on the node this would go on for ever (section 12).
- **Not covered:** Pelican refuses the start (disk limit), no network, node down. For that a check from outside is needed; the owner has one.

## 6. Going back by hand

1. Stop the server, if it is not off already. 2. **Files**, folder `update`: create an empty file `go-back`. 3. **Start**, and watch the console.

Without a copy only `current.txt` changes. With one:

1. The checksum of the copy must equal `trial/info`, `gzip -t` must pass, the closing line must be there.
2. A **new** database is made. The one in use is not touched, so this step can be undone.
3. A list of what will change is written to `data/database-copies/<time>_going-back.txt` (mode 600, it holds players' data and goes after 90 days like the copies): staff, bans and account links that were added, changed or removed since the update.
4. Loading, all or nothing:
   ```
   { echo 'BEGIN;'; gunzip -c "$copy" && echo 'COMMIT;'; } | psql -X -q -v ON_ERROR_STOP=1 -f -
   ```
   **Not** `psql -1`: that commits when its input ends, even if `gunzip` broke off. A copy cut at 60 % left 3 half tables that the next start took for complete [T]. With `COMMIT` as the last line it leaves 0 tables [T].
5. Afterwards the number of tables and the rows in `__EFMigrationsHistory` must match the copy. Only then the old version goes into `current.txt` and **after it** the new name into `server_config.toml` (old file kept). Cut off in between, the old version meets the newer database and refuses (5.2).
   The other way round the new version would run on the old copy and change it. If the config can't be written, `current.txt` is put back.
   Steps 1 to 5 also run if the owner has already written the old version into `current.txt` himself.
6. `result` says "taken back", the version goes into `blocked`, `ready` and `leaving` are deleted. **Staff actions on Discord stay stopped until `clerkstart`**, because dismissed staff and removed links are back. `trial/db` with the password is deleted. A second request says that it was done already.

- **Lost:** everything since the update, if the database had changed: playtime, characters, coins, bans. **Back again:** old staff rights, lifted bans, removed links. Console, message and guide say so.
- If the database settings come from the environment and not from the file, the old version finds the changed database and refuses to start (5.2). The console says what to change.
- "The game may not make a database" (prints the one line for the owner) and "the database can't be reached" are two different messages.
- If going back isn't possible, the console says why **and that deleting `go-back` starts the server as before**.
- The unused database stays. The guide has one line for deleting it later.
- By hand: the bundled `psql` must be used. A newer `pg_dump` writes `\restrict` lines that an older `psql` may not know [T for version 16, A].

## 7. The release workflow

`.github/workflows/graveshift-release.yml`. What it makes is written at its top and in `Tools/_GraveShift/make_release_info.py`; the owner's part is in [release-signing-setup.md](../release-signing-setup.md).

**The public key decides which kind of release it is.** It lies in `Tools/_GraveShift/pelican/release-key.pub`; part 4 compiles this file into the game. `egg-install.sh` has a copy, because it is pasted into the panel.
`make_release_info.py set-key` writes both, and every release and every test of the scripts stops if they differ. A second key may follow in the file, for changing it; the first one is the one that signs.

- **Empty:** a normal release as before, in every detail except two: the job that publishes can't build, and the actions are fixed by commit number. Nothing for automatic updates is in it, and the release text says so.
  Once a signed release is published or a key is on the default branch, such a release needs the tick `without_signature`: otherwise choosing the wrong branch would be enough to get around the signature.
- **A key:** all or nothing. `prepare` looks at the key and notes what has to be in the release, `scripts` tests the scripts, `build` makes and tries the files, `publish` signs after the owner's click.

**Prepare** (`contents: read`, `actions: read`) runs no code from outside except PyYAML, fixed by checksum. It stops if

- this release, a newer one or its tag is already there. Releases with a signature that isn't ours don't count, so a made-up high number blocks nothing. Looked at again right before publishing, because a run can wait for days or be started again;
- the environment `release` is missing or asks nobody for approval, or the private key can be read outside it;
- `start.sh` differs from the one in the signed release before, but `SCRIPT_VERSION` is not higher.

Then it notes the **facts**: checksums of everything in `release-info.json` and of the PostgreSQL programs, and the version of the engine, all from the project and the fixed images. It writes into the summary what the owner approves.

**Build** (`contents: read`, `persist-credentials: false`), with a key:

1. Takes `pg_dump`, `psql`, `libpq.so.5` and the licences out of the images `postgres:<major>-trixie`. **The one list of versions is `pelican/images.txt`** (14 to 19, together 11 MB). Nothing in these images is run.
2. Leaves `Content.Client.zip` out of the server zip if `client_download = github`: it is never handed out then [S]. With `server` it stays in, and the release has no `SS14.Client.zip`, since nothing signed would say which one is right.
3. Adds `build.json`, `release-info.json`, `start.sh`, `fetch-update.sh`, `Tools/postgres/<major>/`, and writes `graveshift-update.json`.
4. Checks them like `publish` does, and installs them once with the real `egg-install.sh` and `fetch-update.sh`.
5. **Runs the finished zip** (step "Try to run it", at most 20 minutes, before the checksums are noted). If it fails, nothing is handed over, nobody is asked for the click, and nothing is published. There is no switch to leave it out.

**What the trial does.** `tests/try-game-in-image.sh` starts PostgreSQL 17 and runs `tests/try-game.sh` in the image of the live server, held as Pelican holds it [S]: not root, read-only image, 100 MB `/tmp`, 6144 MiB.
Both images come from `images.txt`. The two containers share a network without a way out, so the game reaches neither GitHub nor Discord nor the hub. With the real game, `egg-install.sh` and `start.sh` it proves:

- Reinstall, first start on an empty database, the right version in the answer to the launcher, Stop with code 0 within 10 seconds;
- an update of an older database with a real copy; afterwards the database has all steps. The older one is `tests/older-database.sql`, the empty database of graveshift-9. **Never renew it**, so that there is always a step to make;
- a new version that is killed twice on trial stays off, the console and the played Discord say so, and the second start by the panel ends at once;
- `go-back` loads the copy into a new database, and the version before runs on it. What was written after the update is only in the old one;
- a version that can't start stays off after two tries, and going back without a copy leaves the database alone.

**With `client_download = server`** the game works through the 1 GB client zip before it answers `/info` for the first time, and the version in the answer is a checksum over the client, not `graveshift-N` [S `StatusHost.Handlers.cs`, T].
So the trial waits up to 7 minutes once and looks for `acz`, `version` and `manifest_hash`. At the later starts it asks with `can_skip_build=1`, because the client is the same. The version in use is read from `versions/current.txt` in both cases.

**Not in it:** a round, the buttons on Discord, approving in the game, the download (`try-release.sh` plays that), and a really different older version: it is the same game under another name.
It took 2.5 to 4.5 minutes here. On GitHub about 5 to 6 minutes more for each signed release and 2.2 GB of disk are expected [A]. With `client_download = server` it took 5.5 minutes here on a busy computer and needs 1 to 2 GB more. If the owner's PostgreSQL changes, change `POSTGRES_VERSION` in `try-game-in-image.sh`.

**Publish** (`contents: write`, environment `release`): gets the files by the number of the upload and compares their checksums with those of the build job, then calculates everything again and compares it with the facts:
`build.json` and `graveshift-update.json` letter by letter, `release-info.json`, the scripts and the PostgreSQL programs. It signs with `openssl dgst -sha256 -sign`, checks the signature against the key **in the project**, publishes with GitHub's own program `gh`
(draft, upload, publish, so it goes together with immutable releases [S]). It runs nothing that was built, and no action that isn't GitHub's own.

- The private key is the secret `RELEASE_SIGNING_KEY` of the environment `release`, with the owner as required reviewer and only allowed branches. A job gets it only after his click; this exists for public repositories [D GitHub]. "Prevent self-review" must stay off, since he also starts the workflow.
- .NET reads the format that `openssl` writes **only with `DSASignatureFormat.Rfc3279DerSequence`**; without it a good signature counts as wrong [T]. Part 4 needs a test for it.
- **The tag** can only be on the commit that was built if the workflow files there are the same as on the default branch; otherwise GitHub refuses it with 403 [D `gh`, action-gh-release]. That is the case as long as the branch isn't merged, so until then the tag points to `master`, as it always did. Only this refusal moves the tag, not a failed upload.
  The right commit is in the release text, in `build.json` and in the signed file. **The game must never go by the tag's commit.**
- All actions by commit number, all images by `@sha256:`.
- **The tests of the scripts** have a workflow of their own, `graveshift-update-scripts.yml`: with each push that changes one of these files, in four parts. The release calls it too. What has passed once is not tested again, as long as the checksum of the files is the same.
  In it a whole release with a made-up game is also made, signed and installed in the images of the panel and of the install script (`tests/release.sh`).
- **How the jobs hang together** (needs, conditions, permissions, secrets, what is handed on) is checked by `tests/release.sh` too, because running the steps alone doesn't show a mistake there.
- **What remains:** somebody who takes over the owner's own GitHub account can approve that too. Somebody with write access can change the workflow itself; the owner sees changed files in the summary before his click.
  And **the game's own DLLs are only as honest as the build job**: a bad NuGet package could change them, and nothing notices. `packages.lock.json` with `dotnet restore --locked-mode` would make this harder; the project doesn't have it.

## 8. Settings

`Content.Goobstation.Common/_GraveShift/Updates/UpdateCVars.cs`, `SERVERONLY`, explained in `Resources/ConfigPresets/server_config.toml`:

| Setting | Default | |
|---|---|---|
| `graveshift.update.watch` | `false` | the main switch |
| `graveshift.update.webhook` | empty | also `CONFIDENTIAL`. Without a working one approvals are refused |
| `graveshift.update.disk_limit_mb` | `-1` | written by Pelican; -1 = unknown, approvals refused; 0 = no limit |
| `graveshift.update.empty_minutes` | 5 | |
| `graveshift.update.download_kb_per_second` | 8192 | 0 = no limit |
| `discord.update_channel_id` | empty | empty = no cards, the command still works |
| `database.graveshift_ssl_mode`, `..._root_certificate` | `prefer`, empty | |
| `database.graveshift_allow_newer` | `false` | |

Fixed in code: 10 minutes between checks, two tries, trial of 10 minutes and one round, three copies and 90 days (`COPY_DAYS` in `update/settings`), 7 days for an approval, 1 GB reserve, the limits in 5.3.

## 9. Files

```
Content.Goobstation.Common/_GraveShift/Updates/UpdateCVars.cs
CS/_GraveShift/ServerUpdates/ServerUpdateManager.GraveShift.cs       partial: SetUpdate, first Update, leaving
CS/ServerUpdates/ServerUpdateManager.cs                              three marked lines (delay, first call, leaving)
CS/_GraveShift/Database/DatabaseGate.cs, DatabaseGateHost.cs, UpdateMarks.cs      the checks of 5.2, the end of the game, the files shared with start.sh
CS/_GraveShift/Database/PostgresSettings.cs                          address and encryption of the database, for the game and the copy
CS/Database/ServerDbPostgres.cs, ServerDbManager.cs                  marked lines: gate, time limit, encryption
CS/Database/ServerDbManager.GraveShiftUpdates.cs, ServerDbBase.GraveShiftUpdates.cs      applied migrations, PostgreSQL version
CG/_GraveShift/Updates/
    ReleaseInfo.cs, ReleaseSignature.cs, ConfigKeys.cs               pure
    ApprovalState.cs                                                 the states of 3.4, pure
    IReleaseSource.cs, GitHubReleases.cs                             the only place that talks to GitHub
    IUpdateHost.cs, UpdateHost.cs                                    the only place with files and processes
    IUpdateWebhook.cs, DiscordUpdateWebhook.cs                       the only place that talks to the webhook
    UpdateVersion.cs, UpdateReport.cs, DatabaseChange.cs             a version, what staff see, the table in 3.2
    ServerUpdateSystem.cs (timer, approving, files, notices), .Watch.cs, .Prepare.cs, .Trial.cs, .Players.cs, .Texts.cs, ServerUpdateCommand.cs
CG/_GraveShift/Discord/Updates/ClerkUpdateSystem.cs, .Texts.cs       card and buttons
CG/_GraveShift/Discord/Core/ClerkSystem.Setup.cs                     stop switch kept in a file
CG/_GraveShift/Discord/Rounds/ClerkRoundSystem.cs                    AddLine
Tools/_GraveShift/pelican/start.sh, fetch-update.sh, egg-install.sh, release-key.pub, images.txt, fetch-image.sh, postgres-programs.sh, publish-release.sh, tests/;  Tools/_GraveShift/make_release_info.py
Resources/Locale/en-US/_GraveShift/updates/updates.ftl, .../discord/updates.ftl
Resources/ConfigPresets/server_config.toml, .gitattributes, .github/workflows/graveshift-release.yml, graveshift-update-scripts.yml
Content.IntegrationTests/Tests/_GraveShift/Updates/
Docs/server-updates-setup.md, Docs/discord-bot-setup.md (stop switch)
```

No new table and no migration. The egg's YAML doesn't go into the repository: it contains a private address. How it is made: section 10.

### 9.1 The install script (Reinstall)

**Everything is checked first, deleting comes last**, with a `trap` that removes its working folder on every way out. It refuses, and leaves the server as it was, if:

- **Release** is empty, `latest` or not `graveshift-<number>`. `latest` would fetch the same broken release again.
- size, checksum or unpacked size differ from `graveshift-update.json`, or the signature is wrong or **can't be checked because `openssl` is missing**. An empty file `data/updates/allow-unsigned` allows that once. Only while the key in the script is empty is the signature left out,
  so **as long as it is empty, the workflow makes no release that this script would take**;
- `data` or `data/updates` is a link, since the install script runs as root;
- the release lacks files, `start.sh` or the PostgreSQL programs;
- `data/updates/last` says that the last update changed the database and another, lower version is asked for. The text explains going back. An empty file `data/updates/allow-reinstall` allows it once.

**The new version goes in first and the old files go last**, so if it is cut off, the old or the new version can still be started.

**A refused Reinstall ends with code 0**, as long as there is something to start. Wings (since v1.0.0-rc.2) reports every other code to the panel as a failed install, and then the panel allows neither Start nor Files until a Reinstall works;
"Toggle Install Status" doesn't help, it only offers another Reinstall [S panel `Server::isInConflictState`, `ToggleInstallService`]. So a typing mistake in **Release** would have kept the live server off. The price: the panel says "installed" in both cases, only the console says `NOT INSTALLED`.

**Half-finished changes are safe** (`test_half_changed`, and tried with the real game on PostgreSQL 17 [T]):

| Install script | Start command | Release | What happens |
|---|---|---|---|
| old | `./Robust.Server` | signed, also through `latest` | works as before, without automatic updates. It does change the database, without a copy |
| old | `bash start.sh` | signed | the same. `start.sh` finds no `versions/current.txt`, but `Robust.Server.dll` beside it, says so and starts the game directly |
| old | `bash start.sh` | from before the signature | **does not start**: there is no `start.sh`. Set the start command back |
| new | any | `latest`, or from before the signature | `NOT INSTALLED`, nothing is touched, and what was there starts with the command from before |
| new | `./Robust.Server` | signed | works with everything. The install script leaves a small script with the name `Robust.Server` that calls `start.sh` |
| new | `bash start.sh` | signed | the goal. Without the line for the disk limit the server runs, `serverupdate` says that the limit is not known, and approvals are refused |
| new, cut off while the old files are deleted, and later `current.txt` is lost | any | signed | stays off and names the installed versions. `start.sh` looks into `Robust.Server`: if that is the small script, it is no old installation, even if `Robust.Server.dll` is left over (otherwise it would start itself without end) |
| old, after a newer release has changed the database | any | older | the game refuses with `newer-database` and leaves the database alone |

It keeps `server_config.toml`, `data` **and `logs`**, the evidence after a failed start. A Reinstall removes the previous version, so **after a failed update go back first**.

## 10. The first change, for the owner

**The steps are in [server-updates-setup.md](../server-updates-setup.md); that page counts.** Here only stands why they are in this order.

1. **Pin `Release` first.** The old egg has `latest`, and once a signed release is out, a Reinstall would change the database without a copy (9.1, first row).
2. **The copy of the database is made by hand, with the server stopped.** At the first change `start.sh` makes none: a copy belongs to an order of the game, and a Reinstall has no order [T]. This copy is the only way back to graveshift-9.
   It is practised before, by loading it into a second database. The same database can then serve the trial server.
3. **Import the egg, set Release, add the config lines, Reinstall.** Until here the old start command still works in every state (9.1).
4. **The start command comes last**, after `Installed graveshift-N` was seen in the install log. The panel says "installed" also after a refusal.
5. **`watch = true` only after `serverupdate`, `serverupdate webhook` and `/clerk check` were right.** `serverupdate webhook` works while `watch` is off.

**The first start is no trial**: there is no version to go back to. So `go-back` says that there is nothing to take back, and going back to graveshift-9 is done by hand: load the copy into a new database, change `pg_database`, old start command, old egg, `Release`, Reinstall.
After that the database has another name, so the guide says to use it in every later command, and to rename the older copy before a second attempt. If the server has run between the copy and the change, the copy is made again.
The start command is changed **before** the old egg is imported, because that egg doesn't know `bash start.sh`, and the page Startup then only shows it without offering another one [S].

**The egg file.** It is made from the owner's export outside the repository, since the export holds a private address. It keeps the uuid, the images, the variables, Stop and the words `Server Version`, which the game prints when it is up and no script of ours prints. New in it:

- the install script, letter by letter from `pelican/egg-install.sh`;
- two start commands: `With updates` (`bash start.sh`, first, so the default of new servers) and `Old command` (`./Robust.Server`). Both work (9.1), and only with both in it does the page Startup offer a choice to a server that still has the old one [S];
- the line `disk_limit_mb` for the config;
- `graveshift-NUMBER` as the default of `Release`: the panel accepts it, the install script refuses it.

**What the panel does** [S, source of the panel and of Wings, December 2026; not tried on a panel]:

- An import looks for the uuid and overwrites that egg. Variables are matched by the name of their environment variable, others are deleted. The start command and the values are kept on the server itself, so they stay. A variable for which a server has no value gets the default.
- `Release` can't be changed on the page Startup, because it is not editable for users; in the admin area it can.
- `{{server.build.disk_space}}` is the limit in MiB, or converted (10240 becomes 9766) if the panel is set to count in MB.
- The parser `file` replaces each line that begins with the word, without spaces in front, and never adds one [T with the real parser of Wings].

**From then on:** Reinstall is not the first thing to try. If the GitHub account may have been stolen, don't press it at all. A message in the webhook's channel with a link or a request to sign in never comes from the server.

## 11. Test plan

### 11.1 The scripts, in bash (`tests/run.sh`)

A fake `Robust.Server` that does what a file tells it, fake `pg_dump`, `psql`, `curl`; for the copy and the way back also a real, throw-away PostgreSQL.

- Normal start; console line and SIGINT arrive; arguments and environment unchanged; password not in the game's environment.
- Update without and with a copy; bad names and values in every file; order without `leaving`: **installed**, also after a crash and Stop; `leaving` without order, and an order that the game took away: nothing is installed.
- Copy: error code, half file, wrong major version, **locked table**, too little space. No `.part` and no `update/db` stay behind. Three failed attempts leave the older copies alone.
- **Going back with a copy cut off at 1, 60 and 99 % and with a wrong checksum**: 0 tables, old state, next start the same. Going back, start, 6 empty minutes: nothing is installed. Without the right to make a database, database unreachable, killed in between.
- Failures: code 0 without a mark, **code 0 five times after a good start**, 134, crash in the lobby and in the round, **game that hangs at the start and at the end**, forced end, database away for 5 and for 15 minutes, all reasons of 5.2.
- **Second order during a trial**; version 3 over version 2: PREVIOUS stays version 1 and its copy.
- **Discord silent, refusing, webhook deleted**, address from `ptb.`: exactly one message, or the script stays; Stop ends it.
- `current.txt` renamed but the flush fails. Full disk (small `tmpfs`).
- **Stop before and after every step**, also in the programs that only read: no game starts, nobody is told, and the next start goes on. Variables of the panel (`DB_NAME`, `PG...`). A folder instead of a file. An old order with a copy that is still there. PostgreSQL with a password and encryption.
- **Which PostgreSQL:** `TEST_POSTGRES` says where it is, and the tests ask it for its version. `TEST_PROGRAMS` (a folder from `postgres-programs.sh`) makes them use the programs that travel in a release instead of those of the computer.
- With `TEST_ALL=1` a skipped test is a failure. **The workflow must set it**, or it stays green without ever testing the way back.
- Killed at every point: each `mv`, `sync`, `unlink`, `cp` kills the script at the n-th call, for all n.
- `fetch-update.sh`: interruption, wrong size and checksum, server without ranges, limit, wrong version, **folder there with another checksum**, zip with a link, with `..`, larger than claimed, `.curlrc`; Cancel ends all children; still running at the switch; an approved version is not cleaned away.
- `egg-install.sh`: every refusal leaves the server as it was.
- Passwords, webhook address and contents of rows never in the console, with a forced `psql` error. `shellcheck`.

### 11.2 The game, with the fake Discord (`ClerkTest`, `FakeClerkDiscord` [S])

`IReleaseSource` and `IUpdateHost` get fakes, time comes from `TestClock`.

- Pure: list of releases, signature (good, missing, wrong, second key, another version's), migrations, changes, settings, **every step of 3.4 followed by a restart**.
- Card once per release; rights; confirm by somebody else, too late, with exchanged contents.
- **`clerkstop` at each stage; Cancel while stopped and without a staff log; the stop outlasts an update; the approver loses the right Server before round end; webhook gone before round end; order older than 7 days.**
- `RoundEnded()` false without an order, after Cancel, on hold and when `leaving` can't be written; true with an order. Start with a stored approval must not shut the server down. Empty server: 5 minutes, a joining player stops that.
- `not-proven` stays without a round. Install over a version on trial needs the second confirmation.
- PostgreSQL: the gate of 5.2, applied migrations, time limit. A test compares the Python rule for names with `GetMigrations()`. `DatabaseGatePostgresTest` leaves itself out without `GRAVESHIFT_TEST_POSTGRES`. The workflow
  `build-test-debug.yml` starts a PostgreSQL and sets it, but only runs for pull requests and on `master`. **For a release from another branch without a pull request, run these tests by hand first.**

### 11.3 The whole chain, with the real packaged game (part 6)

Done here on 2026-12-29 with PostgreSQL 17 with a password, a database of 478 MB, and stand-ins for GitHub, Discord and Wings (6144 MiB, disk check at 10240 MiB, SIGINT to all, SIGKILL after 10 seconds). No players, mostly the map Empty [T]:

| What | Result |
|---|---|
| Change from graveshift-9 to the first signed release | config, `data` and `logs` stay byte for byte. Reinstall 11 s and a download of 75 MB. The server folder shrinks from 1256 to 331 MB |
| Update with a database step | gone for about 38 s, of which the copy 4 s. The copy: 77 MB |
| Stop, kill and restart of the panel during download, copy and database step, and 8 rounds at random moments | the next Start always went on and ended on the new version with all steps and a whole copy |
| Release that breaks at the start, before and after its database step | two tries, then off, one message. `try-again`, `go-back` and `install ... again` work |
| Going back with the copy | 50 to 55 s, also after a kill while loading. Links, standing, playtime and staff rights are the same |
| Back to graveshift-9 with the copy made by hand | works |
| Too little space | on hold, goes on by itself within 10 minutes |
| Peak of memory and disk | 2577 MB with a round, 1116 MB with three versions |
| Stop | 0.2 s empty, 1.8 to 2.6 s with a round. During a database step the full 10 s, then the kill, without harm |

The time on an empty server was shortened with `empty_minutes`, rounds ran with `game.auto_pause_empty=false`, and the database step was made up for the trial.

### 11.4 By hand, before it goes live

1. On a second server in the panel with its own database: first change, update with and without a database step, Stop while unpacking, a release broken on purpose, going back. **Without a successful trial of going back the feature stays off.**
2. The database steps on a **restored copy of the real database**, with the time they take. Players' data stays on the owner's machines.
3. On the test Discord: card, line in the locked round thread, webhook.
4. How long the server takes to stop (10 seconds are allowed), and a copy of the real database.

## 12. What we need from the panel and the database

| What | Where | Why |
|---|---|---|
| **Disk limit** of the server, and used now | server page | **needed, not optional.** About 4 GB at the peak with the bundled client, clearly less without; plus `data/` and copies [A] |
| Major version and size of PostgreSQL | `SELECT version();` and `SELECT pg_size_pretty(pg_database_size(current_database()));` | which programs go into the release; time and space of a copy |
| May the game's user create databases? | `SELECT rolcreatedb FROM pg_roles WHERE rolname = current_user;`, as that user | going back |
| Is the way to the database private or encrypted? | how both containers are connected | section 13 |
| Tag or commit that runs now | console at the start, or `build.json` | which database steps are missing |
| `system.crash_detection` in Wings' `config.yml` (often `/etc/pelican/config.yml` [A]), version of Wings | on the machine of the node | must not be `timeout: 0`. Nothing there = normal values = good |
| Start command and stop setting | Startup page; egg | still `./Robust.Server` and `^C`? |
| Is there `[database]` with `pg_database` in the config, or are settings given in another way? | `server_config.toml`, Startup page | going back changes that line. **Never send the password** |
| Own files in the server folder, own presets | Files | would be lost at the first Reinstall |
| Who else has rights for files, startup, Reinstall, console or backups? | users of the server | section 1, privacy |

On GitHub: who may write to the repository, two-factor sign-in, immutable releases on, environment `release`. On Discord: two-factor sign-in required for moderation.

## 13. Still open

**Do the game and PostgreSQL talk over a private network?** If not, encryption has to be switched on before the first automatic copy, because the entire database then travels at once. Checked together with the owner before the first trial.

**Follows from "crashes twice":** the trial of a new version lasts until its first round has run for 5 minutes. If players know a way to crash the server and use it twice in that time, it stays off until somebody acts.

Smaller choices made here: approvals need a working webhook, a known disk limit and a signature; a version that failed needs a second, red click; an approval is valid for 7 days; Reinstall wants a full tag; a version refuses to run on a database that is newer than itself; the server waits 10 minutes for its database at each start; no card for prereleases; server zip without the client.

## 14. Stages

Each can be merged alone, and nothing happens on the live server until `watch` is on.

1. **Scripts and their tests.** Done. No game code.
2. **Release workflow**: signature, information files, PostgreSQL programs. Written; one release for trial is still to be made.
3. **Checks before the database** (5.2). Done and tested here, not yet in a release, without the setting for encryption (section 8). Useful by itself, and must be in a release before the first automatic update.
4. **Game part**: watching, states, `ServerUpdateManager`, marks, command, messages. Complete without the bot. Built, reviewed and tested here, see 3.11.
5. **Bot part**: card, buttons, line in the thread, stop switch. Built and tested here with a fake Discord, see 3.12.
6. **Trial of the finished zip in the workflow** (section 7), guide ([server-updates-setup.md](../server-updates-setup.md)) and egg file. Built and tested here, see 11.3; not yet on GitHub or on a panel.

**What comes now is for the owner:** the first signed release, a trial on a second server (recommended), then the live server, all in the order of the guide.

## 15. Not checked

- Whatever is marked [A] or [I], above all: real Docker and Pelican with this script. Signals to the real game, tini from the panel's image and a folder per version were tried with stand-ins for Docker and Wings (11.3, section 7).
- That the panel really fills in `{{server.build.disk_space}}` (read in its source; Wings' own parser was tried with the finished line). If not, the owner enters the number by hand; the rest stays the same.
- The import of the egg file on a panel. It was read here with the YAML library that the panel uses, and the script out of it has installed a release.
- Whether one of the 51 systems that use `RoundRestartCleanupEvent` saves something there. It doesn't run before an update [S].
- PostgreSQL's programs (14 to 19) and `openssl` were tried in the unpacked images of the panel and of the install script, without Docker [T].
- Part 6: the step "Try to run it" on GitHub and with real Docker, above all the network that both containers share, the time and the disk there. The real Discord. Rounds with players: memory, time to stop and the size of the live database will differ. The end of a round through the shuttle (it was ended by command).
  The new egg imported without a Reinstall (follows from 9.1, not tried). The way to the live server in one go, on a panel.
- Part 3: a step that really takes longer than 30 minutes (tried with a stand-in for the game and faster time), a full disk while the reason is written, Windows, a real panel.
- **Which steps the live database has.** No state of our branch had a step that is gone today, so a database made by our own releases passes. If it came from elsewhere, the owner first runs `SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY 1;` there. If a step is in it that is neither in `Content.Server.Database/Migrations/Postgres` nor withdrawn, the server would not start.
- The PostgreSQL in `build-test-debug.yml` (17, with a password, like the live one) has not run on GitHub yet. The script tests on GitHub use the PostgreSQL 16 of the runner; with 17 they only ran here.
- Part 4: the real GitHub and Discord, Pelican, players online while an update goes in, a large database, an encrypted connection in the whole chain. That the real game hears Stop as `UpdateHost` expects was seen in the trials of 11.3; the integration tests use a stand-in for the signal.
- Part 4: a release that is marked as a prerelease after its approval still goes in. Only a deleted or exchanged one is noticed. The signed file does not say whether a release is meant for a trial; the workflow could write it there, and the game could refuse it.
- Part 5: the card on the real Discord: how it looks, whether an edit during the end of the server arrives in time, whether Discord accepts the button with the link.

## 16. What later parts must keep

- **3:** nothing from the workflow. The checksum of a database step is that of `<id>.cs`, first 16 digits of the SHA-256, line feeds only.
- **3, for all later changes:** whoever takes a database step out of the code again puts its name into `DatabaseGate.WithdrawnSteps`, if this does no harm, or the server refuses databases that have it. The words for the reasons must stay the same in `DatabaseGate` and `start.sh`.
- **4:** `DATABASE` in the order comes from `DatabaseGate.Identity`. The comparison of steps (3.2) leaves out `DatabaseGate.WithdrawnSteps`, as the game does. Files of the trial are read through `UpdateMarks`. `trial/migrating` is not touched: it stays after success.
  `ready` without `STAMP`, deleted on Cancel and on hold, `where`, `settings`. For the signature `Rfc3279DerSequence`, and both keys of `release-key.pub` count. Check it over the bytes of `graveshift-update.json` as they were downloaded, before reading them; then compare `version` with the tag and `repository` with ours.
  Only releases with both files count; one without them is a normal release and gets no card. Take the commit from the signed file, never from the tag. Ignore names that are not known. Expect no `SS14.Client.zip`.
- **5:** changes and database steps on the card come from the signed file, not from the release text.
  Make a card only for `Found`, never for `Changed`: that also comes for releases that are not accepted, and somebody without our key could fill the channel with cards. A report with `Problem` has no Install button.
  Hand `UpdateApprover` over with kind `Discord`, account **and** Discord number, or the right can't be asked again. Before the confirmation call `Ask`, show its `Warning` in red (now also for another branch) and give `question.Sha256` to `Install`.
  Show branch and commit with `BuiltFromText`. `Cancel` must work while staff actions are stopped. `Changed` comes often during a download, so edit the card at most every 20 seconds. All of it on the main thread.
- **4, for all later changes:** nothing that a program says after Stop may be believed. New calls of programs go through `UpdateHost.Run`, and the caller lets the `OperationCanceledException` pass. Tests drive the updates through their timer (`UpdateClock.Fire`), not by calling `Beat`.
- **6, for all later changes:** `tests/try-game.sh` looks for texts and files of `start.sh` (`Installed`, `ended early twice`, `To go back to`, `The server is off`, `It stays off`, `Went back to`; `update/ready`, `update/db`, `trial/info`, `data/updates/blocked`, the names of copies). It only runs for a signed release, so whoever changes one of them runs it by hand: `try-game.sh FOLDER TAG REPOSITORY` with a finished release.
  After every change of `egg-install.sh` the egg file has to be made again (section 10). A new job or step in the workflow has to be entered in the check of `tests/release.sh`. A new file that is made by the build job and matters needs its own line in `check`.
- **All:** a changed `start.sh` needs a higher `SCRIPT_VERSION`; the key is only changed with `set-key`.
