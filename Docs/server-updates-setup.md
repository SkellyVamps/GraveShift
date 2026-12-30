# Automatic updates: setup and use

The server can look for new releases by itself, show them to staff on Discord, and install one after a round once somebody has approved it. This page says how to switch that on, once, and how to live with it.

**Time:** about 45 minutes on the day itself, with nobody online. The preparation can be done days before.

**How sure this is.** The scripts and the game were tried on our own computer, with PostgreSQL 17 but without Docker and without a real panel. The names of buttons and pages in the panel come from the source code of Pelican (December 2026), not from your panel.
If something is called differently there, look for the nearest name. If a step shows something else than this page says, stop there and tell us.

In the examples, `graveshift-N` stands for the first signed release, and `graveshift-M` for a later one. Put the real name in its place.
**`graveshift-9` stands for the release that your server runs before the change.** If you have installed a newer one since, put its name there, everywhere on this page.

## 1. What happens in an update

1. The server looks at GitHub every 10 minutes. A new release appears as a message in your staff channel, with an **Install** button.
2. Somebody with the right `SERVER` presses **Install** and confirms. Without that, nothing is ever installed.
3. The server downloads and checks the release in the background, while people play.
4. After the round and its end screen the server ends. If the update changes the database, a copy of the database is saved first. Then the new version starts.
5. If nobody is online, it doesn't wait for a round: it goes in after 5 minutes.

If the new version ends early twice, the server stays off and pings your staff. It never goes back by itself.

## 2. Before the day

**Do this first, today:** as long as the old egg is in the panel, **Release** = `latest` would fetch the first signed release as soon as somebody presses **Reinstall**. That changes the database without a copy. So pin it:

1. In the panel open the **Admin** area, **Servers**, your server, tab **Egg**.
2. Set **Release** to `graveshift-9`, the release that runs now, and **Save**. Don't press Reinstall.

Then tick off all of these:

- [ ] **Release** is `graveshift-9`.
- [ ] The old egg is saved on your computer: **Admin**, **Eggs**, GraveShift, **Export**, as `.yaml`. You need it for the way back to graveshift-9.
- [ ] `server_config.toml` is saved on your computer. It holds passwords, so keep it private.
- [ ] Your own files in `Resources/ConfigPresets`, if you have any, are saved. The first Reinstall deletes them. Give them names that no file of ours has.
- [ ] A copy of the database was made **and loaded once**, see below.
- [ ] You have the new egg file `egg-graveshift.yaml` from us.
- [ ] The two Discord channels are there, see below.
- [ ] The crash settings of the node are untouched. They are in the file `config.yml` of Wings, the part of Pelican that runs the servers, under `crash_detection`. If you never changed that file, tick this off.

### Practise the copy of the database

Run these on the machine on which the database runs, in PowerShell or a Linux terminal. On Linux you may have to put `sudo` in front. The server can go on running.

First look up three names. The container:

```
docker ps
```

Look for the line with `postgres` in the column `IMAGE`. The name of the container is the last word in that line. The user and the database stand in `server_config.toml` under `[database]`: `pg_username` and `pg_database`.

The commands on this page are written for the container `ss14-postgres`, the user `ss14` and the database `ss14`. If one of yours has another name, put yours in its place **in every command**: the container in front of `pg_dump`, `psql` and so on, or in front of `:/tmp`; the user behind `-U`; the database behind `-d`.

Make the copy, inside the container:

```
docker exec ss14-postgres pg_dump -U ss14 -d ss14 -Fc -f /tmp/practice.dump
```

Fetch it into the folder you are in:

```
docker cp ss14-postgres:/tmp/practice.dump practice.dump
```

Make a second, empty database:

```
docker exec ss14-postgres createdb -U ss14 ss14_trial
```

Load the copy into it. The one in use is not touched:

```
docker exec ss14-postgres pg_restore -U ss14 -d ss14_trial --no-owner --exit-on-error /tmp/practice.dump
```

None of these four says anything when it works, only `docker cp` may say one line. Any error: stop and tell us.

Now compare the two. First the real one, then the loaded one:

```
docker exec ss14-postgres psql -U ss14 -d ss14 -c "SELECT (SELECT count(*) FROM player) AS players, (SELECT count(*) FROM profile) AS characters, (SELECT count(*) FROM ban) AS bans;"
```

```
docker exec ss14-postgres psql -U ss14 -d ss14_trial -c "SELECT (SELECT count(*) FROM player) AS players, (SELECT count(*) FROM profile) AS characters, (SELECT count(*) FROM ban) AS bans;"
```

The numbers must be the same, or almost the same if people are playing. Then the copy is good.

Clean up. Keep `ss14_trial` if you want to do the trial in section 3:

```
docker exec ss14-postgres rm /tmp/practice.dump
```

```
docker exec ss14-postgres dropdb -U ss14 ss14_trial
```

**The copy holds names, addresses and notes of your players.** Keep it only on your own machines.

### Two channels on Discord

| Channel | What for | Who sees it |
|---|---|---|
| `server-updates` | The Night Clerk shows each new version there, with the buttons. How to make it and which rights the bot needs: step 6 of [discord-bot-setup.md](discord-bot-setup.md) | only staff; nobody writes |
| `server-alarm` (the name is up to you) | The server reports there when it is off and the bot is off too. It must be used **for nothing else** | only staff; nobody writes |

For `server-alarm` make a webhook. That is an address through which a program can write into one channel:

1. Open the settings of the channel (the cog), **Integrations**, **Webhooks**, **New Webhook**.
2. Click the new webhook, then **Copy Webhook URL**. Keep it for section 4.

The address is like a password. Whoever has it can write there and can delete the webhook.
A message in this channel with a link, or one that asks you to sign in somewhere, never comes from the server.

The role that is pinged when the server stays off is the one for admin help, `on_call_ping` in the config.

## 3. Optional: a trial on a second server

We recommend it. It shows on your own machine that an update **and** the way back work, before the live server depends on it. If you leave it out, your first update on the live server is the trial.

You need two signed releases, `graveshift-N` and a newer one, and room for a second server.

1. Do the import from section 4, step 3. It changes no file of the live server.
2. **Admin**, **Servers**, **Create Server**. Take the egg GraveShift, a **free port**, a disk limit of 10240 MiB, **Release** = `graveshift-N`, and a server name that says "trial". If you forget **Release**, the panel calls the install failed and locks the server's own pages. Then go to **Admin**, **Servers**, the trial server, tab **Egg**, enter it, **Save**, and press **Reinstall** in the tab **Actions** there.
3. **Before the first start** open its `server_config.toml`. It is a new one, not that of the live server. Change these lines:
   - under `[database]`: `engine = "postgres"`, `pg_host`, `pg_port`, `pg_username` and `pg_password` as on the live server, and **`pg_database = "ss14_trial"`**;
   - under `[graveshift.update]`: `watch = true`, and `webhook` = the address of a webhook in a channel for trials.

   **Never put these two in:** the name of the live database, `ss14`, behind `pg_database`, because two servers must not share one database, and the `token` of the Night Clerk, because two bots with one token get in each other's way. Leave `advertise = false`.
4. **Start**, and wait for `Ready`. Type `serverupdate`. The state must look as in section 4, step 10.
5. Type `serverupdate install graveshift-M`. The server is empty, so it restarts about 5 minutes after the download.
6. Join it and play one round for at least 5 minutes, until `serverupdate` no longer says "on trial".
7. Go back once, as in section 8.
8. When you are done: delete the trial server in the panel, and the database `ss14_trial` with the command from section 2. If the server went back with a copy, there is one more database, see the end of section 8.

This only shows the copy of the database if the newer release changes it. The card on Discord can't be tried this way, because the trial server has no bot.

## 4. The day itself

Take your time, and keep the order. **The start command comes last on purpose.** If you have to stop halfway, the server can be started again after every step, except if the install log says `NOT completely installed`.

**If the server has run in the meantime, do step 2 again before you go on**: Stop, and a new copy of the database. Otherwise what people have played since is missing in the copy. What else you had done stays done. While the server runs in between, press **Resume** in Uptime Kuma.

1. **The release.** Make a signed release as described in [release-signing-setup.md](release-signing-setup.md), "Making a release". Wait until `graveshift-N` is in the list of releases on GitHub, with these three files among others:
   `SS14.Server_linux-x64.zip`, `graveshift-update.json`, `graveshift-update.json.sig`.

2. In Uptime Kuma open the monitor and press **Pause**, or it raises an alarm. Then **Stop** the server in the panel. Now copy the database, so that nothing is missing in the copy.

   First look at two things:
   - `pg_database` in `server_config.toml`. If it is not `ss14`, for example after an earlier try, put that name behind `-d` in the first command.
   - Is there already a file `before-updates.dump` on your computer, in the folder you are in? Rename it first, for example to `before-updates-1.dump`. The command would overwrite it.

   ```
   docker exec ss14-postgres pg_dump -U ss14 -d ss14 -Fc -f /tmp/before-updates.dump
   ```

   ```
   docker cp ss14-postgres:/tmp/before-updates.dump before-updates.dump
   ```

   Look at the size of `before-updates.dump`: about as large as the one from your practice. **Don't go on without this file.** The server makes no copy at this first change, only at later updates.

3. **The egg.** **Admin**, **Eggs**, the **Import** button at the top of the list (only a picture), tab **File**, choose `egg-graveshift.yaml`, confirm. The egg GraveShift is overwritten, there is no second one. Your server keeps its start command and all its values.

4. **The release in the panel.** **Admin**, **Servers**, your server, tab **Egg**: set **Release** to `graveshift-N`, the full name, and **Save**. The field shows `graveshift-NUMBER` only on new servers. `latest` doesn't work any more.

5. **The config.** Open `server_config.toml` under **Files** and search for `[graveshift.update]`.
   - **It is there:** fill in `webhook`, and look that `watch = false` and `disk_limit_mb = -1` are below it too. Add the one that is missing.
   - **It is not there:** add this at the very end of the file:

     ```toml
     [graveshift.update]
     watch = false
     webhook = "the address of the webhook"
     disk_limit_mb = -1
     ```

   Then search for `update_channel_id` and put the number of the channel between its quotes. If it is not there, add it right below the line `[discord]`:

   ```toml
   update_channel_id = "number of the channel server-updates"
   ```

   Three rules: no section and no setting may be there **twice**, or the server refuses to start. No spaces in front of `disk_limit_mb`. And leave the `-1`: the panel writes the right number over it at the next start. **It can't add the line if it is missing**, and without that number no update can be approved.

6. **Reinstall.** Open the server, **Settings**, **Reinstall**, **Yes, Reinstall**. The panel warns that files may be deleted. That is right: the config, `data` and `logs` stay, everything else is made new. It takes a few seconds and the time for the download.

7. **Look at the result**, because the panel says "installed" in any case. **Admin**, **Servers**, your server, tab **Information**, **View install log**. The last lines must be:

   ```
   Downloading graveshift-N (... MB)
   Installed graveshift-N. The start command of the server must be: bash start.sh
   ```

   If it says `NOT INSTALLED`, nothing was changed. The line behind it names the reason, see section 7. Correct it and press Reinstall again. If you start the server before that, do step 2 again too.

8. **Only now the start command.** Open the server, page **Startup**. Under **Startup Command** change `Old command` to `With updates`. Below it must say `bash start.sh`.

9. **Start.** The console may first show lines with `[start]`, then the game as always, until `Server Version ... -> Ready`. The database gets its new steps in this start.

10. **Check.** Type into the console:

    ```
    serverupdate
    ```

    It must say `Running version: graveshift-N` and `Disk limit of the panel: 10240 MB` (`9766` is right too: some panels count that way). "Updates are switched off in the config" is right for now. If it says `not known` somewhere, see section 7. Then:

    ```
    serverupdate webhook
    ```

    A test line must appear in `server-alarm`. On Discord, send `/clerk check` in `bot-commands`: it names the channel for updates, and what is missing there. Join the game and look whether your character is still there.

11. **Only when all of this is right:** set `watch = true` under `[graveshift.update]`, save, and **Restart**. `serverupdate` now says that the webhook works, and after a moment when it last looked at GitHub.

12. Afterwards:
    - Keep `before-updates.dump` in a safe place until some updates have worked. Delete the one in the container:

      ```
      docker exec ss14-postgres rm /tmp/before-updates.dump
      ```

    - If you use backups of the panel, make a file `.pelicanignore` in the main folder of the server with these two lines. Otherwise the backups hold copies of the whole database and its password:

      ```
      data/database-copies
      update
      ```

    - Save `server_config.toml` on your computer again. The one from before the day is out of date: with it updates would be off, and no message would come when the server is off. Do the same after every later change.
    - Set up Uptime Kuma, see section 6, and press **Resume** on the monitor.

### Without the egg file

If the import doesn't work, change the egg by hand: **Admin**, **Eggs**, GraveShift.

| Tab | What to change |
|---|---|
| **Configuration** | Under **Startup Commands** add one with the name `With updates` and the command `bash start.sh`. Leave `./Robust.Server` |
| **Process Management** | In **Configuration Files** add this line behind the one with `"mode"`, and a comma at the end of that one: `"disk_limit_mb": "disk_limit_mb = {{server.build.disk_space}}"` |
| **Install Script** | Replace the whole script with the contents of `Tools/_GraveShift/pelican/egg-install.sh` |

### Something goes wrong on the day

| Where | What to do |
|---|---|
| Before step 6 | Press **Start**. The old version runs as before. When you go on later, do step 2 again first |
| Step 7 says `NOT INSTALLED`, and you want to stop for now | The same. Leave the start command as it was |
| The console says `bash: start.sh: No such file or directory` | The start command was changed too early. Set it back to `Old command`, or finish steps 4 to 7 |
| The console says `THE SERVER DOES NOT START, because there is a mistake in its config file` | It also names the line. Correct it, **Start**. The new version is stricter here than graveshift-9: it may find a mistake that has been in your file for a long time. The database was not touched |
| Step 9 or later, and you want graveshift-9 back | The database has changed, so graveshift-9 refuses to run on it. Go back like this: |

**Back to graveshift-9**, in this order:

1. **Stop.**
2. Load the copy into a new database. Take the copy from the last time you did step 2. If it is not in the container any more, first put it there:

   ```
   docker cp before-updates.dump ss14-postgres:/tmp/before-updates.dump
   ```

   ```
   docker exec ss14-postgres createdb -U ss14 ss14_back
   ```

   ```
   docker exec ss14-postgres pg_restore -U ss14 -d ss14_back --no-owner --exit-on-error /tmp/before-updates.dump
   ```

   If the command with `createdb` says that `ss14_back` already exists, you have gone back before. Take a new name, for example `ss14_back2`, in both commands and in step 3.

3. In `server_config.toml`, under `[database]`: `pg_database = "ss14_back"`.
4. Page **Startup**: the start command back to `Old command`. **Do this before the next step.** Afterwards you could only change it in the admin area.
5. **Admin**, **Eggs**: import the old egg that you have saved. Then **Release** = `graveshift-9`, **Save**.
6. **Reinstall**, then **Start**.

Everything that happened since the copy is lost. The changed database stays under its old name, so nothing is final. Tell us what went wrong before you delete it.

**Your database is now called `ss14_back`.** From now on put this name behind `-d` in every command that copies or reads your database, also when you do section 4 again.
Save `server_config.toml` on your computer again, keep `before-updates.dump`, and press **Resume** in Uptime Kuma.

## 5. How an update goes from now on

**Approve.** Read the message in `server-updates`. It says what changes, whether the database changes, and where the version was built. Press **Install**, read the card, confirm. A **red** button means: read the warning first.
You need the right `SERVER` in the game, a linked account and `clerkconfirm`, see step 10 of [discord-bot-setup.md](discord-bot-setup.md). A download is about 80 MB (measured on our own computer), and about 350 MB unpacked.

**Without Discord**, type in the console of the panel, or as an admin in the game:

| Command | What it does |
|---|---|
| `serverupdate` | Shows the running version, the disk, and how far each update is |
| `serverupdate check` | Looks at GitHub now instead of within 10 minutes |
| `serverupdate install graveshift-M` | Approves this version |
| `serverupdate install graveshift-M again` | The same after a warning, for example because this version has failed before |
| `serverupdate cancel` | Cancels what is approved |
| `serverupdate webhook` | Sends a test line to `server-alarm` |

The time of the last look at GitHub is given in UTC. That is 5 hours ahead of US Eastern in winter and 4 in summer.

**When it goes in.** At the next end of the server after it is ready: after the round, after 5 minutes without players, **and also after a crash, Restart, or Stop and Start**. If you don't want it yet, cancel it before you restart.

**What players read:** a line in the chat when the update is ready, and one more at the end of the round.

**The trial.** A new version is on trial until it has run for 10 minutes and one round has gone on for 5 minutes. If it ends early in that time, it is tried once more. After the second time the server stays off and pings staff. The console command `shutdown` counts as "ended early", **Stop** in the panel doesn't.

**Hold it back:**

| You want | Do this |
|---|---|
| Not this version | **Cancel the update** under the message, or `serverupdate cancel`. Works until the server ends for it |
| Nothing from Discord, because an account may be stolen | `clerkstop` in the game, or `/clerk stop`. Everything that was approved on Discord waits, also over a restart, until `clerkstart`. What was approved in the console goes in all the same |
| No updates at all | `watch = false` in the config, and **Restart**. This also cancels what is approved, but at a Restart an update that is already "Ready" would still go in. So cancel first |

An approval counts for 7 days. If the person who gave it loses the right `SERVER`, it waits.

**Copies of the database** are in `data/database-copies` in the server folder. The last three are kept, and for 90 days at most, except the newest. They hold data of your players.

## 6. Uptime Kuma

An update takes the server off for as long as this takes together. With our test database it was about 38 seconds with a copy, and about 30 without:

| Part | How long |
|---|---|
| The old version ends | under a second here on an empty server, 2 to 3 seconds with a round, always without players. The panel allows 10 seconds |
| Copy of the database, only if the update changes it | 4 to 6 seconds here for a database of 478 MB. The copy was 77 MB large. A larger database takes longer. If it is more than 3 minutes, the message to players says how long the server will be gone |
| The new version starts | about 30 to 40 seconds here, on a test computer with an empty map. With a real map it takes longer; we have not measured that. Look at the clock in step 9 |

Going back to the version before took 50 to 55 seconds with the same database.

So that Uptime Kuma doesn't raise an alarm each time, let it wait. Open the monitor, **Edit**, and set:

- **Heartbeat Interval**: 60 seconds
- **Retries**: 10
- **Heartbeat Retry Interval**: 60 seconds

Then the alarm comes after about 10 minutes. If your own times are longer, raise **Retries**. The price: you also hear of a real crash 10 minutes later. These names, and **Pause** and **Resume**, come from the source of Uptime Kuma (December 2026), not from yours.

Keep this alarm. It is the only one that comes when the panel, the machine or the network is down, because then the server can't write to Discord.

## 7. Messages and what to do

**"The server is off" in `server-alarm`**

First look at the last lines with `[start]` in the console. **Don't press Reinstall**: it deletes the version from before, and the way back with it.

| The message says | What it means | What to do |
|---|---|---|
| `The update to ... ended early twice` | The new version doesn't run properly | Go back (section 8). Or, if the reason had nothing to do with the version, give it two more tries: in **Files**, folder `update`, make a new folder with the name `try-again`, then **Start** |
| `there is a mistake in its settings file` | A typing mistake in `server_config.toml` | The console names the line. Correct it, **Start** |
| `the database does not accept the user or the password` | `pg_username` or `pg_password` is wrong | Correct it, **Start** |
| `there is no database with the name from the settings` | `pg_database`, `pg_host` or `pg_port` is wrong | Correct it, **Start**. The server never makes a new, empty database by itself |
| `the user from the settings has no right to use the database`, or `to change the tables` | The user of the database lacks rights | Look whether `pg_username` is right. Otherwise tell us |
| `this is not the database from before the update` | The settings under `[database]` have changed during the update | Put the old ones back, **Start** |
| `the database was already changed by a newer version` | An older version is to run on a newer database | Don't force it. Go back properly (section 8), or tell us |
| `it would change the database, but no copy was made` | A safety stop | Tell us |
| `Its config file is missing or empty` | `server_config.toml` is gone | Put the one back that you saved last. Look that `pg_database` is right: after going back your database has another name. Then **Start** |
| `current.txt does not name an installed version` | Somebody has changed files in `versions` | The console lists the names that are possible. Write one of them into `versions/current.txt`, **Start**. If you are not sure, tell us |

**Other messages there**

| The message says | What to do |
|---|---|
| `The database cannot be reached` | Look whether the container `ss14-postgres` is running. The server goes on trying by itself |
| `has been starting for more than 10 minutes` | Wait. Up to 30 minutes, or 2 hours while it changes the database, are allowed. Don't stop it |
| `is still not up after ... minutes` | Nothing yet. It is tried once more, or "The server is off" follows |
| `was cut off 5 times in a row` | Perhaps too little memory. Look at the memory in the panel |
| `The update ... was not installed` | The old version runs again. The reason stands behind it: see the next table |

**Why an update waits or was not installed**

| Reason | What to do |
|---|---|
| `The server is still starting` | You were too quick. Type the command again after a moment |
| Disk limit of the panel `not known` | The line `disk_limit_mb` is missing in the config, is in the wrong section or has spaces in front (section 4, step 5), or the new egg is not imported. Correct it, **Restart** |
| `not enough disk space` | Delete old logs, or raise the limit in the panel. If the update is "On hold", it goes on by itself within 10 minutes. If it was not installed, approve it again |
| The webhook `does not work`, or `does not exist any more` | Make a new one (section 2), put it into the config, **Restart** |
| `Whoever approved it does not have the right "Server" now` | Somebody else approves it |
| `staff actions from there are stopped` | `clerkstart`, if the reason for the stop is gone |
| `the staff log there does not work` | `/clerk check` says what is wrong with `bot-log` |
| `the settings of the database were changed after the approval`, `the approval is older than 7 days` | Approve it again |
| `the copy of the database failed` | Tell us. The details are in `update/db-error.log`, but **don't send that file**: it can hold data of your players |
| `The database has steps that this version does not know` | This version doesn't fit your database. Don't install it, tell us |
| `Its signature is not ours`, `somebody has exchanged a file` | **Don't install anything.** See "The key was stolen" in [release-signing-setup.md](release-signing-setup.md), and tell us |
| `The server was not started with "bash start.sh"` | Section 4, step 8 |
| `The running version does not come from one of our releases with updates` | An older release runs, or a file of ours was changed by hand. Tell us |

**`NOT INSTALLED` in the install log**

| It says | What to do |
|---|---|
| `Put the full name of a release into the field Release` | Section 4, step 4 |
| `was not found, or it is from before the automatic updates` | Compare the name with the list on GitHub. Releases without a signature, graveshift-9 for example, can't be installed with the new egg |
| `The download failed`, `Size or checksum of the download is wrong` | Press Reinstall again. If it happens twice, tell us |
| `The signature of the release is wrong` | **Stop.** Tell us |
| `There is not enough disk space` | Make room, then again |
| `The disk cannot be written. ... is NOT completely installed` | Here something was changed already. Make room, then press Reinstall again before you start the server |
| `has changed the database. ... is older and must not run on it` | Go back with section 8 instead |
| `The program openssl is missing here` | Tell us |

**The console shows an error of `start.sh` itself**, after it had said that it was renewed: in **Files**, delete `start.sh`, rename `start.sh.before` to `start.sh`, **Start**, and tell us.

## 8. Going back to the version before

This takes back the last update. It works until the next update or Reinstall.

**If the update had changed the database**, the database from before it comes back too. Everything since then is lost: playtime, characters, coins, bans. Old staff rights and links that were removed since are back.

1. **Stop** the server, if it is not off.
2. **Files**, folder `update`: make a new folder with the name `go-back`.
3. **Start**, and watch the console until it says `Went back to graveshift-...`.
4. If a copy was loaded: look at the file that the console names. It lists the staff, bans and links that have changed. Put right what is wrong, for example a staff member who was removed since.
   Then type `clerkstart` in the game. Until then staff can do nothing from Discord.
5. Tell us, so that we can repair the version. It is only offered again with a red warning.

| The console says | What to do |
|---|---|
| `There is no update that could be taken back` | There was none since the last Reinstall. For graveshift-9 see the end of section 4 |
| `Going back is not possible yet` | The lines above say why. To start as before, delete `go-back` |
| `Going back is not finished yet` | Leave `go-back` there, solve what the lines above say, **Start** |
| `Put this into server_config.toml` | Do that, **Start** |

**Afterwards your database has another name**, for example `ss14_20270103_201500`. The server has written it into the config itself; the config from before is `server_config.toml.before-going-back`. **Use the new name in your own copies from now on**: it belongs behind `-d` in the commands of this page. Save `server_config.toml` on your computer again.
The old one stays. After some weeks, when nobody needs it, delete it. First look into the config that `pg_database` is really another one, and put the name of the old one at the end of this command:

```
docker exec ss14-postgres dropdb -U ss14 ss14
```

## 9. Never do this

- **Reinstall** to repair something. It is only for the first change, for a new signing key, or when we ask for it. Copy the database before.
- Start an older version on a database that a newer one has changed, or set `graveshift_allow_newer = true` to get it running.
- Delete or rename something in `versions`, `update`, `data/updates` or `data/database-copies` by hand, except what this page says.
- **Kill** in the panel while it says that it saves or loads a copy. Use **Stop**.
- Let two servers use the same database, or the same token of the Night Clerk.
- Give somebody rights for files, startup, Reinstall or the console of this server whom you don't trust like yourself. They can do everything that the server can.
- Send somebody `server_config.toml`, the address of the webhook, a copy of the database, or anything from the folder `update`. We don't need any of it.
