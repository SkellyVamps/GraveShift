# Setting up the Night Clerk, step by step

The Night Clerk is the Discord bot of the server. It is part of the game server, so there is no second program to start: when the
server runs, the bot is online, and when the server is off, so is the bot.

You need about 20 minutes, a Discord server where you are the owner, and access to the files of your game server.
**Do it on an empty test Discord first.** Moving to the real one later only means changing some numbers, see the end.

Parts marked **later** belong to features that are not finished yet. Skip them until the notes of an update tell you to come back.

## 1. Create the bot on Discord

1. Open <https://discord.com/developers/applications> in your browser and log in with your Discord account.
2. Click **New Application**. Type `Night Clerk` as the name, tick the box for the terms, and click **Create**.
3. On the page **General Information**, click the picture and upload `Docs/Branding/night-clerk.png` from this project.
4. Click **Bot** in the list on the left. Upload the same picture there too, upload `Docs/Branding/night-clerk-banner.png` as the banner, and check that the name is `Night Clerk`. Click **Save Changes**.
5. Stay on this page and scroll down to **Privileged Gateway Intents**. Switch on these two:
   - **Server Members Intent**
   - **Message Content Intent**

   Leave **Presence Intent** off. Click **Save Changes**. Without the two switches the bot cannot connect.

If you find a switch called **Public Bot**, switch it off. Then only you can invite the bot. If Discord complains about an install link, open the page
**Installation**, set **Install Link** to **None**, save, and try again.

## 2. The token

The token is the password of the bot. Whoever has it can do everything the bot can do.

- It goes **only** into the config file on your own server.
- Never send it to anybody, never write it in a chat, and never put it into this project on GitHub.
- Nobody who helps you needs it. If somebody asks for it, the answer is no.

1. On the page **Bot**, click **Reset Token** and confirm. Discord shows the token **once**. Click **Copy**.
2. Open the config file of your game server with a text editor. It is `server_config.toml` in the folder of the server. If your server runs under a
   watchdog, use `config.toml` in the folder of your server's instance instead.
3. Look for the line `[discord]`. A few lines below it is `token = ""`. Paste the token between the quotes and save the file.

   If your file has no such line, because it is older than the bot, add it below `[discord]`. If there is no `[discord]` either, add both
   lines at the end of the file.

If the token was ever seen by somebody else, click **Reset Token** again and put the new one into the file. The old one stops working at once.

## 3. Invite the bot to your Discord

1. In the developer portal, click **OAuth2** in the list on the left and scroll to **OAuth2 URL Generator**.
2. Under **Scopes**, tick `bot` and `applications.commands`.
3. A list of permissions appears. Tick exactly these ten:
   - View Channels
   - Send Messages
   - Send Messages in Threads
   - Create Public Threads
   - Manage Threads
   - Manage Messages
   - Manage Roles
   - Embed Links
   - Read Message History
   - Mention Everyone (the bot only uses it to ping two roles: the one you choose for staff, and the one for a new lobby)

   Do **not** tick Administrator. The bot does not need it, and it would make a stolen token far more dangerous.
4. Copy the address at the bottom, open it in your browser, choose your Discord server and confirm.

The bot now appears in your member list. It is still offline.

If you would rather build the address by hand: take this one and put the **Application ID** from the page General Information in the place of `YOUR_ID`.
It asks for the same ten permissions.

```
https://discord.com/oauth2/authorize?client_id=YOUR_ID&scope=bot+applications.commands&permissions=326686174208
```

## 4. Put the bot's role high enough

The bot can only hand out roles that stand below its own.

1. On your Discord server, open **Server Settings**, then **Roles**.
2. Drag the role `Night Clerk` above every role that the bot will hand out. It makes those roles itself, and they start at the bottom. Below your
   admin roles is a good place.

## 5. Switch on Developer Mode

The config file needs the numbers of your server and its channels. Discord only shows them in Developer Mode.

1. Open **User Settings** (the cog next to your name), then **Advanced**.
2. Switch on **Developer Mode**.

From now on you can right-click a server, a channel or a role and choose **Copy Server ID**, **Copy Channel ID** or **Copy Role ID**. On a phone, hold your
finger on it instead.

## 6. Make the channels

You need the first three channels in any case. Each of the others switches on one more feature, so you can also add them later. All are text channels,
and the names are up to you.

| Channel | What it is for | Everyone | Staff |
|---|---|---|---|
| `account-linking` | The bot posts a message there with a button for linking accounts | can read, cannot write | same |
| `bot-commands` | Staff give their commands to the bot here. The bot posts the staff menu there, a message with buttons for the same commands | cannot see it | can read and write |
| `bot-log` | The bot writes down here what staff did, and what is wrong with its settings | cannot see it | can read, cannot write |
| `admin-help` | Every player who asks for help in the game gets a thread here. What staff write in the thread goes to the player | cannot see it | can read, and write **only in threads** |
| `admin-chat` | The admin chat of the game, both ways | cannot see it | can read and write |
| `rounds` | One message for each round, with a thread. Before and after the round people chat there with the lobby | can read, cannot write | same as the role "Linked", see below |
| `standing` | A short message when somebody has earned the highest role of a department, or qualified for a command job | can read, cannot write | same |
| `server-updates` | One message for each new version of the server, with a button to install it. Only needed if the server updates itself, see [server-updates-setup.md](server-updates-setup.md) | cannot see it | can read, cannot write |

For each channel:

1. Create it with the **+** next to the channel list.
2. Open its settings with the cog, then **Permissions**. For a channel that only staff may see, switch on **Private Channel** and add your staff role.
3. Under **Advanced permissions**, choose `@everyone` and set **Send Messages** to the red cross where people should not write. Do the same for
   your staff role in `bot-log`.
4. Add the role `Night Clerk` and give it the green tick for **View Channel**, **Send Messages**, **Embed Links** and **Read Message History**.
   Without this the bot is locked out of private channels like everybody else. In `bot-commands` it needs them for the staff menu (step 11).

Two channels need a little more:

- **`admin-help`**: give `Night Clerk` also **Create Public Threads**, **Send Messages in Threads**, **Manage Threads**, **Manage Messages** and **Mention
  Everyone**. Give your staff role **Send Messages in Threads**, and the red cross for **Send Messages**.
- **`rounds`**: give `Night Clerk` also **Create Public Threads**, **Send Messages in Threads**, **Manage Threads** and **Mention Everyone**. Give `@everyone` the red cross for **Send
  Messages**, **Send Messages in Threads** and **Create Public Threads**. Later, when the bot has made the role "Linked" (step 9), add that role here with the green tick
  for **Send Messages in Threads**. Do not give staff **Manage Threads** in this channel: the thread is locked during a round, and with that right they could still write in it.
  The game would not show it, but everybody on Discord could read it.
  The bot pings the role for a new lobby with **Mention Everyone**. Leave **Allow anyone to @mention this role** switched off for that role. Otherwise every
  member could ping all others who are on the list, as often as they like.

**Be careful with `admin-help` and `admin-chat`.** Whoever can read them learns who is an antagonist. The bot cannot hide them from staff who are playing a round themselves.

**Ban appeals** need three more channels. They can wait: see "Ban appeals" further below.

## 7. Fill in the config file

Open the same file as in step 2. All lines belong into the section `[discord]`, except where it says otherwise. If a line is missing in your file, add it.

| Line | What goes between the quotes |
|---|---|
| `guild_id = ""` | Right-click your server's name, **Copy Server ID** |
| `staff_log_channel_id = ""` | The number of `bot-log`. Without it the bot refuses everything that staff want to do from Discord |
| `staff_command_channel_ids = ""` | The number of `bot-commands`. For several channels put commas between the numbers. Each of them gets the staff menu |
| `link_channel_id = ""` | The number of `account-linking` |
| `ahelp_channel_id = ""` | The number of `admin-help` |
| `on_call_ping = ""` | The staff role that is pinged when a player asks for help and no admin is active in the game: **Copy Role ID** in **Server Settings**, **Roles**. Leave it empty for no ping |
| `round_channel_id = ""` | The number of `rounds` |
| `standing_channel_id = ""` | The number of `standing`. If it is empty, there are no such messages, but the bot still hands out the roles |
| `update_channel_id = ""` | The number of `server-updates`. If it is empty, there are no such messages, and the command `serverupdate` in the game still works |
| `patron_role_ember = ""`, `patron_role_lantern = ""`, `patron_role_floodlight = ""`, `patron_role_beacon = ""`, `patron_role_lighthouse = ""` | Roles that bring patron perks in the game. You can leave all five empty, see step 13 |

Then look for the section `[admin]`:

| Line | What goes between the quotes |
|---|---|
| `chat_discord_channel_id = ""` | The number of `admin-chat` |

Then look for the section `[rmc]`. If it is not there, add it at the end of the file.

| Line | What goes between the quotes |
|---|---|
| `discord_account_linking_message_link = ""` | The address of `account-linking`: right-click the channel, **Copy Link**. As long as this is empty, the game does not show its "Link Discord Account" buttons |

When you are done, the parts look like this, with your own numbers:

```toml
[discord]
token = "the token from step 2"
guild_id = "123456789012345678"
staff_log_channel_id = "123456789012345678"
staff_command_channel_ids = "123456789012345678"
link_channel_id = "123456789012345678"
ahelp_channel_id = "123456789012345678"
on_call_ping = "123456789012345678"
round_channel_id = "123456789012345678"
standing_channel_id = "123456789012345678"

[admin]
chat_discord_channel_id = "123456789012345678"

[rmc]
discord_account_linking_message_link = "https://discord.com/channels/123456789012345678/123456789012345678"
```

You can leave these as they are, or change them:

| Line | Meaning |
|---|---|
| `link_code_minutes = 30` | How long a code from the lobby can be used |
| `link_reward = 500` | Grave Coins for linking, once for each person. 0 for none |
| `link_reward_hours = 5` | Hours that a player must have played on the server before they get these coins. Linking itself works at any time |
| `unlink_days = 30` | How long players wait until they can unlink themselves again |
| `ahelp_close_minutes = 30` | How long after the end of the round the conversations of admin help stay open. The next lobby closes them in any case |
| `lobby_ping_minutes = 30` | The shortest time between two pings for a new lobby |
| `round_end_role = ""` | The role that is pinged for a new lobby. If it is empty, the bot uses its own role "New Lobby", which players give themselves with a button |
| `staff_actions = true` | `false` stops everything that staff can do in the game or look up from Discord. `true` does not end a stop by `clerkstop`, see the end of this page |
| `staff_actions_per_hour = 5` | How many bans, role bans and kicks together one staff member can make from Discord in an hour. 0 for no limit |
| `staff_unbans_per_hour = 5` | How many bans one staff member can lift from Discord in an hour. 0 for no limit |
| `owner_ids = ""` | Discord numbers of the owners of the server, with commas between them. For them the three limits per hour don't hold, and neither do the rules about staff of the same or a higher rank and about their own bans. They still need their rights in the game, and can't kick or ban themselves. Whoever steals such a Discord account has no limit either, so protect it with two-factor sign-in; `clerkstop` works on it too |
| `booster_perks = true` | People who boost your Discord server get the lowest patron level. Only works when at least one patron role is filled in, see step 13 |
| `patron_grace_days = 7` | How many days patron perks go on after the role is gone. 0 ends them at once |
| `staff_restarts_per_hour = 3` | How many times one staff member can end or restart the round from Discord in an hour. 0 for no limit |

You can keep the addresses in `ahelp_webhook`, `on_call_webhook` and `round_update_webhook`. These webhooks are silent while the bot is online, and step in when it has
been away for a minute.

Leave `ooc.discord_channel_id` empty. It is an old setting of the game that passes on chat without looking at who writes.

**Later:** the features that come later bring settings of their own, with an explanation in the config file. A channel that is left empty always means
that its feature stays off.

## 8. Your own admin entry in the game

The bot asks the game who may do what. It only knows staff who have an entry in the game's permissions panel. If you are only an admin because you play
on the same computer as the server, or because your name is in the config file, the bot does not see that while you are not in the game.

1. Join the game as an admin, press **F7** and open the **permissions panel**. The command `permissions` in the console opens it too.
2. If your account is not in the list, add it, with all the rights you need. For everything, that includes `HOST`.

Do this for every host. Without an entry, other staff may be able to ban a host from Discord. `/clerk check` names hosts who are in the game and have none.

## 9. The first start

1. **Make a backup of the database** before you start a new version of the server for the first time. The version that brings patron perks changes the table of patrons, too.
   Patron levels that are there already stay, and count as given by hand.
2. Start the game server. After a few seconds the Night Clerk is online in the member list.
3. Go to `bot-commands`, type `/clerk check` and send it. You can do this without a linked account, because you are an administrator on your Discord server.
4. The bot answers with a list that only you can see. Everything with a tick is fine. Everything else says what is missing: usually a wrong channel
   number, or a right that the bot does not have in a channel. Correct it. After a change in the config file, restart the server.
5. Send `/clerk roles` and confirm. The bot makes all its roles: "Linked", "New Lobby", three for each of the eight departments, and seven for the command
   jobs. They give no rights on Discord. You can change their colours, names and order as you like, the bot knows them by their numbers.
   Now give "Linked" its right in the channel `rounds`, see step 6.
6. Look at step 4 again: the role `Night Clerk` must still stand above the roles that the bot has made.

After an update that brings new roles, `/clerk check` says which ones are missing. Send `/clerk roles` again then.

## 10. Link yourself

1. In the lobby of the game, click **Link Discord Account** and copy the code. Never give this code to anybody.
2. On Discord, go to `account-linking`, click the button and paste the code. `/link` does the same.
3. Go back into the game, open the console and type `clerkconfirm`. This tells the bot that this Discord account may really use your staff rights. All staff
   have to do it once. Players don't. `clerkconfirm off` takes it back and ends the link.

## 11. How staff use it

They need to be linked and to have typed `clerkconfirm` (step 10), and their account needs the same right as in the game.

| Where | Right in the game | What happens |
|---|---|---|
| A thread in `admin-help` | `ADMINHELP` | The player reads it in the game, with the name of your game account, your title and the word "[Discord]" |
| `admin-chat` | `ADMINCHAT` | All staff in the game read it, with the name of your game account |
| `bot-commands` | depends on the command | |
| `/lookup` in `bot-commands` | `ADMIN`, and `VIEWNOTES` for notes | Shows the record of a player: playtime, standing, bans, linked accounts, notes. Only you see the answer. `bot-log` says who looked up whom |
| The buttons in `server-updates` | `SERVER` | Installs a new version of the server, or cancels that. See below |

For new versions of the server:

- The message says what changes, whether the database changes, and where the version comes from. **Install** shows everything once more and asks for a second click. That
  click is red if there is something to think about: the version was built from another branch, it has failed or was taken back before, or the version that runs is still on trial.
- The same message then shows how far it is: approved, downloading, ready, on hold and why, installed, or what went wrong. It changes at most every 20 seconds.
- **Cancel the update** works until the server ends for the update, also after `clerkstop`. **Install** does not work after `clerkstop`, and an update that was approved on Discord waits then.
- What each state and each message means, and how to go back: [server-updates-setup.md](server-updates-setup.md).
- If you change the channel, the messages move to the new one. A message that you delete does not come back; use the command `serverupdate` for that version.

For admin help:

- **Notes that the player must not see** start with `//` at the beginning of a line. Staff in the game see them, the player does not. If `//` stands in the middle of
  a line, the bot passes on nothing and tells you so.
- If the player has left, they get your answer when they come back.
- Pictures stay on Discord. Only the text goes into the game.

### The staff menu

You don't have to remember any commands. In `bot-commands` stands a message called **Staff desk** with two buttons: **Players** and **Round and server**. The command
`/staff` opens the same menu. What opens is only for your eyes, so several people can use it at once.

**To do something with a player:**

1. Press **Players**. Choose somebody from the list of who is on the server, or press **Type a name**. That is quicker with many players, and it also finds people who have
   left. A part of the name is enough for everybody who was here since the last restart of the server.
2. The card of this player opens, with buttons such as **Warn**, **Note**, **Kick**, **Ban**, **Role ban**, **Unban**, **Look up** and **Links**. You only see those that your
   rights in the game allow, see the table of commands below.
3. Press a button and fill in what the bot asks for. Then it shows once more what will happen. Nothing happens to anybody before you press **Confirm**.

- **Ban** and **Role ban** first ask how long. Choose **Another length** to type one: a number and a unit, such as "3 days", "12 hours" or "6 months", or "permanent". A month
  counts as 30 days.
- **Unban** shows the active bans of this player, **Role ban** all roles. Lists with more than 25 entries have pages, and **Find a role by name** is quicker.
- **Look up** and **Links** open below the card, so that the buttons stay where they are.
- If the bot refuses something because of a rank or a limit, it says so after you have written the reason, as the commands do.
- If you press **Cancel**, or **Confirm** after more than 60 seconds, the bot shows you again what you had written. **Write it again** opens the same form, so you can copy the text into it.

**For the round and the server,** press **Round and server**:

| Buttons | Right in the game |
|---|---|
| **Who is online**, **Announcement** | `ADMIN` |
| **Start the round**, **End the round**, **Restart the round**, **Next game mode** | `ROUND` |
| **Keep new players out**, **Let new players in**, **Roleplay level** | `SERVER` |

- What can't be done at the moment is grey, for example starting a round that is running already. **Refresh** looks again.
- **Next game mode** shows all modes in one message, in three lists: several threats mixed, one main threat, and calm or special. Modes that are switched off in the settings stand at the end
  of their list.
- Choosing a mode does not set it yet. It opens a page that says what the mode does: what happens, who the antagonists are, how they win, and for how many players it is. Below stand
  **Set for this round** or **Set for the next round**, which asks once more before anything happens, and **Other game modes**.
- The menu never says which mode is being played or was chosen, because whoever reads it could be in the game.
- Each button does the same as the command in the table below, with the same rights and limits. `bot-log` shows the same entries, with the name of the button,
  such as `staff-round-restart`. Only looking around in the menu is not written down.
- An open menu keeps working for as long as Discord shows it, also after a restart of the server. Only **Confirm** has to be pressed within 60 seconds.

**After the update that brings the menu:**

- **If you have limited a command to some roles in Discord** (**Server Settings**, **Integrations**, **Night Clerk**), know that this only hides the slash command. Discord does not ask these
  settings for buttons. Whoever can see `bot-commands` and has the right in the game can do the same with the menu. If somebody should not be able to, take the right away from them in
  the game, or hide the channel from them. Everything else still counts: the right, the rank, the limits and the second click.
- The bot now writes in `bot-commands` by itself. Before, it only answered there. So the role `Night Clerk` needs **View Channel** and **Send Messages** in that channel. If one of
  them is missing, only the message is missing: `/staff` and all other commands still work. `/clerk check` and `bot-log` tell you what is missing.
- Pin the message (right-click it, then **Pin Message**), so that people find it when the channel fills up.
- If somebody deletes it, it comes back within an hour. `/clerk panels` brings it back at once.

### The commands

Staff commands only work in `bot-commands`. Only you see the answers. Every command except `/staff`, `/lookup` and `/online` shows a card first and waits for a click on **Confirm**,
for 60 seconds.

| Command | Right in the game | What it does |
|---|---|---|
| `/staff` | `ADMIN`, `MODERATOR`, `BAN`, `EDITNOTES`, `ROUND` or `SERVER` | Opens the staff menu, with the buttons for your rights |
| `/online` | `ADMIN` | Shows who is on the server. Hidden staff stand among the players, except for staff with `STEALTH` |
| `/round start`, `/round end` | `ROUND` | Starts the round out of the lobby, or ends it with its closing scores |
| `/round restart` | `ROUND` | Opens a new lobby at once, without closing scores |
| `/round mode` | `ROUND` | Sets the game mode for one round. Players see it as secret until the round is over. All modes can be set. The card warns if the mode is in `disabled_presets` or the number of players does not fit |
| `/server announce` | `ADMIN` | Says something to everybody on the server |
| `/server bunker` | `SERVER` | Closes the server for new players, or opens it again |
| `/server roleplay` | `SERVER` | Sets the roleplay level for the next rounds, until the server restarts. `setroleplaylevel` in the game does the same |
| `/kick` | `MODERATOR` | Disconnects a player |
| `/ban`, `/roleban` | `BAN` | Bans from the server, or from a job, an antagonist or a department. Without a length you have to choose "Permanent" yourself. The computer they used last is banned too, unless staff with the same or higher rights use it |
| `/unban` | `BAN` | Lifts a ban or role ban |
| `/note` | `EDITNOTES` | Writes a note about a player |
| `/warn` | `EDITNOTES` | Writes a message that pops up at once if the player is in the game, and otherwise when they join, until they confirm it. It stays in the notes, and `/lookup` shows whether it was read |

- **Nobody can kick or ban staff with the same or higher rights from Discord,** and nobody can lift a ban on an account or a computer of their own. In the game both work as before.
- **A server ban on one of your accounts, or on the computer that you used last, takes your rights on Discord away** until it is gone.
- There are limits per person and hour, see step 7. `/clerk check` shows them.
- `bot-log` gets an entry before each action and one with what came of it. For notes and warnings it only gets the number, not the text.

## 12. What players can do

| Command | What happens |
|---|---|
| `/link`, `/unlink` | Links their game account, or ends the link |
| `/record` | Shows them their own record: playtime, standing, exams, the next jobs and their active bans. Only they see it. A button shows their standing in the channel, never their bans. It shows the points as of the last round that is counted, so it says nothing about a round that is running. It works once in 10 minutes |
| `/messages` | Private messages from the bot: what a round did to their standing, and when a ban has ended. Nobody gets any before they switch them on. The bot offers it once |
| `/appeal` | The same as the button "Appeal": shows their bans and the last answer, and lets them write an appeal. See "Ban appeals" |

The roles for standing come by themselves, but never during a round: whoever saw them change then would know too much. Somebody who links during a round gets the role
"Linked" at once and the others after the round.

## 13. Patron perks

You can skip this. As long as none of the five numbers is filled in, the bot gives no perks to anybody, and nothing else misses them.

The game has five levels: Ember, Lantern, Floodlight, Beacon and Lighthouse, from the lowest to the highest. A role on your Discord can bring one of them.

1. Make a role for each level that you want to use, or take the ones that a service like Patreon hands out. The bot never gives or takes these roles itself.
2. Copy their numbers (**Copy Role ID**) into the `patron_role_` lines from step 7. Levels without a role stay empty.
3. Restart the server and send `/clerk check`. It shows each role, whether boosters get something, and how many accounts have a level.

If you have no patron roles and only want to thank boosters, put the number of the role that Discord gives to boosters into `patron_role_ember`.

| What happens | What the bot does |
|---|---|
| Somebody gets a role | Their **main** game account has the level at once, also in a running game. They must have linked it. Of several roles the best one counts |
| They lose the role, leave your Discord or end their link | The perks go on for 7 days, then they end. Whatever they chose, such as a hat or a colour, is kept and comes back with the role |
| They change to a role for a lower level, or only boost now | They keep the higher level for 7 days, then they get the lower one |
| The bot can't read the list of members, or is offline | Nothing ends. It looks again by itself |
| You empty all five numbers | Levels from the bot end after 7 days. Those given by hand stay |
| Staff remove the person's data with `/links erase` | Levels from the bot are deleted at once, with everything that was chosen for them. Those given by hand stay |

- **By hand:** `patron:set <name> <level>` in the console of the game gives a level that the bot never touches. `patron:set <name> none` deletes the level with everything that the
  player chose for it. If they still have a patron role on Discord, the bot gives them the level again within the hour. Take the role away first.
- The console uses other names for the levels: `PatronTierAssistant` is Ember, `PatronTierJanitor` Lantern, `PatronTierStationAi` Floodlight, `PatronTierCaptain` Beacon and
  `PatronTierCentralCommand` Lighthouse.
- **Every level, Ember too, doubles the Grave Coins that a player gets at the end of a round.** So boosters get them as well.
- A level also puts players into the faster queue, but only if you have switched the queue on (`queue.enabled`).

## If something is wrong

| What you see | What to do |
|---|---|
| The bot stays offline, and the log of the server says that Discord refused it | The token is wrong, or one of the two switches from step 1 is off. Reset the token, check the switches, restart the server |
| The bot stays offline, and the log says nothing about a token | The line `token` is empty or in the wrong section, or you changed the wrong file. `guild_id` must be filled in too |
| The bot is online, but there are no commands when you type `/` | Restart Discord with Ctrl+R. If that does not help, invite the bot again with both scopes (step 3) |
| Staff do not see the staff commands | Discord only shows them to people with the right **Time out members**. Give it to your staff role, or choose who sees which command in **Server Settings**, **Integrations**, **Night Clerk**. This has no effect on the staff menu, see step 11 |
| The bot says that your account does not have a right | Steps 8 and 10: the entry in the permissions panel, the link, and `clerkconfirm` |
| The message with the staff menu is missing in `bot-commands` | Send `/clerk check`. Usually the bot lacks **View Channel** or **Send Messages** there. Then send `/clerk panels` |
| The staff menu lacks a button | Your account does not have the right for it in the game, see step 11 |
| The bot cannot give a role | Step 4: its own role stands too low |
| "Link Discord Account" does not appear in the game | The line in the section `[rmc]` is empty (step 7) |
| Somebody has a patron role, but no perks in the game | They have not linked their account, or play on one that is not their main account. `/clerk check` shows whether the bot knows the role |
| The bot says that this was your last ban or restart for this hour | The limits from step 7. In the game there are none |

**If you think that somebody has stolen the Discord account of a staff member,** do this in this order:

1. Type `clerkstop` in the game, or send `/clerk stop` on Discord. From then on nobody can act on the game or look up players from Discord.
2. The staff member joins the game and types `clerkconfirm off` in the console. That ends the link between their game account and the stolen Discord account,
   and nobody can use their rights there any more. It works while everything is stopped, and also for the only host.
3. If the staff member cannot come into the game soon, suspend their entry in the permissions panel (**F7**) instead. That takes away their rights everywhere,
   also in the game. After step 4, somebody with the same rights can end the link with `/links remove`.
4. Only now type `clerkstart` in the game, which switches everything on again. Before steps 2 or 3 it would give the thief the rights back at once.

A restart of the server does not end the stop. `clerkstop` and `/clerk stop` make a file called `clerk-stopped` in the data folder of the server, and as long as it is there,
staff can do nothing from Discord, whatever the config file says. After each start the bot says in `bot-log` that the stop is still in force. `clerkstart` deletes the file.
If the bot tells you that it could not write or delete the file, look at the rights of the data folder, then type the command again. If you can't get into the game, you can
delete the file by hand and restart the server.

With `staff_actions = false` in the config file, staff actions are off after every start. `clerkstart` then only switches them on until the next restart.

## Ban appeals

You can do this at any time. As long as one of the three channels is missing in the config file, nothing about appeals shows anywhere, neither on Discord nor in the game.

**1. Make a backup of the database** before the first start with this version. It gets a new table.

**2. Make the channels.** The names are up to you.

| Channel | Kind | What it is for | `@everyone` | "Linked" and "Appellant" | Staff |
|---|---|---|---|---|---|
| `ban-appeals` | text | The button "Appeal". You can also use `account-linking` for it | can read, cannot write | same | same |
| `appeals` | **forum** | One public post for each appeal | can read, cannot write or open posts | **Send Messages in Threads**, but not **Create Posts** | same |
| `appeals-staff` | text, private | The details of each appeal and the buttons for staff | **cannot see it** | **cannot see it** | can read, and write in threads |

- Discord may write **Send Messages in Posts** instead of **Send Messages in Threads** in a forum. It is the same right.
- The forum needs a server with **Community** switched on (**Server Settings**, **Enable Community**).
- Give `Night Clerk` in the forum: **View Channel**, **Create Posts**, **Send Messages in Threads**, **Manage Threads** and **Read Message History**. Give it also **Manage Channels**, only in this
  channel, so that it can make the tags, and **Manage Messages**, so that it can take away what somebody writes in the wrong post. Without these two it still works.
- Give `Night Clerk` in `appeals-staff`: **View Channel**, **Send Messages**, **Create Public Threads**, **Send Messages in Threads** and **Read Message History**.
- **Never let players see `appeals-staff`.** Other accounts, the admin who banned and earlier bans stand there.

**3. Fill in the config file,** in the section `[discord]`:

| Line | What goes there |
|---|---|
| `appeal_channel_id = ""` | The number of `ban-appeals` |
| `appeal_forum_id = ""` | The number of the forum |
| `appeal_staff_channel_id = ""` | The number of `appeals-staff` |
| `appeal_wait_days = 30` | How many days somebody waits after a denied appeal until the next one |
| `appeal_code_hours = 24` | How many hours a code from the ban screen can be used |

**4. Restart the server** and send `/clerk roles`. The bot makes the role "Appellant" for players who are not linked. Give this role and "Linked" their right in the forum, as in the table.
Then send `/clerk check`: it says what is missing, also if players can see the staff channel.

**What players do.** They press **Appeal**. The bot shows the bans of their linked account. Whoever never linked presses **I have a code** and types the code that the ban screen in the game shows. It
works once and makes no link. Whoever is banned while they play sees the code when they try to join again. After a restart of the server they join once more for a new code. A code shows only for server bans, so for a role ban the account has to be linked. Then they answer four short questions. The answer of staff stands in the public post, and the button
**Appeal** shows it too. The bot sends no private message.

**What staff do.** Each appeal is a message in `appeals-staff`, with a thread for the details and for talking. Staff need the right `BAN`, a linked main account and `clerkconfirm`. The buttons act at once
after a form with a reason, **which the player and everybody else can read**. So name no other accounts and no staff in it.

| Button | What happens |
|---|---|
| **Show the reason** | The public post shows the reason of the ban as it was typed. Before that it only shows date and length |
| **Write a public version** | The post shows your own text instead. Use this if the reason names other people |
| **Accept** | Lifts the ban |
| **Shorten the ban** | Sets an earlier end. Write for example `12 hours`, `3 days`, `2 weeks` or `1 month`, counted from now, or a date like `2030-01-31 18:00` in UTC |
| **Deny** | The ban stays. For a server ban without an end this is final. For the others the next appeal is possible after 30 days, also after **Shorten the ban**, except if whoever gave the ban shortened it |
| **Allow another appeal** | Appears when an appeal is closed and the player would have to wait, or could not appeal again. For example for somebody who brings a voucher. Only staff see the reason |

- Whoever gave the ban may lift or shorten it, but not deny the appeal. If they shorten it, the player can appeal again at once, so that somebody else can decide. Nobody decides about a ban on an account or computer of their own.
- Accepted and shortened bans count for the 5 lifted bans per person and hour. `clerkstop` stops these buttons too.
- After a ban in the running round, staff see the appeal at once. The public post appears when the round is over.
- If the message for staff begins with "Careful", the ban does not name this player and only matches their connection or computer. There is no public post then, and accepting also frees the person whom the ban names.
- If a ban ends or is lifted in the game, its appeal closes by itself within a minute.
- `/links erase` also deletes the public posts of that person, within a minute or two and also during a ban. The threads for staff stay. The number of a linked account waits for the end of the server ban, like the link itself.
  If the person writes another appeal after that, it has a public post again.
- The link that the ban screen shows is `appeal` in the section `[infolinks]`. Without that line it is the address of our own Discord.

## Moving from the test Discord to the real one

1. Invite the bot to the real server (step 3) and put its role high enough (step 4).
2. Make the channels there (step 6).
3. Put the numbers of the new server and its channels into the config file (step 7), also the address in `[rmc]` and the patron roles. The token stays the same.
4. Restart the server, then do step 9 again from `/clerk check` on.

Accounts that are linked stay linked. Roles and messages are made new on the real server.

Ban appeals that have no decision yet come along: the bot makes their posts new as soon as the three channels for appeals are set, and says so in the staff log. Appeals that are closed stay on the old server.
So do these two things **before** the change: press **Allow another appeal** there if somebody should get one, and delete public posts there by hand if somebody wants them gone. The bot can't reach the old server any more.
