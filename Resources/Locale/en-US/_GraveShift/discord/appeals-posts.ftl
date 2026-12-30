# Ban appeals, part B: the public post, the message and thread for staff, the reason of the ban, the role "Appellant".
# Plain and polite, without the clerk's humour. Texts for the public must not name staff or other accounts.

# The title of both threads. The bot finds a post again by the part in front of the name, so keep the number there.
clerk-appeal-title = Appeal { $number }: { $name }

clerk-appeal-length = { $unit ->
    [days] { $count } days
    [hours] { $count } hours
   *[minutes] { $count ->
        [one] one minute
       *[other] { $count } minutes
    }
}
clerk-appeal-ban-times = Banned on { $since }, { $ends ->
    [true] for { $length }, until { $end }
   *[false] with no end date
}.
clerk-appeal-nothing = (nothing)

# The public post
clerk-appeal-post = **Appeal { $number }: { $name } asks staff to look again at a { $role ->
    [true] ban from roles
   *[false] ban from the game server
}.**
clerk-appeal-post-reason = Reason of the ban, as released by staff:
clerk-appeal-post-no-reason = Staff have not released the reason of the ban.
clerk-appeal-post-note =
    The player's answers are below. The player, staff and everybody who has linked their game account may write here. Please stay polite and on the subject. Staff decide, and the decision will be posted here.
    This is only for bans in the game. Bans on this Discord server are handled elsewhere.

# The answers of the player. The last one is only for staff.
clerk-appeal-wrote-happened = **What happened?**
clerk-appeal-wrote-why = **Why should the ban be lifted?**
clerk-appeal-wrote-changes = **What will be different from now on?**
clerk-appeal-wrote-others = **Other accounts they used (never shown in public)**

# The message in the staff channel
clerk-appeal-card-connection = **Careful: this ban does not name the player. It only matches their connection or computer. Lifting it also frees the person whom it names.**
clerk-appeal-card = **Appeal { $number }: { $name }**
    Account { $account }, { $known ->
        [true] on Discord { $discord }
       *[false] the Discord account was removed
    }, sent in { $time }
clerk-appeal-ban = { $role ->
    [true] Role ban { $number } ({ $roles })
   *[false] Server ban { $number }
} since { $since }, { $ends ->
    [true] for { $length }, until { $end }
   *[false] with no end date
}, given by { $named ->
    [true] { $by }
   *[false] nobody in particular
}
clerk-appeal-card-reason = Reason: { $reason }
clerk-appeal-card-others = It also names: { $names }. A decision counts for all of them.
clerk-appeal-card-public = Public post: { $thread }. { $reason ->
    [true] It shows a reason of the ban.
   *[false] It does not show the reason of the ban.
}
clerk-appeal-card-public-never = There is no public post for this appeal.
clerk-appeal-card-public-removed = The public post was removed, because the player had their data removed.
clerk-appeal-card-public-round = The public post waits until round { $round } is over.
clerk-appeal-card-public-soon = There is no public post yet.
clerk-appeal-card-thread = Details: { $thread }
clerk-appeal-card-open = **Open**
clerk-appeal-card-ended = **Closed without a decision:** the ban is over.
clerk-appeal-card-decided = **{ $status ->
    [Accepted] Accepted, the ban is lifted
    [Shortened] Shortened, the ban ends { $end }
   *[Denied] Denied
}** by { $by }, { $time }{ $applied ->
    [true] {""}
   *[false] {" "}(not carried out yet)
}
    Reason: { $reason }
clerk-appeal-card-next = { $never ->
    [true] No other appeal against this ban, unless staff allow one.
   *[false] Next appeal possible from { $time }.
}
clerk-appeal-card-allowed = { $by } allowed another appeal, { $time }. Reason: { $reason }

# In the thread for staff
clerk-appeal-details-reason = **Full reason of the ban**
clerk-appeal-details-accounts = { $kind ->
    [ban] **Also named by this ban:**
    [linked] **Linked to this Discord account:**
    [before] **Linked to it before:**
   *[people] **Other Discord accounts that this game account belongs or belonged to:**
} { $names }
clerk-appeal-details-not-linked = This Discord account is not linked to a game account. The player used a code from the ban screen.
clerk-appeal-details-bans = { $count ->
    [0] **No other bans** on this account or its computer.
    [one] **One other ban** on this account or its computer:
   *[other] **{ $count } other bans** on this account or its computer:
}
clerk-appeal-details-ban = { $ban }, { $state ->
    [active] still active
    [lifted] lifted
   *[over] over
}{ $match ->
    [true] {" "}(only the same computer, names { $names })
   *[false] {""}
}. Reason: { $reason }
clerk-appeal-details-more = There are older ones. The command "/lookup" shows them.
clerk-appeal-details-appeals = **Earlier appeals against this ban:**
clerk-appeal-details-appeal = Appeal { $number } by { $name }, { $time }: { $status }. { $reason }
clerk-appeal-details-notes = { $count ->
    [0] There are no notes about this account.
    [one] There is one note about this account. The command "/lookup" shows it to those who may read it.
   *[other] There are { $count } notes about this account. The command "/lookup" shows them to those who may read them.
}

# The reason of the ban in the public post. Discord allows 80 characters for a button, 45 for title and field, and 100 for the hint.
clerk-appeal-button-show = Show the reason
clerk-appeal-button-write = Write a public version
clerk-appeal-button-change = Change the public reason
clerk-appeal-reason-form = Reason of the ban, for the public
clerk-appeal-reason-field = What everybody will read
clerk-appeal-reason-hint = Please name no other accounts, no staff and nothing private.
clerk-appeal-reason-empty = Please write a text. Nothing changed.
clerk-appeal-reason-none = This ban has no reason that could be shown. Please write a public version.
clerk-appeal-reason-there = The public post shows a reason already. Use "Change the public reason" to replace it.
clerk-appeal-reason-closed = This appeal is closed already. Nothing changed.
clerk-appeal-reason-no-post = This appeal has no public post, or the ban is gone. Nothing changed.
clerk-appeal-reason-done = { $waits ->
    [true] Done. The public post will show it as soon as it is there.
   *[false] Done. The public post shows it in a moment.
}
clerk-appeal-reason-log = { $typed ->
    [true] writes a public reason for ban { $ban } into appeal { $number }: { $text }
   *[false] shows the full reason of ban { $ban } in the public post of appeal { $number }
}
clerk-appeal-post-stuck = I can't delete the public post of appeal { $number }, although the player had their data removed. Please delete it by hand, or give me the right "Manage Threads" in that forum.

# The role for people with an open appeal whose game account is not linked
clerk-appeal-role = Appellant
clerk-appeal-role-given = Has an open ban appeal
clerk-appeal-role-taken = No longer needs it for a ban appeal
clerk-appeal-role-fault = I can't give or take the role "Appellant", which lets people without a link write in their own appeal. The command "/clerk check" says why.
clerk-appeal-not-yours = { $person }, with your role you may only write in your own appeal, so I took your message away. If you link your game account, you may write in the others too.

# Data removal
clerk-appeal-erase = This person has sent in ban appeals. The public posts will be deleted, with everything that others wrote in them. The threads for staff stay.
clerk-appeal-erase-now = The public posts of their ban appeals do not wait for that. They will be gone within a minute or two.

# Lines for "/clerk check"
clerk-appeal-check-partly = Ban appeals are switched off: they need all three channels in the settings.
clerk-appeal-check-write = The role "{ $role }" can't read and write in the posts of the forum for ban appeals. It needs "View Channel", "Read Message History" and "Send Messages in Threads" there.
clerk-appeal-check-own-posts = The role "{ $role }" can open posts of its own in the forum for ban appeals. Please take away "Create Posts" there.
clerk-appeal-check-seen = The role "{ $role }" can see the staff channel for ban appeals. Please take away "View Channel" there.
clerk-appeal-check-unknown = I could not find out what the role "{ $role }" may do in the channels for ban appeals.
clerk-appeal-check-fine = Ban appeals: players can write in the forum, and only staff see the staff channel.
