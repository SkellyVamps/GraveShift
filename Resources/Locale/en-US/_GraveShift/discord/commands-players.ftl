# The Night Clerk: kicks, bans, notes and warnings. Part of the staff commands. Never a joke in here.

# Discord allows 100 characters for a description.
clerk-command-kick = Disconnects a player, who can come back at once
clerk-command-ban = Bans a player from the server
clerk-command-roleban = Bans a player from a job, an antagonist or a whole department
clerk-command-unban = Lifts a ban or role ban
clerk-command-note = Writes a note about a player
clerk-command-warn = Writes a message that pops up for the player, who has to confirm it

clerk-option-why = Why. The player can read it
clerk-option-unban-why = Why. It goes into the staff log
clerk-option-length = How many of the units. Leave it out for a permanent ban
clerk-option-unit = Minutes, hours, days, weeks, or permanent
clerk-option-severity = How bad it was. High if you leave it out
clerk-option-role = A job, an antagonist or a department
clerk-option-ban = Number of the ban
clerk-option-note = What the note says
clerk-option-warning = What the player will read
clerk-option-note-severity = How bad it is
clerk-option-secret = Whether only staff can read it

clerk-option-unit-minutes = Minutes
clerk-option-unit-hours = Hours
clerk-option-unit-days = Days
clerk-option-unit-weeks = Weeks
clerk-option-unit-permanent = Permanent
clerk-option-severity-none = None
clerk-option-severity-minor = Minor
clerk-option-severity-medium = Medium
clerk-option-severity-high = High

clerk-players-no-text = There is nothing in that text that I can read. Write it again.

# "/kick"
clerk-kick-card = **Disconnect a player.** They can come back at once.
    { $player }
    Reason, which they will read: { $reason }
clerk-kick-log = disconnects { $player }. Reason: { $reason }
clerk-kick-away = They are not in the game. There is nobody to disconnect.
clerk-kick-done = { $name } is disconnected.
# The player reads this in the game.
clerk-kick-message = You were disconnected by staff. Reason: { $reason }

# "/ban" and "/roleban"
clerk-ban-server = the server
clerk-ban-permanent = with no end date
clerk-ban-length = for { $number } { $unit ->
    [minutes] { $one ->
        [true] minute
       *[false] minutes
    }
    [hours] { $one ->
        [true] hour
       *[false] hours
    }
    [days] { $one ->
        [true] day
       *[false] days
    }
   *[weeks] { $one ->
        [true] week
       *[false] weeks
    }
}
clerk-ban-length-missing = Say how long: either a length with its unit, or the unit "Permanent" and no length. I don't guess with bans.
clerk-ban-card = **Ban from { $from }, { $length }.**
    { $player }
    Severity: { $severity }. { $computer }
    Reason, which they can read: { $reason }
clerk-ban-computer-banned = The computer they used last is banned too.
clerk-ban-computer-spared = Only the account is banned, not the computer: somebody with the same rights as you, or higher ones, uses it too.
clerk-ban-computer-unknown = Only the account is banned. I know no computer of theirs.
clerk-ban-log = bans { $player } from { $from }, { $length }. Severity: { $severity }. Reason: { $reason }
clerk-ban-done = { $name } is banned from { $from }, { $ends ->
    [true] until { $end }
   *[false] with no end date
}. This is ban { $number }. { $computer }

# $id is only shown if several antagonists have the same name.
clerk-roleban-role = { $name } ({ $kind ->
    [department] whole department
    [job] job
   *[antag] antagonist
}{ $twin ->
    [true] , { $id }
   *[false] {""}
})
clerk-roleban-unknown-role = I know no role with that name, or more than one. Pick one from the list.

# "/unban"
clerk-unban-card = **Lift { $role ->
    [true] role ban
   *[false] server ban
} { $number }.**
    { $player }
    { $role ->
        [true] Banned from { $roles }, since
       *[false] Banned since
    } { $since }, { $ends ->
        [true] until { $end }
       *[false] with no end date
    }.{ $more ->
        [true] {" "}This ban also names { $others }, and it ends for them too.
       *[false] {""}
    }
    Reason of the ban: { $reason }
    Why it is lifted: { $why }
clerk-unban-log = lifts { $role ->
    [true] role ban
   *[false] server ban
} { $number } of { $player }. Why: { $why }
clerk-unban-unknown = There is no ban with that number that names { $name }. Pick one from the list.
clerk-unban-own-computer = That ban also names a computer of your own. Somebody else has to lift it.
clerk-unban-done = Ban { $number } is lifted.
clerk-unban-gone = Ban { $number } does not exist any more.
clerk-unban-already = Somebody has lifted ban { $number } already.
clerk-unban-over = Ban { $number } is over already.
# A suggestion while somebody types. It is cut after 100 characters.
clerk-unban-choice = { $number }: { $role ->
    [true] role ban
   *[false] server ban
}, { $ends ->
    [true] until { $end }
   *[false] no end date
}: { $reason }

# "/note" and "/warn". The staff log never gets the text, or whether a note is secret.
clerk-note-card = **Write a note.** Severity: { $severity }. { $secret ->
    [true] Only staff can read it.
   *[false] It is not secret.
}
    { $player }
    The note: { $text }
clerk-note-log = writes a note about { $player }
clerk-note-done = Note { $number } about { $name } is written.
clerk-note-done-log = number { $number }
clerk-note-nobody = This account has never been on the server, so nothing can be written about it.
clerk-warn-card = **Write a message to a player.** It pops up at once if they are in the game, and otherwise when they join, until they confirm it.
    { $player }
    The message: { $text }
clerk-warn-log = writes a message to { $player }
clerk-warn-done = Message { $number } to { $name } is written. { $shown ->
    [true] They are in the game, so they have it on their screen now.
   *[false] They will see it when they join.
} The command "/lookup" shows whether it was read.
