# The Night Clerk: "/record" for players and "/lookup" for staff. Dry, tired, polite, short. No exclamation marks, no emoji.

# The commands. Discord allows 100 characters for a description.
clerk-command-record = Shows you your own record: playtime, standing, exams and jobs. Nobody else sees it
clerk-command-lookup = Shows the record of anybody. Name a player or a person on Discord

# A player's own record
clerk-record-text = Your file. It is thinner than mine.
clerk-record-shared = { $discord } asked me to hang this up.
clerk-record-share = Show my standing here
clerk-record-share-later = Not while a round is running or being counted, because numbers talk. Ask me again after it.
clerk-record-share-again = I hung yours up not long ago, and the wall is only so big. Ask me again in a few minutes.
clerk-record-no-standing = Nobody keeps standing at the moment. There is nothing to hang up.
clerk-record-bans = My bans
clerk-record-bans-title = Active bans of { $name }
clerk-record-bans-none = There is nothing here any more.

# The parts of a record
clerk-record-field-time = Time played
clerk-record-field-standing = Standing
clerk-record-field-exams = Exams passed
clerk-record-field-jobs = Points and exams are enough for
clerk-record-field-next = Next, and what is missing
clerk-record-field-bans = Active bans
clerk-record-field-links = Linked accounts

clerk-record-none = none yet
clerk-record-more = { $count ->
    [one] and one more
   *[other] and { $count } more
}
clerk-record-hours = { $hours } h { $minutes } min
clerk-record-time-all = Altogether: { $time }
clerk-record-time = { $department }: { $time }

# The ranks are named like the roles on Discord, see standing.ftl.
clerk-record-points = { $department }: { $points }{ $ranked ->
    [true] , { $rank }
   *[false] {""}
}
clerk-record-rank-1 = Newcomer
clerk-record-rank-2 = Night Hand
clerk-record-rank-3 = Old Guard

clerk-record-next = **{ $job }**: { $missing }
clerk-record-missing = { $department } { $have }/{ $need }

clerk-record-ban-name = **{ $role ->
    [true] Role ban
   *[false] Server ban
} { $number }**{ $role ->
    [true] {" "}({ $roles })
   *[false] {""}
}
clerk-record-ban = { $ban }, since { $since }, { $ends ->
    [true] until { $end }
   *[false] with no end date
}. Reason: { $reason }
clerk-record-no-reason = none was written down

# Lists with several pages
clerk-record-page = { $title }, page { $page } of { $pages }
clerk-record-newer = Newer
clerk-record-older = Older
clerk-record-back = Back

# "/lookup"
clerk-lookup-whom = Name a player or a person on Discord. I have a lot of drawers.
clerk-lookup-unknown = I have no file on anybody called { $name }. Mind the capital letters.
clerk-lookup-not-linked = { $discord } is not linked, so I don't know which file is theirs. Name the game account instead.
clerk-lookup-text = Account { $account }, first seen { $first }, came in last { $last }.

clerk-lookup-links-none = not linked
clerk-lookup-link = { $name }, { $main ->
    [true] main account
   *[false] extra account
}

clerk-lookup-bans = Bans ({ $count })
clerk-lookup-bans-count = { $all ->
    [0] none
   *[other] { $active } active, { $all } altogether
}
clerk-lookup-bans-title = All bans of { $name }
clerk-lookup-bans-none = There are none.
clerk-lookup-ban = { $ban }, { $state ->
    [active] active
    [lifted] lifted { $lifted }{ $lifter ->
        [true] {" "}by { $liftedby }
       *[false] {""}
    }
   *[over] over
}, since { $since }{ $named ->
    [true] {" "}by { $by }
   *[false] {""}
}, { $ends ->
    [true] until { $end }
   *[false] with no end date
}.{ $hidden ->
    [true] {" "}Hidden from the notes and from the player's own record.
   *[false] {""}
} Reason: { $reason }

clerk-lookup-notes = Notes ({ $count })
clerk-lookup-notes-title = Notes on { $name }
clerk-lookup-notes-none = There are none.
clerk-lookup-note-note = **Note { $number }** ({ $severity ->
    [minor] minor
    [medium] medium
    [high] high
   *[none] neutral
}{ $secret ->
    [true] , secret
   *[false] {""}
})
clerk-lookup-note-message = **Message { $number }** ({ $read ->
    [true] read
   *[false] not read yet
})
clerk-lookup-note-watchlist = **Watchlist { $number }**
clerk-lookup-note = { $kind }, { $since }{ $named ->
    [true] {" "}by { $by }
   *[false] {""}
}{ $ends ->
    [true] , until { $end }
   *[false] {""}
}: { $text }

# For the staff log
clerk-lookup-log = the record of { $who }
