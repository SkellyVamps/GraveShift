# Discord bot, "Night Clerk"

Asked for by the owner on 2026-12-28. The bot is part of the game server: it uses the connection to Discord that official already has
(`Content.Server/Discord/DiscordLink`), so there is nothing extra to host. It is offline whenever the game server is.

This page starts with the owner's decisions. They are final unless the owner changes them.

## General

| Subject | Decision |
|---|---|
| Name | Night Clerk |
| Voice | Fully in character: dry and tired, polite, short, deadpan |
| Commands | Slash commands. Staff commands are hidden from players |
| Picture | We draw one in the style of the webhook icons and show it to the owner first |
| Settings | In existing sections of the config wherever one fits, here `[discord]` |
| Trying it | On a test Discord or in hidden channels of the real one; the owner decides when it is ready |

## Account linking, the main purpose

| Subject | Decision |
|---|---|
| Must players link? | No, it is optional |
| Handing in the code | A message in the linking channel with a button that opens a form, and the command `/link`. Nobody else sees the code |
| Unlinking | Players themselves, once in 30 days. Old links stay in the history |
| Extra accounts | Staff with the in-game ban right can add more game accounts to one Discord account, for players who use alts on purpose and asked in advance. A reason is needed and it is logged |
| Which account counts | One main account, the first one. Staff can change which it is. The others are known alts |
| Reward | A role "Linked", and 500 Grave Coins once per person |
| New link of somebody whose earlier linked account is banned | The link works, and staff get a warning with both accounts and the ban |
| Removing somebody's data | A staff command removes links and old links. With an active ban they stay until the ban is over |

## Admin help

| Subject | Decision |
|---|---|
| Where | One thread per conversation in the admin help channel. What staff write there goes to the player |
| Name | That of the linked game account, never the Discord name, with the title and colour the account has in the game |
| Flag | Everyone sees where a message was sent from: players and staff in the game, for example "[Discord] [Moderator] Name", and each message on Discord |
| Who may answer | Staff whose linked account has the admin help right. Unlinked staff get a hint to link first |
| Notes that the player must not see | Lines that start with a mark such as `//`. They are admin-only messages in the game |
| Player has left | Staff are told, and the player gets the answer on their next join |
| Ping | A staff role, once per conversation, only when no staff member is active in the game |
| End | By a button, or a while after the round ended. In a new round a new thread opens with a link to the old one |
| Admin chat | Also connected, both ways: linked name with the flag, only for staff who may use admin chat |

## Round messages

| Subject | Decision |
|---|---|
| Style | One new message for each round, updated until the round ends |
| Shows | Players online, map, round time, light or medium roleplay, alert level. The game mode only after the round |
| Webhook for round updates | Silent while the bot is connected and has its channel. It steps in when the bot is off |
| Thread | Each round has one with the out-of-character chat of the game before and after the round, both ways |
| Who may write in the game from there | Linked players, under their game name with the flag. Others can only read |
| During the round | The thread is locked and the bot posts nothing in it, against metagaming |
| End of the thread | When the next lobby opens |
| Summary after the round | Number, map, length, game mode and results of the antagonists. No list of players |
| Ping for a new lobby | A role that players give themselves with a button |

## Roles for standing

- For each of the eight departments one of three roles, always only the highest: Newcomer (30 points), Night Hand (100) and Old Guard (200),
  for example "Engineering Night Hand".
- One role for each command job (Captain, Head of Personnel, the five department heads) for those who have the points and the exam.
- A role goes when the points fall below it.
- A staff command lets the bot create all roles.
- A short post in a channel of the owner's choice for a 200-point role or a new command qualification.

## Player lookup

- Players see their own record: playtime, standing and exams, jobs and what is missing for the next, their active bans.
- Staff can look up anyone and also see all bans and role bans, admin notes (only with the in-game right to read them), linked accounts, and when the
  player was first and last seen. Never IP addresses.
- The answer is only visible to the one who asked. A button shares one's own standing in the channel; bans are never shared.

## Admin commands

- Round and server: start, end and restart the round, set the next game mode, announce to the server, panic bunker, roleplay level.
- Players: who is online, kick, ban, role ban, unban, note and warning.
- Each needs the same right as in the game, on the linked account.
- Safety: a second click to confirm, a log of every command in a staff channel and in the game's admin log, only in chosen staff channels, and at
  most 5 bans or kicks per person in an hour.

## Ban appeals

| Subject | Decision |
|---|---|
| Proof of who appeals | The link. Whoever never linked uses a short code from the message they get when they try to join |
| Where | A public forum. The player, staff and linked players may write in it |
| Only for staff | Other accounts that the player uses, the name of the admin who banned, and a thread of their own in the staff channel with the details of the ban, earlier bans and the buttons |
| Which bans | Permanent and temporary server bans and role bans. The post says that bans on Discord itself are handled elsewhere |
| Form | What happened, why it should be lifted, what they will do differently, other accounts |
| Decision | Buttons that act at once: Accept lifts the ban, Shorten sets a new end, Deny closes it. Each needs a reason, which the player gets |
| Who decides | Staff with the ban right. Whoever gave the ban may lift it, but not deny the appeal |
| Again after a denial | After 30 days, or another time that staff set |

## Patron perks

- Ready, but silent until the owner fills in the role numbers. There is no Patreon yet.
- Boosters of the Discord server get the lowest level, Ember, from the start.
- When somebody loses the role, the perks end after 7 days. What they chose is kept.

## Private messages to players

Only for linked players who switch them on; the bot offers it once after linking. Two kinds: points that changed in a round, and a
ban that has ended.

## Order of the work

1. Foundation (commands, buttons, forms, staff log) and linking, because everything else needs to know who somebody is.
2. Admin help and admin chat.
3. Round messages and threads.
4. Lookup, roles for standing, private messages.
5. Admin commands.
6. Ban appeals.
7. Patron perks.
8. Picture, steps for the owner, trial on a real Discord.
