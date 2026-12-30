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
- The answer is only visible to the one who asked. A button shares one's own standing in the channel, at any time, but only with points of rounds that are settled; bans are never shared.

## Admin commands

- Round and server: start, end and restart the round, set the next game mode (hidden from players until the round is over), announce to the server, panic bunker, roleplay level.
- Players: who is online, kick, ban, role ban, unban, note and warning.
- Each needs the same right as in the game, on the linked account.
- Safety: a second click to confirm, a log of every command in a staff channel and in the game's admin log, only in chosen staff channels, and at
  most 5 bans or kicks per person in an hour.
- The owner (setting `discord.owner_ids`, 2026-12-29) has none of the limits per hour, and the rules about staff of the same rank and about own bans
  don't hold for them, in appeals too. Rights in the game, the second click, the logs, the staff channels and the stop switch still count.

### The staff menu (owner, 2026-12-29)

| Subject | Decision |
|---|---|
| Where | One fixed message with buttons stands in every staff command channel, and `/staff` opens the same menu. What a click opens is private to that person |
| Choosing a player | A list of who is online, or a typed name for others. Then a card with buttons: warn, note, kick, ban, role ban, unban, lookup, links |
| Length of a ban | A list: 1 hour, 1 day, 3 days, 1 week, 2 weeks, 1 month, permanent, or another length that is typed. The reason is always typed |
| Rights | Buttons without the right are hidden in the private menu, and the right is checked again at every click |
| Slash commands | Stay as they are. The menu ends in the same handlers, with the same checks, limits, second click and staff log |
| Round and server | A page of its own in the same menu (our choice, the owner may change it) |

- The bot remembers nothing about an open menu: everything stands in the ids of the buttons. So it works after hours and after a restart, and for several staff at once.
- The menu gives nothing away that the commands keep to themselves: it marks no staff, since some hide, says nothing about who can't be touched because of their rank, and names no game mode.
- A form opens before the right is checked, because Discord wants it at once. The check comes when it is sent.
- A list never opens a form directly: Discord does not report the same choice twice, so whoever closes the form could not choose it again. A button stands in between.
- One thing is wider than with the commands: whoever may open the card of a player sees in the list who is connected, while `/online` needs the right Admin. The owner is asked about it.
- Clicks that only lead somewhere have a limit of their own, 100 in 5 minutes. Every button or form that does what a command does counts for the 20 in 5 minutes of the commands and gets
  the same line in the staff log, also if the card is cancelled later (`ClerkRoute.LikeCommand`). The limits per hour for bans, lifted bans and restarts are shared too.
- Who may use which command in Discord's own settings, or needs "Time out members" there, does not reach the menu, because Discord checks that only for slash commands.
- Below the card with "Confirm" and "Cancel" stands the way back, so nobody is stuck after a restart or an error. What was typed is shown again when nothing came of it.
- Code: `StaffMenu/` for the frame, and the partial files `*.Menu.cs` beside the commands for what the buttons do.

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
| Again after a denial | Follows the server rules, see the answers below |

Built on 2026-12-29. Small points that were chosen while building stand in `Docs/upstream-sync-review.md`, "Discord bot Night Clerk, stage 6". The most important ones:

- The waiting time and "one appeal only" belong to the ban, not to the account. Each person can send in three appeals within 24 hours.
- Shortening a ban counts for the limit of lifted bans, and starts the same waiting time as a denial. If whoever gave the ban shortens it, there is no waiting time.
- The decision stands in the public post, without the name of whoever decided. The button "Appeal" shows it too. There is no private message.

## Patron perks

- Ready, but silent until the owner fills in the role numbers. There is no Patreon yet.
- Boosters of the Discord server get the lowest level, Ember, from the start.
- When somebody loses the role, the perks end after 7 days. What they chose is kept.
- Built on 2026-12-29. As long as no role number is filled in, boosters get nothing either; after that they get Ember. A lower role keeps the higher level for 7 days. Only the
  main account counts. Levels given with `patron:set` are never touched.

## Private messages to players

Only for linked players who switch them on; the bot offers it once after linking. Two kinds: points that changed in a round, and a
ban that has ended.

## Answers to the questions of the detailed plan (2026-12-28)

Where one of these differs from a table above, this one counts.

| Subject | Decision |
|---|---|
| Grave Coins for linking | Linking works at any time. The 500 coins come once the main account has 5 hours of playtime on the server |
| Unlinking with extra accounts | All links end together. The player can link the main account again alone; staff add the others again |
| Staff who stepped down in the game to play | Keep all their rights on Discord |
| Rule on several accounts | Gets the exception "unless staff have agreed beforehand and recorded it" |
| Titles in admin help | Only on answers from Discord. Answers from inside the game show the name, as before |
| Webhooks for admin help and unanswered admin help | Silent while the bot is connected; they step in when it is away |
| Looking up any player | Needs the right Admin |
| Changing the roleplay level | Needs the right Server; the same command comes to the game |
| Warning | A message that the player must confirm, at once if they are in the game, otherwise when joining. It is kept in the notes, and staff see whether it was read |
| Staff against staff | From Discord nobody can kick or ban staff with equal or higher rights. Nothing changes in the game |
| More limits per person and hour | 5 lifted bans, accepted appeals included, and 3 times ending or restarting the round |
| Ban screen in the game | No longer names the admin who banned |
| Appeal denied | A server ban without an end date gets one appeal only. For temporary bans and role bans the next one is possible after 30 days. For voucher bans staff can allow another appeal by hand |
| Reason of a ban in the public post | Staff release it, or write a public version. Until then the post shows date and length only |
| Appeal about the running round | Staff see it at once and can decide. The public post comes when the round is over |
| Somebody refused only because of a shared connection or computer | The appeal goes to the staff channel only |
| Whoever gave the ban | May lift and shorten, not deny |
| Removing a player's data | The public appeal post is deleted, the staff thread stays |
| Picture | The simple flat skull with visor and bell |
| Trial | On a new, empty Discord server that the owner makes. The owner puts the token into the config themselves |

Added for safety while planning: staff confirm their link once in the game before it gives them rights on Discord; links of a staff account can
only be changed by somebody with at least the same rights; a stop switch turns off all staff actions from Discord at once.

## Order of the work

1. Foundation (commands, buttons, forms, staff log) and linking, because everything else needs to know who somebody is.
2. Admin help and admin chat.
3. Round messages and threads.
4. Lookup, roles for standing, private messages.
5. Admin commands.
6. Ban appeals.
7. Patron perks.
8. Picture, steps for the owner, trial on a real Discord.
