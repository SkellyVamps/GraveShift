# Ban appeals: what several parts use. Everything about bans and appeals is plain and polite, without the clerk's humour.

clerk-appeal-not-here = This button belongs to another place, or the appeal is gone. Nothing happened.

# For the staff log, after the bot has moved to another Discord server
clerk-appeal-took-over = { $count ->
    [one] One ban appeal comes
   *[other] { $count } ban appeals come
} from another Discord server and had no decision yet. I make the posts anew here.

# Tags of the public posts. On Discord a tag has at most 20 characters.
clerk-appeal-tag = { $status ->
    [Accepted] Ban lifted
    [Shortened] Ban shortened
    [Denied] Denied
    [Ended] Ban over
   *[Open] Open
}

# What the channels are for, in "/clerk check"
clerk-feature-appeal = the button for ban appeals
clerk-feature-appeal-forum = public posts of ban appeals
clerk-feature-appeal-staff = ban appeals for staff
