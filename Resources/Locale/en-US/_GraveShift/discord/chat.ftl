# The Night Clerk: chat between the game and Discord. Dry, tired, polite, short. No exclamation marks, no emoji.

# On Discord, a line that somebody wrote in the game: admin chat, or out-of-character chat before and after the round
clerk-chat-from-game = **[Game] { $name }:** { $text }

# In the game, a line that somebody wrote in the thread of the round. The backslashes keep the flag from being read as markup.
clerk-ooc-line = OOC: [bold]\[Discord\] { $name }:[/bold] { $text }

# Hints to whoever wrote on Discord. Everybody in the channel can read them.
clerk-chat-hint = { $person } { $text }
clerk-chat-need-link = I can't pass that on, because I don't know who you are in the game. Link your account first, then say it again.
clerk-chat-too-fast = You write faster than I can carry. The last part stayed here.
clerk-chat-too-long = That is more than the game lets me carry. I passed on the first { $count ->
    [one] character
   *[other] { $count } characters
}.
clerk-chat-picture = I passed on the words. What you pinned to them stays here.
clerk-chat-only-picture = I can only carry words to the game. That one stays here.
clerk-admin-chat-need-confirm = I can't pass that on, because your link is not confirmed yet. Type "clerkconfirm" in the game's console, then say it again.
clerk-ooc-refused = That line stays here. I did not pass it on.
clerk-ooc-closed = Staff closed OOC. I am not going to argue with them.
