# Ban appeals, part A: the button, codes from the ban screen, the form and the last answer.
# Plain and polite, without the clerk's humour. Nothing here may tell a player who banned them, who decided, or anything about the ban of
# somebody else.

# Discord allows 100 characters for a description.
clerk-command-appeal = Appeal a ban in the game, or read the answer to your appeal. Nobody else sees it

# The message in the channel for appeals
clerk-appeal-my-panel =
    {"**"}Ban appeals**

    If you are banned from the game or from a role in it, you can ask staff to look at it again. Use the button below. It also shows you the answer to your last appeal.

    If your game account is linked to your Discord account, I find your bans by myself. If not, try to join the game: the ban screen shows a code for your appeal. Never give this code to anybody.

    Most appeals become a public post, with the name of your game account and your answers. You will see what is public before you write.
    I keep your appeal together with your Discord number. If you ask them, staff can have the public post removed, and that number too. The number of a linked account stays until its server ban is over.

    This is only for bans in the game. Bans on this Discord server are handled elsewhere.
clerk-appeal-my-button = Appeal
clerk-appeal-my-closed = Appeals are not open here at the moment. Please ask staff.

# The code from the ban screen. Discord allows 45 characters for the first two and 100 for the third.
clerk-appeal-my-code-button = I have a code
clerk-appeal-my-code-form = Code from the ban screen
clerk-appeal-my-code-field = Your appeal code
clerk-appeal-my-code-hint = It looks like ABCDE-FGHJK
clerk-appeal-my-code-wrong = This code is wrong, used or too old. Try to join the game again: the ban screen shows a code that works.
clerk-appeal-my-code-many = There were too many wrong codes. Please try again in an hour.

# The list of bans
clerk-appeal-my-none = { $known ->
    [true] There is no active ban on { $names }. If the game still turns you away, use the code from the ban screen.
   *[false] I don't know yet which game account is yours. If you are banned from the game, try to join it: the ban screen shows a code. Then use the button below.{ $linking ->
        [true] {" "}If you are only banned from a role, link your account first in { $channel }.
       *[false] {" "}If you are only banned from a role, link your account first.
    }
}
clerk-appeal-my-several = There are { $count } active bans. Choose the one that you want to know more about or appeal against.{ $more ->
    [true] {" "}The list shows the newest { $shown }.
   *[false] {""}
}
clerk-appeal-my-menu = Choose a ban
clerk-appeal-my-choice = { $named ->
    [true] { $role ->
        [true] Role ban { $number }: { $roles }
       *[false] Server ban { $number }
    }
   *[false] A ban that only matches your connection or computer
}{ $several ->
    [true] {" "}({ $name })
   *[false] {""}
}
clerk-appeal-my-choice-state = { $state ->
    [Possible] You can appeal
    [Open] There is an open appeal
    [Decided] Decided, takes effect in a moment
    [TooSoon] You can appeal again later
    [Never] No further appeal is possible
    [TooMany] You have sent in too many appeals today
   *[other] Over
}
clerk-appeal-my-gone = This ban is over, or your code was used or is too old. Please use the button "Appeal" again.

# One ban
clerk-appeal-my-ban = **{ $role ->
    [true] Role ban
   *[false] Server ban
} { $number }** of { $name }{ $role ->
    [true] {" "}({ $roles })
   *[false] {""}
}, since { $since }, { $ends ->
    [true] until { $end }
   *[false] with no end date
}.
clerk-appeal-my-reason = Reason: { $reason }
clerk-appeal-my-match = **{ $name } is not banned**, but its connection or computer matches a ban on another account. I can't tell you more about that ban. If you have nothing to do with it, tell staff in an appeal.
clerk-appeal-my-state = { $state ->
    [Possible] You can appeal against this ban.
    [Open] There is an open appeal against this ban. Please wait for the answer.{ $posted ->
        [true] {" "}The post is here: { $post }
       *[false] {""}
    }
    [Decided] Staff have decided. The ban changes in a moment.
    [TooSoon] The last appeal was answered not long ago. The next one is possible from { $time }.
    [Never] The last appeal was final. Another one against this ban is not possible, unless staff allow it.
    [TooMany] You have sent in too many appeals within a day. The next one is possible from { $time }.
   *[other] This ban is over. There is nothing left to appeal against.
}
clerk-appeal-my-before = { $next ->
    [never] This ban has no end date, so there is only one appeal. If it is denied, that is final.
    [later] If your appeal is denied, the next one is possible after { $days ->
        [one] one day
       *[other] { $days } days
    }.
   *[unknown] This may be your only appeal, so write down everything that matters.
}
    There are four short questions, and you have { $minutes } minutes. { $named ->
        [true] Everybody will be able to read the first three answers, together with the name of this account and the date and length of the ban. Only staff read the last one, about other accounts.
       *[false] Only staff will read this appeal. There is no public post. Use the button "Appeal" again later to see the answer.
    }
clerk-appeal-my-write = Write the appeal

# The form. Discord allows 45 characters for the title and the questions, and 100 for the hints.
clerk-appeal-my-form = Ban appeal
clerk-appeal-my-field-happened = What happened?
clerk-appeal-my-field-why = Why should the ban be lifted?
clerk-appeal-my-field-changes = What will be different from now on?
clerk-appeal-my-field-others = Other accounts you used (only for staff)
clerk-appeal-my-hint-happened = Tell it from your side, in your own words
clerk-appeal-my-hint-why = It can also be enough if the ban was shorter
clerk-appeal-my-hint-changes = What you will do differently if you play here again
clerk-appeal-my-hint-others = Names of all other game accounts you have played with. Leave it empty if there are none
clerk-appeal-my-late = This form is no longer valid. Please use the button "Appeal" again.
clerk-appeal-my-incomplete = Please answer the first three questions. Use the button "Write the appeal" again.
clerk-appeal-my-sent = Your appeal was sent to staff. { $place ->
    [now] Its post will appear in { $forum } in a moment. You can add to it there.
    [round] Its post will appear in { $forum } when the round in which you were banned is over. Staff can read it already.
   *[staff] Only staff can read it.
} When it is decided, the button "Appeal" shows you the answer.

# The answer
clerk-appeal-my-answer-title = Answer to your last appeal
clerk-appeal-my-answer = { $status ->
    [Accepted] Your appeal{ $hidden ->
        [true] {" "}was accepted. That ban no longer keeps you out.
       *[false] {" "}against ban { $number } was accepted. The ban is lifted.
    }
    [Shortened] Your appeal{ $hidden ->
        [true] {" "}was accepted in part. The ban ends earlier now. The ban screen in the game shows when.
       *[false] {" "}against ban { $number } was accepted in part. The ban now ends { $end }.
    }
    [Denied] Your appeal{ $hidden ->
        [true] {" "}was denied.
       *[false] {" "}against ban { $number } was denied.
    }
   *[other] Your appeal{ $hidden ->
        [true] {" "}was closed, because that ban is over.
       *[false] {" "}against ban { $number } was closed, because the ban is over.
    }
}
clerk-appeal-my-answer-reason = Reason: { $reason }
