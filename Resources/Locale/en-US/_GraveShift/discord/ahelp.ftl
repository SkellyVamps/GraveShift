# The Night Clerk: admin help. Dry, tired, polite, short. No exclamation marks, no emoji.

clerk-feature-ahelp = admin help
clerk-feature-ahelp-ping = the ping for admin help that nobody in the game can answer

# In the game, in front of a line that staff wrote on Discord. The backslashes keep it from being read as markup.
clerk-ahelp-flag = \[Discord\]

# In the game, behind the name of whoever answered while the player was away
clerk-ahelp-late-minutes = (written { $count ->
    [one] one minute
   *[other] { $count } minutes
} ago)
clerk-ahelp-late-hours = (written { $count ->
    [one] one hour
   *[other] { $count } hours
} ago)
clerk-ahelp-late-days = (written { $count ->
    [one] one day
   *[other] { $count } days
} ago)

# On Discord, the message in the channel. The thread with the conversation hangs on it.
clerk-ahelp-thread = { $name }, round { $round }
clerk-ahelp-start = **{ $name }**, round { $round }. What you write in the thread goes to them, except for lines that start with //.
clerk-ahelp-start-closed = **{ $name }**, round { $round }. Closed.
clerk-ahelp-previous = They have been here before: { $thread }

# On Discord, a line in the thread. $place is one of the two words below, $title the title of a staff member in the game.
clerk-ahelp-from-game = Game
clerk-ahelp-from-discord = Discord
clerk-ahelp-no-title = Staff
clerk-ahelp-line = **[{ $place }] { $name }:** { $text }
clerk-ahelp-line-staff = **[{ $place }] [{ $title }] { $name }:** { $text }
clerk-ahelp-line-secret = **[{ $place }] [{ $title }] { $name } (staff only):** { $text }
# $text is what the game says, such as "has disconnected."
clerk-ahelp-notice = [Game] { $name } { $text }

# On Discord, what the bot adds to a conversation
clerk-ahelp-left = { $name } has left. I will hand them your answer when they come back.
clerk-ahelp-on-the-way = { $name } is not in the game yet, only on the way. I will hand them your answer when they arrive.
# The player wrote more than Discord takes, or staff closed the conversation while a lot was still waiting
clerk-ahelp-left-out = That was too much paper. I left out { $count ->
    [one] one more post
   *[other] { $count } more posts
} from the player. The game shows all of it.
clerk-ahelp-elsewhere = I was away. From { $from } to { $to } the webhook took the messages, so look for them there.

# On Discord, closing a conversation
clerk-ahelp-close = Close
clerk-ahelp-closing = I am closing it. Whoever writes there again opens it again.
clerk-ahelp-close-already = That one is closed already.
clerk-ahelp-close-unknown = I have no file on that conversation.
clerk-ahelp-closed = { $name } has closed this. If one of you writes again, I open it again.
clerk-ahelp-closed-round = That round is over, so I have closed this. If the player writes again, I start a new page.

# Hints to staff who wrote in a thread. Everybody in the thread can read them.
clerk-ahelp-hint = { $person } { $text }
clerk-ahelp-need-link = I can't pass that on. I don't know who you are in the game. Link your account first, then say it again.
clerk-ahelp-need-confirm = I can't pass that on, because your link is not confirmed yet. Type "clerkconfirm" in the game's console, then say it again.
clerk-ahelp-denied = I can't pass that on. Your account does not have the right to answer admin help.
clerk-ahelp-mixed-mark = There is a // in the middle of that. I sent nothing. Put the private part on a line of its own.
clerk-ahelp-attachment = I passed on the words. The picture stays here, the game has no wall to hang it on.
clerk-ahelp-only-attachment = I can only carry words. The picture stays here, the game has no wall to hang it on.
clerk-ahelp-too-fast = You write faster than I can carry. The last part stayed here.
