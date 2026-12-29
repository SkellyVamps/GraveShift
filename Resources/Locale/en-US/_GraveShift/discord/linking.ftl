# The Night Clerk: linking Discord with game accounts. Dry, tired, polite, short. No exclamation marks, no emoji.

clerk-feature-linking = linking accounts
clerk-discord-person = { $name } (Discord number { $number })
clerk-discord-number = with the number { $number }

# The role on Discord, and what Discord's audit log says when it changes
clerk-linked-role = Linked
clerk-linked-role-given = Linked to a game account
clerk-linked-role-taken = No longer linked to a game account
clerk-linked-role-fault = I can't give or take the role "{ $role }". The command "/clerk check" says why, and "/clerk roles" makes it again if it is gone.

# The message in the linking channel
clerk-link-panel =
    Hand me the code from the lobby and I will put your name in the book. It takes a minute. I have all night.

    In the lobby of the game, click "Link Discord Account" and copy the code. Then use the button below, or "/link". A code works once, for { $minutes ->
        [one] one minute
       *[other] { $minutes } minutes
    }.
    Never give this code to anybody. Nobody who helps you needs it.
clerk-link-panel-coins = { $hours ->
    [0] Whoever links gets { $coins }, once.
    [one] Whoever links gets { $coins }, once, after one hour of playing here.
   *[other] Whoever links gets { $coins }, once, after { $hours } hours of playing here.
}
clerk-link-panel-data = I write down your Discord number and the game accounts that are or were linked to it. Staff can have that removed if you ask them.
clerk-link-button = Link my account

# The form. Discord allows 45 characters for the first two.
clerk-link-form = Link your game account
clerk-link-form-code = Code from the lobby
clerk-link-form-hint = Paste the whole code here

# Answers to a code
clerk-link-done = You are in the book, { $name }.
clerk-link-coins-paid = There are { $coins } in your drawer.
clerk-link-coins-later = { $coins } follow when you have played { $hours ->
    [one] one hour
   *[other] { $hours } hours
} here. So far the clock says { $played } h { $minutes } min.
clerk-link-coins-before = The coins for linking were paid out before. They only come once.
clerk-link-bad-code = That code is wrong, used or too old. Fetch a fresh one from the lobby. I will be here.
clerk-link-too-many = That was a lot of wrong codes. Let us both rest for an hour.
clerk-link-already-yours = { $name } is in the book already, right next to you.
clerk-link-already-taken = { $name } is linked to another person on Discord. If that is a mistake, ask staff.
clerk-link-has-main = You have an account in the book already. If you play with a second one, ask staff to add { $name }.
# In the game
clerk-link-coins-message = You got { $coins } for linking your Discord account.
clerk-link-owner = Your account is now linked to the Discord account { $discord }. If that was not you, tell staff.

# Unlinking
clerk-unlink-nothing = You are not in the book. There is nothing to cross out.
clerk-unlink-too-soon = You did that not long ago. The next time is { $time }.
clerk-unlink-card = I will cross out { $names }.{ $count ->
    [one] {""}
   *[other] {" "}All of them go together. You can link one again by yourself, the others only with the help of staff.
}{ $days ->
    [0] {""}
    [one] {" "}After that you can't unlink again for one day.
   *[other] {" "}After that you can't unlink again for { $days } days.
}
clerk-unlink-done = Crossed out. The door stays open.

# Asking staff in the game
clerk-confirm-question = The Discord account { $discord } wants to act with your staff rights. If that is you, type "clerkconfirm" in the console. If not, type "clerkconfirm off" and tell a host.
cmd-clerkconfirm-desc = Allows the Discord account that is linked to you to use your staff rights, or takes that back.
cmd-clerkconfirm-help = Usage: clerkconfirm [off]
    Only for staff, and only for your own account. If you did not link your Discord account yourself, or if it was stolen, use "clerkconfirm off".
    That ends the link at once, also those of your extra accounts, and works after "clerkstop" too. You can link a Discord account again later.
cmd-clerkconfirm-done = The Discord account { $discord } can use your staff rights now.
cmd-clerkconfirm-already = The Discord account { $discord } can use your staff rights already. To take that back, type "clerkconfirm off".
cmd-clerkconfirm-off-done = The link with the Discord account { $discord } has ended. It has none of your staff rights any more.
cmd-clerkconfirm-off-no-staff = Only staff can do that here. Use the command /unlink on Discord, or ask staff.
clerk-withdrawn-reason = Ended by the owner of the account with "clerkconfirm off"
cmd-clerkconfirm-no-staff = There is nothing to confirm. Only staff need this.
cmd-clerkconfirm-not-linked = Your account is not the main account of anybody on Discord. Link it first.

# Notices for staff, in the staff log and in the game
clerk-staff-linked = The staff account { $name } is now linked to { $discord }. It gives no rights on Discord until its owner types "clerkconfirm" in the game.
clerk-staff-main = { $name } is now the main account of { $discord }. A staff account is involved, so staff rights have to be confirmed anew in the game.
clerk-staff-confirmed = { $name } has confirmed in the game that { $discord } may use their staff rights.
clerk-staff-withdrawn = { $name } has ended the link with { $discord } from inside the game. That Discord account may be in the wrong hands.
clerk-staff-banned = { $discord } has linked { $name }. The account { $banned } belongs to the same person or was linked to one of their accounts, and has an active ban: number { $ban }, until { $end }. Reason: { $reason }
clerk-staff-banned-forever = it is lifted

# The commands. Discord allows 100 characters for a description.
clerk-command-link = Links your Discord account with your game account
clerk-command-link-code = The code from the lobby. Nobody else sees it
clerk-command-unlink = Ends the link between your Discord account and the game
clerk-command-links-show = Shows which accounts are and were linked. Name a player or a person on Discord
clerk-command-links-add = Links one more game account to a person on Discord
clerk-command-links-main = Changes which linked account of a person is the main one
clerk-command-links-remove = Ends the link of a game account
clerk-command-links-erase = Removes all links of a person and their history
clerk-option-user = The person on Discord
clerk-option-player = Name of the game account, exactly as it is written, or its number
clerk-option-reason = Why. It is kept with the link

# Answers to staff
clerk-links-incomplete = Something is missing on that form. Fill in all of it.
clerk-links-unknown = I know nobody called { $name }. Mind the capital letters. Whoever has never been on this server can't be linked.
clerk-links-no-touch = One of these accounts belongs to staff with rights that yours does not have. I am not touching that.
clerk-links-bot = That is a bot. It does not play.
clerk-links-not-linked = { $name } is not linked.
clerk-links-already = { $name } is linked to { $discord } already.
clerk-links-taken = { $name } is linked to another person. "/links show" says to whom.
clerk-links-others-left = { $name } is the main account of { $discord }, and there are others. Make another one the main account first, with "/links main".
clerk-links-main-already = { $name } is the main account of { $discord } already.
clerk-links-added = { $name } is in the book as an extra account of { $discord }.
clerk-links-added-main = { $name } is in the book for { $discord }, as the main account, since there was no other.
clerk-links-main-done = { $name } is the main account of { $discord } now.
clerk-links-removed = { $name } is crossed out for { $discord }.

clerk-links-add-card = I will link { $name } to { $discord }. { $first ->
    [true] It becomes the main account, because there is no other.
   *[false] It becomes an extra account. The main account stays { $main }.
}
clerk-links-main-card = I will make { $name } the main account of { $discord }. So far it is { $old }. If it belongs to staff, its rights have to be confirmed in the game first.
clerk-links-remove-card = I will end the link between { $name } and { $discord }.
clerk-links-card-account = Account { $account }, first seen { $first }, last seen { $last }.
clerk-links-card-reason = Reason: { $reason }

clerk-links-erase-card = I will remove everything I have on { $discord }: { $count ->
    [0] there are no accounts, but I will look again.
    [one] the link to { $names } and its history.
   *[other] the links to { $names } and their history.
} Nobody can bring that back. With an active ban on one of the accounts it happens when the ban is over. I also forget that this person had the coins for linking, so they can get them again with another game account. Patron perks that came from a role here end at once, with everything that was chosen for them.
clerk-links-erased = I have removed what I had on { $discord }.
clerk-links-erase-later = One of the accounts of { $discord } is banned. I have made a note, and it all goes when the ban is over.
clerk-links-erase-nothing = I have nothing on { $discord }.

clerk-links-show-whom = Name a player or a person on Discord, then I will look.
clerk-links-show-person = { $discord }: { $count ->
    [0] no linked account now.
    [one] one linked account.
   *[other] { $count } linked accounts.
}
clerk-links-show-nobody = { $name } is not linked now.
clerk-links-show-link = { $name }{ $main ->
    [true] , main account
   *[false] , extra account
}, since { $date }, by { $staff ->
    [true] { $by }
   *[false] the player
}.{ $explained ->
    [true] {" "}Reason: { $reason }.
   *[false] {""}
}{ $rights ->
    [open] {" "}Staff rights are not confirmed.
    [given] {" "}Staff rights are confirmed.
   *[none] {""}
}
clerk-links-show-before = Earlier:
clerk-links-show-ended = { $name } with { $discord }, { $date } to { $end }{ $ended ->
    [game] , ended by { $by }
    [player] , ended by the player
   *[unknown] {""}
}.{ $explained ->
    [true] {" "}Reason: { $reason }.
   *[false] {""}
}
clerk-links-date-unknown = an unknown date

# For the staff log
clerk-links-log-show = the links of { $who }
clerk-links-log-add = links { $name } to { $discord }. Reason: { $reason }
clerk-links-log-main = makes { $name } the main account of { $discord }
clerk-links-log-remove = ends the link between { $name } and { $discord }. Reason: { $reason }
clerk-links-log-erase = removes the data of { $discord }
clerk-links-log-result = { $status ->
    [done] done
    [doneasmain] done, as the main account
    [nochange] it was like that already
    [alreadytaken] nothing, the account is linked to another person
    [notlinked] nothing, there is no such link
    [unknownplayer] nothing, the account has never been here
    [otherlinksleft] nothing, it is the main account and there are others
    [erased] removed
    [afterban] waits for the end of a ban
   *[other] nothing was there
}
