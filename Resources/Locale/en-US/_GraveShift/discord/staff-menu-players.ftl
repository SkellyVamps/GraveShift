# The Night Clerk: what staff can do with a player from the staff menu. Labels of buttons have up to 80 characters, titles and fields of
# forms up to 45, hints up to 100. $player is always the line clerk-action-player.

clerk-staff-reason = Reason
clerk-staff-write-reason = Write the reason
clerk-staff-lookup = Look up
clerk-staff-links = Links

clerk-staff-kick = Kick
clerk-staff-kick-reason-hint = The player will read this

# Warnings and notes
clerk-staff-warn = Warn
clerk-staff-warn-title = Warn a player
clerk-staff-warn-text = What the player will read
clerk-staff-warn-hint = It pops up in the game, and they have to confirm it
clerk-staff-note = Note
clerk-staff-note-title = Write a note
clerk-staff-note-text = What the note says
clerk-staff-note-hint = What happened, and when
clerk-staff-note-page = **Write a note.**
    { $player }
    { $chosen ->
        [true] Is it secret? Both buttons open the form for the text.
       *[false] How bad is it?
    }
clerk-staff-note-severity = Choose how bad it is
clerk-staff-note-secret = Only staff can read it
clerk-staff-note-open = It is not secret

# Bans and role bans. $from is the server, or the name of the role.
clerk-staff-ban = Ban
clerk-staff-ban-title = Ban a player
clerk-staff-ban-reason-hint = The player can read this
clerk-staff-ban-length = How long
clerk-staff-ban-length-hint = For example: 3 days, 12 hours, 6 months, permanent
clerk-staff-ban-page = **Ban from { $from }.**
    { $player }
    { $chosen ->
        [true] Now write the reason. You will see everything once more before it counts.
       *[false] How long?
    }
clerk-staff-ban-write-both = Write the length and the reason
clerk-staff-ban-length-unclear = I can't read "{ $typed }" as a length. Write one number with its unit, such as "3 days", "12 hours" or "6 months", or write "permanent".
    Your reason was: { $reason }
clerk-staff-length-1-hours = 1 hour
clerk-staff-length-1-days = 1 day
clerk-staff-length-3-days = 3 days
clerk-staff-length-1-weeks = 1 week
clerk-staff-length-2-weeks = 2 weeks
clerk-staff-length-30-days = 1 month (30 days)
clerk-staff-length-permanent = Permanent
clerk-staff-length-other = Another length

clerk-staff-roleban = Role ban
clerk-staff-roleban-page = **Role ban.**
    { $player }
    { $found ->
        [some] These roles have that in their name.
        [none] No role has that in its name. Here are all of them.
       *[all] From what? Departments come first, then jobs, then antagonists.
    }
clerk-staff-roleban-list = Choose a role
clerk-staff-roleban-find = Find a role by name
clerk-staff-roleban-find-field = Part of the name
clerk-staff-roleban-find-hint = A job, an antagonist or a department
clerk-staff-roleban-all = All roles
clerk-staff-roleban-another = Another role

# Lifting bans
clerk-staff-unban = Unban
clerk-staff-unban-title = Why the ban is lifted
clerk-staff-unban-reason-hint = It goes into the staff log
clerk-staff-unban-page = **Lift a ban.**
    { $player }
    { $state ->
        [chosen] Now write why. You will see everything once more before it counts.
        [gone] That ban is over or lifted already. These are left.
       *[open] Which one?
    }
clerk-staff-unban-list = Choose a ban
clerk-staff-unban-none = There is no active ban to lift.
    { $player }
