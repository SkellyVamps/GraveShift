# Ban appeals, part C: decisions, allowing another appeal, closing the posts, log lines.

# Buttons, and the titles of their forms. A title has at most 45 characters.
clerk-appeal-do-accept = Accept
clerk-appeal-do-accept-form = Accept the appeal and lift the ban
clerk-appeal-do-shorten = Shorten the ban
clerk-appeal-do-shorten-form = Let the ban end earlier
clerk-appeal-do-deny = Deny
clerk-appeal-do-deny-form = Deny the appeal
clerk-appeal-do-again = Allow another appeal
clerk-appeal-do-again-form = Allow another appeal against this ban

# Fields of the forms: at most 45 characters, the hints 100.
clerk-appeal-decision-reason = { $player ->
    [true] Reason, which the player will read
   *[false] Reason, only for staff
}
clerk-appeal-decision-reason-hint = { $player ->
    [true] It may be shown in public. Please name no other accounts and no staff.
   *[false] For example the voucher that the player has brought.
}
clerk-appeal-decision-end = New end of the ban
clerk-appeal-decision-end-hint = From now: 12 hours, 3 days, 2 weeks, 1 month. Or a date in UTC: 2030-01-31 18:00

# Answers to staff
clerk-appeal-decision-no-reason = Please write a reason. Nothing happened.
clerk-appeal-decision-end-unknown = That is no end that can be read. Write for example "3 days", counted from now, or "2030-01-31 18:00" in UTC. Nothing happened.
clerk-appeal-decision-end-bad = The new end has to be in the future and before the present end of the ban. Nothing happened.
clerk-appeal-decided-already = This appeal has been decided already. Nothing changed.
clerk-appeal-ban-over = This ban is over already. The appeal closes by itself.
clerk-appeal-own-computer = This ban also names a computer of your own. Somebody else has to do it.
clerk-appeal-deny-own-ban = You gave this ban yourself. You may lift or shorten it, but somebody else has to decide whether to deny the appeal.
clerk-appeal-decision-done = { $status ->
    [Accepted] The appeal is accepted. Ban { $ban } is lifted for everybody whom it kept out.
    [Shortened] Ban { $ban } is shortened. It now ends on { $end }.{ $atOnce ->
        [true] {" "}You gave this ban yourself, so the player can appeal again at once, without the waiting time.
       *[false] {""}
    }
   *[other] The appeal against ban { $ban } is denied. { $never ->
        [true] There is no other appeal against this ban, unless staff allow one.
       *[false] The player can appeal again after the waiting time.
    }
} The player gets to read your reason.
clerk-appeal-decision-error = There was an error. If your decision was written down, the ban will be changed within a few minutes, and the card shows it. Otherwise please try again.
clerk-appeal-again-done = Another appeal against ban { $ban } is possible from now on.
clerk-appeal-again-not = Nothing stands in the way of another appeal, or there is a newer one already. Nothing changed.

# For the staff log
clerk-appeal-decision-log = { $status ->
    [Accepted] accepts appeal { $appeal } and lifts ban { $ban }
    [Shortened] shortens ban { $ban } after appeal { $appeal }, new end { $end }
   *[other] denies appeal { $appeal } against ban { $ban }
}, appeal by { $player }. Reason: { $reason }
clerk-appeal-again-log = allows another appeal against ban { $ban } after appeal { $appeal } by { $player }. Reason: { $reason }
clerk-appeal-carried-out = Appeal { $appeal }: ban { $ban } was { $status ->
    [Shortened] shortened
   *[other] lifted
} just now, as { $staff } had decided before. Something had come in between.

# In the thread for staff
clerk-appeal-staff-decided = { $status ->
    [Accepted] **Accepted by { $staff }.** The ban is lifted.
        Reason:
        { $reason }
    [Shortened] **Shortened by { $staff }.** The ban now ends on { $end }.
        Reason:
        { $reason }
    [Denied] **Denied by { $staff }.**
        Reason:
        { $reason }
   *[Ended] **The ban is over.** It ended by itself or was lifted elsewhere, so the appeal is closed without a decision.
}
clerk-appeal-staff-again = **{ $staff } allows another appeal against this ban.**
    Reason:
    { $reason }

# In the public post
clerk-appeal-answer = { $status ->
    [Accepted] **This appeal was accepted.** The ban is lifted.
    [Shortened] **The ban was shortened.** It now ends on { $end }.
    [Denied] **This appeal was denied.**
   *[Ended] **The ban is over**, so this appeal is closed without a decision.
}
clerk-appeal-answer-reason =
    Reason:
    { $reason }
clerk-appeal-answer-final = This ban can be appealed only once, so this answer is final.
clerk-appeal-answer-next = If the ban still counts then, another appeal is possible from { $next }.
clerk-appeal-answer-now = Another appeal against this ban is possible at once.
clerk-appeal-answer-closed = This post is now closed. Thank you for writing to us.
