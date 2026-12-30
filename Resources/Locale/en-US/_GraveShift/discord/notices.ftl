# The Night Clerk: private messages to players who asked for them. Dry, tired, polite, short. No exclamation marks, no emoji.

# The commands. Discord allows 100 characters for a description.
clerk-command-messages = Shows or changes which private messages you get from me
clerk-command-messages-standing = Whether I write to you when a round has moved your standing
clerk-command-messages-bans = Whether I write to you when a ban of yours has ended

# The offer, once for everybody with a link
clerk-notices-offer = One more thing. I can write to you when a round has moved your standing, and when a ban of yours has ended. I only write to people who ask for it.
clerk-notices-offer-standing = Standing
clerk-notices-offer-bans = Ended bans
clerk-notices-offer-no = No, thank you
clerk-notices-declined = Then I keep my pen in the drawer. If you change your mind, use "/messages".

# The answer to "/messages" and to the buttons
clerk-notices-state =
    When a round has moved your standing, { $standing ->
        [true] I write to you.
       *[false] I say nothing.
    }
    When a ban of yours has ended, { $bans ->
        [true] I write to you.
       *[false] I say nothing.
    }
    You can change that here, or later with "/messages". If Discord does not let my messages through to you, I switch both off.
clerk-notices-switch-standing = Standing: { $on ->
    [true] switch off
   *[false] switch on
}
clerk-notices-switch-bans = Ended bans: { $on ->
    [true] switch off
   *[false] switch on
}

# After a round. $change is a number with its sign, such as "+3".
clerk-notices-round = Round { $round } is in the books. This is what it did to your standing.
clerk-notices-round-account = { $name }:
clerk-notices-round-line = { $department } { $change }

# After a ban
clerk-notices-ban-over = The ban on { $name } ran out on { $time }.
clerk-notices-ban-lifted = Staff lifted the ban on { $name } on { $time }.
clerk-notices-ban-door = The door is open again. I left the light on.
